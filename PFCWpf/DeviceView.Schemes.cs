using Microsoft.Win32;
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
    private string Report()
    {
        Validate(Design, OutputVoltage);
        var report = new StringBuilder().AppendLine($"器件选型 · 方案 {Letter}");
        report.AppendLine($"{supply.Summary}，工作模式 {supply.Mode}。");
        if (supply.Output.HasValue) report.AppendLine($"总览耐压初筛下限：{supply.Output:G8} V。");
        report.AppendLine("电流为壳温 25 °C 时的连续电流。导通电阻取结温 25 °C 时的最大值，饱和压降和栅极电荷取原厂典型值。");
        foreach (bool high in new[] { true, false })
        {
            var a = high ? Design.High : Design.Line;
            var matches = a.Matches(high, OutputVoltage);
            report.AppendLine().AppendLine(high ? "高频桥臂" : "工频桥臂");
            if (PowerDevice.Find(a.Applied) is PowerDevice d)
            {
                report.AppendLine($"已应用 {d.Model}  ·  {d.Family}  ·  {d.Package}")
                    .AppendLine($"耐压 {d.Volts} V，连续电流 {d.Amps} A，{d.ConductionName} {d.ConductionText}，典型栅极电荷 {d.GateCharge} nC。")
                    .AppendLine($"英飞凌原厂资料  {d.Source}");
                if (!matches.Contains(d)) report.AppendLine("已应用型号不在当前筛选结果中。");
                if (d.CurrentNote != null) report.AppendLine(d.CurrentNote);
            }
            else report.AppendLine("未应用器件");
            report.AppendLine($"当前筛选条件  {a.Family}，{a.Package}");
            void Add(string label, string value, string unit)
            {
                if (!string.IsNullOrWhiteSpace(value)) report.AppendLine($"{label}  {value} {unit}");
            }
            Add("最低耐压", a.Voltage, a.VoltageUnit == 0 ? "V" : "kV");
            Add("最小连续电流", a.Current, a.CurrentUnit == 0 ? "A" : "mA");
            bool igbt = a.Family == PowerDevice.Igbt;
            Add(igbt ? "典型饱和压降上限" : "最大导通电阻", a.Limit, igbt ? "V" : "mΩ");
            Add(high ? "典型栅极电荷上限" : "参考结温", a.Characteristic, high ? "nC" : "°C");
            report.AppendLine($"候选器件共 {matches.Length} 款");
            foreach (var part in matches)
            {
                report.AppendLine($"  {part.Model}  {part.Volts} V  {part.Amps} A  {part.ConductionText}  {part.GateCharge} nC  {part.Package}");
                if (part.CurrentNote != null && part.Model != a.Applied) report.AppendLine($"    {part.CurrentNote}");
            }
        }
        return report.ToString();
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string text = Report();
            Directory.CreateDirectory(Folder);
            var picker = new SaveFileDialog { InitialDirectory = Folder, FileName = $"器件选型-方案{Letter}.txt", Filter = "文本报告|*.txt" };
            if (picker.ShowDialog() == true) File.WriteAllText(picker.FileName, text, Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { MessageBox.Show(ex.Message, "无法导出报告"); }
    }
}
