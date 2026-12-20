namespace PFCWpf;

// Normalized overview inputs: volts RMS / DC, line Hz, switching kHz, watts and per-unit ratios.
// A missing value only prevents calculations that actually depend on it.
internal sealed record PfcConditions(double? Input = null, double? Output = null, double? Hz = null,
    double? KHz = null, double? Watts = null, double? Efficiency = null, double? PowerFactor = null,
    string Mode = "CCM", double? IdlePercent = null, double? CeilingKHz = null)//工况参数类，包含输入电压、输出电压、电网频率、开关频率、输出功率、效率、功率因数、工作模式等参数
{
    internal static readonly PfcConditions Empty = new();
    internal string? VoltageError => Input is null ? Ui.T("请在设计总览填写有效的输入电压。", "Enter a valid input voltage in Overview.") :
        Output is null ? Ui.T("请在设计总览填写有效的输出电压。", "Enter a valid output voltage in Overview.") :
        Output <= Math.Sqrt(2) * Input ? Ui.T("升压模式下，输出电压须高于输入电压峰值。", "Boost operation requires output voltage above the AC input peak.") : null;
    internal string? LineError => Hz is null ? Ui.T("请在设计总览填写有效的电网频率。", "Enter a valid line frequency in Overview.") : null;
    internal string? SwitchingError => KHz is null ? Ui.T("请在设计总览填写有效的开关频率。", "Enter a valid switching frequency in Overview.") : null;
    internal bool Pulsed => Mode is "DCM" or "CRM";
    internal string ModeName => Mode == "CRM" ? "CrM" : Mode;
    internal string? PulseInputError => VoltageError ?? SwitchingError ??
        (Mode == "DCM" && IdlePercent is not (> 0 and < 100) ? Ui.T("请在总览填写大于 0%、小于 100% 的零电流时间占比。", "Enter an idle fraction above 0% and below 100% in Overview.") :
         Mode == "CRM" && CeilingKHz < KHz ? Ui.T("限频值不能低于最低开关频率。", "The frequency ceiling must be at least the minimum frequency.") :
         InputRms == null ? Ui.T("请在总览填写输出功率、效率和功率因数。", "Enter output power, efficiency and power factor in Overview.") : null);
    internal string? ConditionError => VoltageError ?? LineError ?? SwitchingError ?? (Pulsed ? WaveError : null);
    internal PfcWaveform? Wave { get; private init; }
    internal string? WaveError { get; private init; }
    internal bool Wound { get; private init; }
    internal double? PathRms => Pulsed ? Wave?.Rms : InputRms;

    // Build once per edit. An invalid manual L must clear all dependent results.
    internal PfcConditions WithInductance(double? uh = null, bool wound = false, string? error = null)
    {
        if (!Pulsed) return this;
        PfcWaveform? wave = null;
        error ??= PulseInputError;
        if (error == null)
        {
            try { wave = PfcWaveform.Calculate(this, uh); }
            catch (ArgumentException ex) { error = ex.Message; }
        }
        return this with { Wave = wave, WaveError = error, Wound = wound };
    }

    internal double? InputWatts => Watts / Efficiency is double p && double.IsFinite(p) ? p : null;
    internal double? InputRms => InputWatts / (Input * PowerFactor) is double amps && amps is > 0 and <= 1e6 ? amps : null;
    internal double? OutputAmps => Watts / Output;
    internal double? LossWatts => InputWatts - Watts;

    internal static string Value(double? value, string unit, string format = "G8") =>
        value.HasValue ? $"{value.Value.ToString(format)} {unit}" : "—";
    internal string Summary => $"输入电压 {Value(Input, "V")}，输出电压 {Value(Output, "V")}，" +
        $"电网频率 {Value(Hz, "Hz")}，开关频率 {Value(KHz, "kHz")}";
}
