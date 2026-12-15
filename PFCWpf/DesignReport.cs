namespace PFCWpf;

// Value-only snapshot: the PDF writer can run without accessing any WPF controls.
internal sealed record DesignReport(string Scheme, DateTime Created, PfcConditions Conditions,
    DesignSection[] Inductor, DesignSection[] Capacitor, ArmReport High, ArmReport Line, PowerLosses Losses)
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
    params ReportField[] Fields)
{
    public static DesignSection Pending(string title, string reason) => new(title, "", null, reason);
    public string SuccessStatus { get; init; } = "满足要求";
    public string Status => Value == null ? "待完善" : Problem.Length == 0 ? SuccessStatus : Problem;
}
