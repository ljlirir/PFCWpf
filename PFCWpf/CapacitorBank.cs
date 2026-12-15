namespace PFCWpf;

// A single-phase boost PFC with identical parallel capacitors. SI units unless noted.
internal record BusConditions(double Input, double Output, double Hz, double Watts);

internal record CapacitorRipple(BusConditions Bus, int Count, double LowOhms, double HighOhms, double? MeasuredHigh)
{
    private double Load => Bus.Watts / Bus.Output;
    public double LowRms => Load / Math.Sqrt(2);
    // TI Power Tips: Predicting output-capacitor ripple in a boost PFC circuit (CCM).
    public double HighRms => MeasuredHigh ?? Load * Math.Sqrt(8 * Math.Sqrt(2) * Bus.Output / (3 * Math.PI * Bus.Input) - 1.5);
    public double TotalRms => Math.Sqrt(LowRms * LowRms + HighRms * HighRms);
    public double Loss => (LowRms * LowRms * LowOhms + HighRms * HighRms * HighOhms) / Count;
}

internal record CapacitorBank(CapacitorRipple RippleData, double Limit, double HoldSeconds, double Floor,
    double SingleFarads, double Tolerance, double RatedVolts, double Reserve, double RatedAmps)
{
    public BusConditions Bus => RippleData.Bus;
    public int Count => RippleData.Count;
    public double LowRms => RippleData.LowRms;
    public double HighRms => RippleData.HighRms;
    public double TotalRms => RippleData.TotalRms;
    public double Loss => RippleData.Loss;
    public double? MeasuredHigh => RippleData.MeasuredHigh;
    private double Load => Bus.Watts / Bus.Output;
    private double SingleMin => SingleFarads * (1 - Tolerance);
    private double EnergyRange => (Bus.Output - Floor) * (Bus.Output + Floor);
    public double Effective => SingleMin * Count;
    public double PerPart => TotalRms / Count;
    public double HoldTime => Effective * EnergyRange / (2 * Bus.Watts);
    public double StoredEnergy => Effective * Bus.Output * Bus.Output / 2;
    // At twice line frequency, the capacitive and resistive voltages are in quadrature.
    public double ReactivePeak => Load / (4 * Math.PI * Bus.Hz * Effective);
    public double ResistivePeak => Load * RippleData.LowOhms / Count;
    public double Ripple => 2 * Math.Sqrt(ReactivePeak * ReactivePeak + ResistivePeak * ResistivePeak);
    public double Peak => Bus.Output + Ripple / 2;
    public double Allowed => RatedVolts * (1 - Reserve);
    public double HoldMinimum => 2 * Bus.Watts * HoldSeconds / EnergyRange;
    public double RippleMinimum => Ripple * Effective / Limit;
    public double Minimum => Math.Max(HoldMinimum, RippleMinimum);
    public bool CapacityOk => Ripple <= Limit && HoldTime >= HoldSeconds;
    public bool CurrentOk => PerPart <= RatedAmps;
    public bool VoltageOk => Peak <= Allowed;
    public int? Recommended
    {
        get
        {
            if (Allowed <= Bus.Output) return null;
            double maxSwing = Math.Min(Limit, 2 * (Allowed - Bus.Output));
            double n = Math.Ceiling(Math.Max(TotalRms / RatedAmps, Math.Max(HoldMinimum / SingleMin, Ripple * Count / maxSwing)));
            return n > 999 ? null : (int)n;
        }
    }
}
