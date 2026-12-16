namespace PFCWpf;

// Only an explicit parallel count may be passed to the system loss analysis.
internal sealed record CapacitorRipple(int Count, double LowOhms, double HighOhms,
    double LowRms, double HighRms, double? MeasuredHigh)
{
    internal static double ComponentLoss(double amps, double ohms, int count) => amps * amps * ohms / count;
    public double Loss => ComponentLoss(LowRms, LowOhms, Count) + ComponentLoss(HighRms, HighOhms, Count);
}

// SI units. Missing inputs propagate only to the quantities that use them.
internal sealed record CapacitorBank(PfcConditions Bus, double? Limit, double? HoldSeconds, double? Floor,
    bool Estimate, double? MeasuredHigh, double? LowOhms, double? HighOhms,
    double? SingleFarads, double? Tolerance, double? RatedVolts, double? Reserve, double? RatedAmps, int? Count)
{
    private double? Load => Bus.OutputAmps;
    private double? EnergyRange => (Bus.Output - Floor) * (Bus.Output + Floor);
    private double? ChargePeak => Load / (4 * Math.PI * Bus.Hz);

    // Size the ideal capacitance first. ESR and part tolerance enter only at selection.
    public double? RippleMinimum => 2 * ChargePeak / Limit;
    public double? HoldMinimum => 2 * Bus.Watts * HoldSeconds / EnergyRange;
    public double? Required => RippleMinimum is double r && HoldMinimum is double h ? Math.Max(r, h) : null;
    public double? StoredEnergy => Required * Bus.Output * Bus.Output / 2;

    public double? LowRms => Load / Math.Sqrt(2);
    // TI Power Tips: Predicting output-capacitor ripple in a boost PFC circuit (CCM).
    public double? HighRms => !Estimate ? MeasuredHigh :
        Bus.Pulsed ? Load * Bus.Wave?.CapacitorFactor :
        Bus.Mode == "CCM" && Bus.VoltageError == null ?
        Load * Math.Sqrt(8 * Math.Sqrt(2) * Bus.Output!.Value / (3 * Math.PI * Bus.Input!.Value) - 1.5) : null;
    public double? TotalRms => LowRms is double low && HighRms is double high ? double.Hypot(low, high) : null;
    public CapacitorRipple? RippleAt(int count) =>
        LowRms is double low && HighRms is double high && LowOhms is double lf && HighOhms is double hf
            ? new(count, lf, hf, low, high, MeasuredHigh) : null;

    public double? SingleMin => SingleFarads * (1 - Tolerance);
    public double? Allowed => RatedVolts * (1 - Reserve);
    public double? Effective => SingleMin * Count;
    public double? PerPart => TotalRms / Count;
    public double? HoldTime => Effective * EnergyRange / (2 * Bus.Watts);
    // At twice line frequency the capacitive and resistive voltages are in quadrature.
    public double? ReactivePeak(double? farads) => ChargePeak / farads;
    public double? ResistivePeak => Load * LowOhms / Count;
    private double? SingleRipple => ReactivePeak(SingleMin) is double x && Load * LowOhms is double r
        ? 2 * double.Hypot(x, r) : null;
    public double? Ripple => SingleRipple / Count;
    public double? Peak => Bus.Output + Ripple / 2;

    // Each bound is independent of the installed count. Parallel parts cannot
    // compensate for a derated voltage rating below the DC bus.
    public double? CapacityCount => Required / SingleMin;
    public double? CurrentCount => TotalRms / RatedAmps;
    public double? RippleCount => SingleRipple / Limit;
    public double? VoltageCount => Allowed > Bus.Output ? SingleRipple / (2 * (Allowed - Bus.Output)) : null;
    public double? NeededCount => CapacityCount is double c && CurrentCount is double i &&
        RippleCount is double r && VoltageCount is double v ?
        Math.Ceiling(Math.Max(Math.Max(c, i), Math.Max(r, v))) : null;
    public int? Recommended => NeededCount is double n && n is >= 1 and <= 999 ? (int)n : null;
}
