namespace PFCWpf;

// Normalized overview inputs: volts RMS / DC, line Hz, switching kHz, watts and per-unit ratios.
// A missing value only prevents calculations that actually depend on it.
internal sealed record PfcConditions(double? Input = null, double? Output = null, double? Hz = null,
    double? KHz = null, double? Watts = null, double? Efficiency = null, double? PowerFactor = null,
    string Mode = "CCM")
{
    internal static readonly PfcConditions Empty = new();
    internal string? VoltageError => Input is null ? Ui.T("请在设计总览填写有效的输入电压。", "Enter a valid input voltage in Overview.") :
        Output is null ? Ui.T("请在设计总览填写有效的输出电压。", "Enter a valid output voltage in Overview.") :
        Output <= Math.Sqrt(2) * Input ? Ui.T("升压模式下，输出电压须高于输入电压峰值。", "Boost operation requires output voltage above the AC input peak.") : null;
    internal string? LineError => Hz is null ? Ui.T("请在设计总览填写有效的电网频率。", "Enter a valid line frequency in Overview.") : null;
    internal string? SwitchingError => KHz is null ? Ui.T("请在设计总览填写有效的开关频率。", "Enter a valid switching frequency in Overview.") : null;
    internal string? ConditionError => VoltageError ?? LineError ?? SwitchingError;

    internal double? InputWatts => Watts / Efficiency is double p && double.IsFinite(p) ? p : null;
    internal double? InputRms => InputWatts / (Input * PowerFactor) is double amps && amps is > 0 and <= 1e6 ? amps : null;
    internal double? OutputAmps => Watts / Output;
    internal double? LossWatts => InputWatts - Watts;

    internal static string Value(double? value, string unit, string format = "G8") =>
        value.HasValue ? $"{value.Value.ToString(format)} {unit}" : "—";
    internal string Summary => $"输入电压 {Value(Input, "V")}，输出电压 {Value(Output, "V")}，" +
        $"电网频率 {Value(Hz, "Hz")}，开关频率 {Value(KHz, "kHz")}";
}
