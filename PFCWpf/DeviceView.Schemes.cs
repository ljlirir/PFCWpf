using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace PFCWpf;

public partial class DeviceView
{
    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PFC Design");
    private char Letter => (char)('A' + slot);
    private string FileName => Path.Combine(Folder, $"Device-{Letter}.json");

    private static void Validate(Plan? plan, decimal output = 0)
    {
        if (plan?.High == null || plan.Line == null) throw new ArgumentException("方案缺少桥臂信息。");
        foreach (bool high in new[] { true, false })
        {
            var a = high ? plan.High : plan.Line;
            var families = high ? PowerDevice.HighTypes : PowerDevice.LineTypes;
            string armName = high ? "高频桥臂" : "工频桥臂";
            if (!families.Contains(a.Family) || !DeviceArm.Packages(a.Family).Contains(a.Package) ||
                a.VoltageUnit is < 0 or > 1 || a.CurrentUnit is < 0 or > 1 ||
                new[] { a.Voltage, a.Current, a.Limit, a.Characteristic }.Any(t => t == null || t.Length > 32))
                throw new ArgumentException($"{armName}的类型、封装、单位或数值无效。");
            if (a.Applied != null && (PowerDevice.Find(a.Applied) is not PowerDevice d || !families.Contains(d.Family) ||
                d.Volts < output))
                throw new ArgumentException($"请检查{armName}已应用的型号及耐压。");
            try { a.Matches(high, output); }
            catch (ArgumentException ex) { throw new ArgumentException($"{armName}的{ex.Message}"); }
        }
    }

    private void OpenSchemeFolderButton_Click(object sender, RoutedEventArgs e)
    {
        try { SchemeFolderService.OpenSchemeFolder(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        { MessageBox.Show(ex.Message, "无法打开方案文件夹"); }
    }

    private static Plan ReadPlan(string path)
    {
        var plan = JsonSerializer.Deserialize<Plan>(File.ReadAllText(path));
        Validate(plan);
        return plan!;
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var saved = ReadPlan(FileName);
            if (Design != saved && (Design.High with { Preview = null } != Blank.High || Design.Line with { Preview = null } != Blank.Line)
                && MessageBox.Show("载入将替换两个桥臂的设计参数，工况仍由设计总览提供。是否继续？", "载入方案", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            Design = saved;
            ShowPlan();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        { MessageBox.Show($"未能载入方案，已保留当前输入。\n{ex.Message}", "器件选型"); }
    }

    private void SavePlan(string path)
    {
        Validate(Design, OutputVoltage);
        File.WriteAllText(path, JsonSerializer.Serialize(new { Design.High, Design.Line, Design.IsHigh, Supply = supply }, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            SavePlan(FileName);
            Restore.Visibility = Visibility.Visible;
            MessageBox.Show($"已保存至 {FileName}", "保存方案");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { MessageBox.Show(ex.Message, "无法保存方案"); }
    }

    internal ArmReport ReportArm(bool high)
    {
        var arm = high ? Design.High : Design.Line;
        var applied = high ? AppliedHigh : AppliedLine;
        try
        {
            var matches = arm.Matches(high, OutputVoltage);
            var filters = new List<string> { arm.Family, arm.Package };
            void Add(string label, string value, string unit)
            {
                if (DeviceArm.TryNumber(value, out var n)) filters.Add($"{label} {n:G6} {unit}");
            }
            Add("耐压 ≥", arm.Voltage, arm.VoltageUnit == 0 ? "V" : "kV");
            Add("电流 ≥", arm.Current, arm.CurrentUnit == 0 ? "A" : "mA");
            bool igbt = arm.Family == PowerDevice.Igbt;
            Add(igbt ? "压降 ≤" : "电阻 ≤", arm.Limit, igbt ? "V" : "mΩ");
            Add(high ? "栅极电荷 ≤" : "参考结温", arm.Characteristic, high ? "nC" : "°C");
            string? warning = applied == null ? "未应用" : !matches.Contains(applied) ? "已选型号不匹配" : null;
            return new(applied, string.Join("  /  ", filters), warning);
        }
        catch (ArgumentException ex) { return new(applied, ex.Message, "请检查筛选条件"); }
    }
}
