namespace PFCWpf;

public partial class DeviceView
{
    internal sealed record Plan(DeviceArm High, DeviceArm Line, bool IsHigh = true, PowerDevice[]? Custom = null)//器件计划，包含高频桥臂、工频桥臂、是否为高频桥臂、用户自定义器件列表
    {
        internal PowerDevice[] Additions => Custom ?? [];
        internal IEnumerable<PowerDevice> Parts => PowerDevice.Catalog.Concat(Additions);
        internal PowerDevice? Find(string? model) => Parts.FirstOrDefault(d => d.Model == model);
        // Never mutate a saved scheme's device array in place: it is also the unsaved-change baseline.
        internal Plan WithPart(int index, PowerDevice part)//返回一个新的器件计划对象，包含修改后的器件列表，index 为要修改的器件索引，part 为新的器件对象
        {
            var old = index >= 0 ? Additions[index] : null;
            PowerDevice[] custom = index >= 0 ? [.. Additions] : [.. Additions, part];
            if (index >= 0) custom[index] = part;
            var next = this with { Custom = custom };
            bool high = IsHigh ? PowerDevice.HighTypes.Contains(part.Family) : !PowerDevice.LineTypes.Contains(part.Family);
            DeviceArm Update(DeviceArm arm, bool active)
            {
                if (old != null && arm.Applied == old.Model) arm = arm with { Applied = part.Model };
                if (old != null && arm.Preview == old.Model) arm = arm with { Preview = part.Model };
                if (!next.Packages(arm.Family).Contains(arm.Package)) arm = arm with { Package = DeviceArm.AllPackages };
                if (!active) return arm;
                bool changedUnit = (arm.Family == PowerDevice.Igbt) != (part.Family == PowerDevice.Igbt);
                return arm with { Family = part.Family, Preview = part.Model,
                    Package = arm.Package == part.Package ? part.Package : DeviceArm.AllPackages,
                    Limit = changedUnit ? "" : arm.Limit };
            }
            return next with { IsHigh = high, High = Update(High, high), Line = Update(Line, !high) };
        }

        internal string[] Packages(string family) =>
            [DeviceArm.AllPackages, .. Parts.Where(d => d.Family == family).Select(d => d.Package).Distinct()];
    }

    internal static void Validate(Plan plan)//检查器件计划的有效性
    {
        var models = PowerDevice.Catalog.Select(d => d.Model).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var part in plan.Additions)
        {
            if (part == null) throw new ArgumentException(Ui.T("自定义器件无效。", "Invalid custom device."));
            part.ValidateCustom();
            if (!models.Add(part.Model)) throw new ArgumentException(Ui.T("型号已存在，请使用不同的型号。", "Model already exists. Choose a unique model."));
        }
        foreach (bool high in new[] { true, false })
        {
            var a = high ? plan.High : plan.Line;
            var families = high ? PowerDevice.HighTypes : PowerDevice.LineTypes;
            string armName = high ? Ui.T("高频桥臂", "HF leg") : Ui.T("工频桥臂", "line leg");
            if (!families.Contains(a.Family) || !plan.Packages(a.Family).Contains(a.Package) ||
                a.VoltageUnit is < 0 or > 1 || a.CurrentUnit is < 0 or > 1)
                throw new ArgumentException(Ui.T($"{armName}的类型、封装、单位或数值无效。", $"Invalid type, package, unit or value for the {armName}."));
            if (a.Applied != null && (plan.Find(a.Applied) is not PowerDevice d || !families.Contains(d.Family)))
                throw new ArgumentException(Ui.T($"请检查{armName}已应用的型号及耐压。", $"Check the model and voltage rating for the {armName}."));
        }
    }

    private string? PendingRatings => supply.Output == null ? Ui.T("待填写输出电压", "Enter output V") ://待补全工况
        supply.WaveError ?? (supply.InputRms == null ? Ui.T("待补全输入电流工况", "Need input RMS") : supply.VoltageError);

    internal ModuleProgress Progress()//检查器件计划的应用状态
    {
        // The first candidate is previewed automatically, even for a blank design.
        bool started = Design.Additions.Length > 0 || Design.High with { Preview = null } != Blank.High || Design.Line with { Preview = null } != Blank.Line;
        DesignStep Step(bool high)
        {
            string name = high ? Ui.T("高频桥臂", "HF leg") : Ui.T("工频桥臂", "Line leg");
            if (!started) return new(name, false);
            var arm = high ? Design.High : Design.Line;
            var part = high ? AppliedHigh : AppliedLine;
            try
            {
                var filter = arm.Filter(high, supply);
                if (part != null && !filter.Accepts(arm, part))
                    return new(name, false, Ui.T($"{name}需重选", $"Reselect {name}"),
                        Ui.T($"{part.Model} 不满足当前裕量或筛选条件。", $"{part.Model} no longer matches margins or filters."));
                if (part == null) return new(name, false, Hint: Ui.T("未应用器件", "Apply a device"));
                if (PendingRatings != null) return new(name, false, Hint: PendingRatings);
                return new(name, true);
            }
            catch (ArgumentException ex) { return new(name, false, Ui.T($"请检查{name}", $"Check {name}"), ex.Message); }
        }
        return new(started, Ui.T("两路桥臂均已应用", "Both applied"), Step(true), Step(false))
        {
            PendingText = started ? PendingRatings : null
        };
    }

    internal ArmReport ReportArm(bool high)//检查器件计划的桥臂应用状态
    {
        var arm = high ? Design.High : Design.Line;
        var applied = high ? AppliedHigh : AppliedLine;
        try
        {
            var filter = arm.Filter(high, supply);
            var filters = new List<string> { arm.Family, arm.Package };
            void Add(string label, string value, string unit)
            {
                if (DeviceArm.TryNumber(value, out var n)) filters.Add($"{label} {n:G6} {unit}");
            }
            Add("耐压裕量", arm.VoltageMargin, "%");
            Add("电流裕量", arm.CurrentMargin, "%");
            if (filter.Volts > 0) filters.Add($"≥ {filter.Volts:G6} V");
            if (filter.Amps > 0) filters.Add($"≥ {filter.Amps:G6} A");
            bool igbt = arm.Family == PowerDevice.Igbt;
            Add(igbt ? "压降 ≤" : "电阻 ≤", arm.Limit, igbt ? "V" : "mΩ");
            Add(high ? "栅极电荷 ≤" : "参考结温", arm.Characteristic, high ? "nC" : "°C");
            string? warning = applied == null ? "未应用" : !filter.Accepts(arm, applied) ? "已选型号不匹配" : PendingRatings != null ? "待补全工况" : null;
            return new(applied, string.Join("  /  ", filters), warning);
        }
        catch (ArgumentException ex) { return new(applied, ex.Message, "请检查筛选条件"); }
    }
}
