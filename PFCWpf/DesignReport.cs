namespace PFCWpf;

// Value-only snapshot: the PDF writer can run without accessing any WPF controls.
internal sealed record DesignReport(string Scheme, DateTime Created, PfcConditions Conditions,
    DesignSection[] Inductor, DesignSection[] Capacitor, ArmReport High, ArmReport Line, PowerLosses Losses)//设计报告，包含方案名称、创建时间、工况、设计部分、电感、电容、器件计划和损耗等信息
{
    internal string ShortName(int maxLength)
    {
        if (Scheme.Length <= maxLength) return Scheme;
        int length = maxLength - 1;
        if (char.IsHighSurrogate(Scheme[length - 1])) length--;
        return Scheme[..length] + "…";
    }
}

internal sealed record ArmReport(PowerDevice? Applied, string Filters, string? Warning);

internal sealed record ReportField(string Label, string Value, bool Ok = true);

internal sealed record DesignSection(string Title, string Metric, string? Value, string Problem,
    params ReportField[] Fields)//设计报告的一个部分，包含标题、指标、值、问题描述以及相关字段等信息
{
    public static DesignSection Pending(string title, string reason) => new(title, "", null, reason);
    public string SuccessStatus { get; init; } = "满足要求";
    public string Status => Value == null ? "待完善" : Problem.Length == 0 ? SuccessStatus : Problem;
}
