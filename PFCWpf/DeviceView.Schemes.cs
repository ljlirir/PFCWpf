namespace PFCWpf;

public partial class DeviceView
{
    internal static void Validate(Plan plan)
    {
        foreach (bool high in new[] { true, false })
        {
            var a = high ? plan.High : plan.Line;
            var families = high ? PowerDevice.HighTypes : PowerDevice.LineTypes;
            string armName = high ? Ui.T("高频桥臂", "HF leg") : Ui.T("工频桥臂", "line leg");
            if (!families.Contains(a.Family) || !DeviceArm.Packages(a.Family).Contains(a.Package) ||
                a.VoltageUnit is < 0 or > 1 || a.CurrentUnit is < 0 or > 1)
                throw new ArgumentException(Ui.T($"{armName}的类型、封装、单位或数值无效。", $"Invalid type, package, unit or value for the {armName}."));
            if (a.Applied != null && (PowerDevice.Find(a.Applied) is not PowerDevice d || !families.Contains(d.Family)))
                throw new ArgumentException(Ui.T($"请检查{armName}已应用的型号及耐压。", $"Check the model and voltage rating for the {armName}."));
        }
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
