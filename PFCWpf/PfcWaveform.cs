namespace PFCWpf;

// Ideal boost stage with sinusoidal switching-cycle average current i = G v.
// See TI UCC28056, SLUSD37E §8.3.1 and Figs. 19, 27. DCM uses fixed frequency
// and variable on-time; in CrM an optional frequency ceiling inserts idle time.
internal sealed record PfcWaveform(double TargetUh, double ActualUh, double MinKHz, double MaxKHz,
    double MeanKHz, double IdlePercent, double Peak, double Rms, double TurnOffAmpKHz,
    double CapacitorFactor, double CoreMoment, bool Limited, string? Warning)//工况波形参数类，包含目标电感量、实际电感量、最小开关频率、最大开关频率、平均开关频率、零电流占比、峰值电流、有效值电流、关断电流与开关频率的乘积、电容因子、磁芯矩、是否限频以及警告信息等参数
{
    internal string Frequencies => Math.Abs(MaxKHz - MinKHz) < 1e-9 ? $"{MinKHz:G5} kHz" : $"{MinKHz:G5}–{MaxKHz:G5} kHz";

    // At the line crest k=1-v/Vo is smallest. Use L in µH and frequency in kHz.
    internal static double Target(PfcConditions c)
    {
        if (c.PulseInputError is string error) throw new ArgumentException(error);
        double k = 1 - Math.Sqrt(2) * c.Input!.Value / c.Output!.Value;
        double active = c.Mode == "DCM" ? 1 - c.IdlePercent!.Value / 100 : 1;
        return 500 * k * c.Input.Value / (c.InputRms!.Value * c.KHz!.Value) * active * active;
    }

    internal static PfcWaveform Calculate(PfcConditions c, double? microHenries = null)//根据工况参数计算波形参数，返回一个 PfcWaveform 对象
    {
        double target = Target(c), l = microHenries ?? target;
        if (!(l is >= .001 and <= 1e6))
            throw new ArgumentException(Ui.T("电感量应在 0.001 μH 至 1 H 之间。", "Inductance must be between 0.001 µH and 1 H."));
        double ratio = Math.Sqrt(2) * c.Input!.Value / c.Output!.Value;
        double linePeak = Math.Sqrt(2) * c.InputRms!.Value;
        double f0 = 500 * c.Input.Value / (l * c.InputRms.Value);
        double criticalMin = f0 * (1 - ratio), requested = c.KHz!.Value;
        bool dcm = c.Mode == "DCM";
        double cap = dcm ? requested : c.CeilingKHz ?? double.PositiveInfinity;
        if (dcm && requested >= criticalMin * (1 - 1e-12))
            throw new ArgumentException(Ui.T($"电感过大，无法全程保持 DCM。请选小于 {l * criticalMin / requested:G6} μH 的电感。",
                $"DCM requires L below {l * criticalMin / requested:G6} µH throughout the line cycle."));
        double min = Math.Min(criticalMin, cap), max = Math.Min(f0, cap);
        double idle = 100 * (1 - Math.Sqrt(min / criticalMin));
        string? warning = dcm && idle + 1e-8 < c.IdlePercent ? "零流时间不足" :
            !dcm && min < requested * (1 - 1e-10) ? "低于最低频率" : !dcm && cap <= criticalMin * (1 + 1e-10) ? "全程限频" : null;

        // Triangle area: i = Ipk*active/2. By volt-second balance the falling
        // edge lasts active*v/Vo, and active² = f/fcrit, fcrit = k/(2LG).
        (double frequency, double active, double peak) Cycle(double sine)
        {
            double critical = f0 * (1 - ratio * sine);
            double f = Math.Min(critical, cap), active = Math.Sqrt(f / critical);
            return (f, active, 2 * linePeak * sine / active);
        }
        // In the clamped region Ipk is proportional to v*sqrt(1-v/Vo).
        double peak = Math.Max(Cycle(1).peak, Cycle(Math.Min(1, 2 / (3 * ratio))).peak);
        if (!(peak is > 0 and <= 1e7))
            throw new ArgumentException(Ui.T("峰值电流超出计算范围。", "Peak current is out of range."));
        const int samples = 512;
        double square = 0, hf = 0, sumF = 0, turnOff = 0, core = 0;
        for (int j = 0; j < samples; j++)
        {
            double sine = Math.Sin(Math.PI * (j + .5) / samples);
            var (f, active, ipk) = Cycle(sine);
            square += ipk * ipk * active / 3;
            sumF += f;
            turnOff += f * ipk;
            core += Math.Pow(f, 1.541) * Math.Pow(ipk, 1.988);
            // Normalize the delivered current to Pout/Vo. Subtract the local
            // cycle mean squared so the 2×line component isn't counted twice.
            double mean = 2 * sine * sine, discharge = active * ratio * sine;
            hf += mean * mean * (4 / (3 * discharge) - 1);
        }
        return new(target, l, min, max, sumF / samples, idle, peak, Math.Sqrt(square / samples),
            turnOff / samples, Math.Sqrt(hf / samples), core / samples, !dcm && cap < f0, warning);
    }
}
