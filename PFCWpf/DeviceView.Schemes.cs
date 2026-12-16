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

    internal ModuleProgress Progress()
    {
        // The first candidate is previewed automatically, even for a blank design.
        bool started = Design.High with { Preview = null } != Blank.High || Design.Line with { Preview = null } != Blank.Line;
        DesignStep Step(bool high)
        {
            string name = high ? Ui.T("高频桥臂", "HF leg") : Ui.T("工频桥臂", "Line leg");
            if (!started) return new(name, false);
            var arm = high ? Design.High : Design.Line;
            var part = high ? AppliedHigh : AppliedLine;
            try
            {
                var matches = arm.Matches(high, OutputVoltage);
                if (part != null && !matches.Contains(part))
                    return new(name, false, Ui.T($"{name}需重选", $"Reselect {name}"),
                        Ui.T($"{part.Model} 不满足当前耐压或筛选条件。", $"{part.Model} no longer matches voltage or filters."));
                if (part == null) return new(name, false, Hint: Ui.T("未应用器件", "Apply a device"));
                if (supply.Output == null) return new(name, false, Hint: Ui.T("请在总览填写输出电压。", "Enter output voltage in Overview."));
                return new(name, true);
            }
            catch (ArgumentException ex) { return new(name, false, Ui.T($"请检查{name}", $"Check {name}"), ex.Message); }
        }
        return new(started, Ui.T("两路桥臂均已应用", "Both applied"), Step(true), Step(false))
        {
            PendingText = started && supply.Output == null ? Ui.T("待填写输出电压", "Enter output V") : null
        };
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
