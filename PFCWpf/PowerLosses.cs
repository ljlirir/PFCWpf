namespace PFCWpf;

internal sealed record CoreDesign(string Code, double Count, double Turns, double MicroHenries,
    double AreaMm2, double VolumeCm3, double PerimeterMm);
internal sealed record WindingDesign(double Amps, double CopperMm2, double DiameterMm, bool Manual);
internal sealed record LossItem(string Name, double? Watts, string Detail);

internal sealed record PowerLosses(LossItem[] Items, double? OutputWatts)
{
    internal int Count => Items.Count(x => x.Watts.HasValue);
    internal bool Complete => Count == Items.Length;
    internal double? Sum => Count == 0 ? null : Items.Sum(x => x.Watts);
    internal double? Efficiency => Complete ? 100 * OutputWatts / (OutputWatts + Sum) : null;

    private static string Text(bool english, string zh, string en) => english ? en : zh;

    internal sealed record LegEstimate(LossItem Conduction, LossItem? Switching)
    {
        public double? Watts => Switching == null ? Conduction.Watts : Conduction.Watts + Switching.Watts;
        public string Description => Switching == null ? Conduction.Detail : Conduction.Detail + "\n" + Switching.Detail;
    }

    // Each candidate and the system breakdown use the same complete bridge leg.
    internal static LegEstimate EstimateLeg(PfcConditions c, PowerDevice? part, bool high, bool english)//估算桥臂损耗，返回一个 LegEstimate 对象，包含导通损耗和开关损耗
    {
        string? busError = c.VoltageError ?? c.WaveError;
        double? rms = c.PathRms;
        string? currentError = busError ?? (rms == null ? Text(english, "请在总览补充输出功率、效率和功率因数。", "Enter output power, efficiency and power factor in Overview.") : null);
        string arm = high ? Text(english, "高频", "HF") : Text(english, "工频", "line");
        string? error = currentError ?? (part == null
            ? Text(english, $"请在器件选型中应用{arm}桥臂型号。", $"Apply a device to the {arm} leg.")
            : part.Volts < (decimal?)c.Output ? Text(english, $"{part.Model} 耐压不足，请重新选型。", $"Voltage rating too low for {part.Model}. Select another device.") : null);
        string title = high ? Text(english, "高频桥臂导通", "HF conduction") : Text(english, "工频桥臂导通", "Line conduction");
        double? avg = 2 * Math.Sqrt(2) / Math.PI * c.InputRms;
        LossItem Conduction()
        {
            if (error != null || part == null) return new(title, null, error ?? Text(english, "未应用器件", "Device not applied"));
            if (part.Family == PowerDevice.Igbt)
            {
                // Rectification uses the antiparallel diode, not the forward VCE(sat).
                // Infineon IKW30/40/50N65H5, static characteristics, VF typ. at 25 °C.
                double? vf = part.Custom ? (double?)part.DiodeVf : part.Model switch { "IKW30N65H5" => 1.55, "IKW40N65H5" or "IKW50N65H5" => 1.45, _ => null };
                return vf == null ? new(title, null, Text(english, "缺少反并联二极管压降。", "Missing diode forward voltage.")) :
                    new(title, avg * vf, Text(english, $"{part.Model} · 反并联二极管 {vf} V × 整流平均电流 {avg:F2} A", $"{part.Model} · diode Vf {vf} V × average rectified current {avg:F2} A"));
            }
            string basis = part.Custom ? Text(english, "录入导通电阻", "entered RDS(on)") :
                Text(english, "25 °C 最大导通电阻", "max. RDS(on) at 25 °C");
            return new(title, rms * rms * (double)part.Conduction / 1000,
                Text(english, $"{part.Model} · {rms:F2} A 有效值，{basis} {part.ConductionText}", $"{part.Model} · {rms:F2} A RMS, {basis}: {part.ConductionText}"));
        }
        if (!high) return new(Conduction(), null);
        var sw = (error ?? c.SwitchingError) is string problem ? new LossItem(Text(english, "高频开关", "HF switching"), null, problem) :
            Switching(part!, c.Output!.Value, avg!.Value, c.KHz!.Value, english, c.Wave);
        return new(Conduction(), sw);
    }

    // Single-phase totem-pole boost in rectifier operation. Within each arm the two
    // identical devices share conduction time; the whole arm carries the line current.
    internal static PowerLosses Calculate(PfcConditions c, PowerDevice? high, PowerDevice? line,
        Func<CoreDesign> readCore, Func<WindingDesign> readWire, Func<CapacitorRipple> readCap, bool english = false)//计算功率损耗，返回一个 PowerLosses 对象，包含各项损耗和输出功率
    {
        var hf = EstimateLeg(c, high, true, english);
        var lf = EstimateLeg(c, line, false, english);
        LossItem copper, coreLoss, capacitor;
        try
        {
            var core = readCore();
            coreLoss = EstimateCore(c, core, english);
            try
            {
                var wire = readWire();
                // First-layer mean length around the coated stack, copper at 20 °C.
                double length = (core.PerimeterMm + Math.PI * wire.DiameterMm) * core.Turns / 1000;
                double ohms = 0.01724 * length / wire.CopperMm2;
                copper = new(Text(english, "绕组铜损", "Copper"), wire.Amps * wire.Amps * ohms,
                    Text(english, $"{core.Turns} 匝 · 约 {length:F2} m，20 °C 直流电阻 {ohms * 1000:F2} mΩ，{(wire.Manual ? "手填" : "总览")}电流 {wire.Amps:F2} A", $"{core.Turns} turns · approx. {length:F2} m, DCR {ohms * 1000:F2} mΩ at 20 °C, {wire.Amps:F2} A ({(wire.Manual ? "manual" : "Overview")})"));
            }
            catch (ArgumentException e) { copper = new(Text(english, "绕组铜损", "Copper"), null, e.Message); }
        }
        catch (ArgumentException e)
        {
            copper = new(Text(english, "绕组铜损", "Copper"), null, e.Message);
            coreLoss = new(Text(english, "磁芯损耗", "Core"), null, e.Message);
        }
        try
        {
            var cap = readCap();
            capacitor = new(Text(english, "电容 ESR 损耗", "Capacitor ESR"), cap.Loss, Text(english, $"{cap.Count} 只并联 · 低频 {cap.LowRms:F2} A / {cap.LowOhms * 1000:G5} mΩ，", $"{cap.Count} in parallel · LF {cap.LowRms:F2} A / {cap.LowOhms * 1000:G5} mΩ, ") +
                Text(english, $"高频 {cap.HighRms:F2} A / {cap.HighOhms * 1000:G5} mΩ（{(cap.MeasuredHigh.HasValue ? "手填" : "估算")}）", $"HF {cap.HighRms:F2} A / {cap.HighOhms * 1000:G5} mΩ ({(cap.MeasuredHigh.HasValue ? "manual" : "estimated")})"));
        }
        catch (ArgumentException e) { capacitor = new(Text(english, "电容 ESR 损耗", "Capacitor ESR"), null, e.Message); }
        return new([hf.Conduction, lf.Conduction, hf.Switching!, copper, coreLoss, capacitor], c.Watts);
    }

    // Infineon dynamic characteristics, typical values: SiC Etot [µJ] at VDD, ID;
    // Si and GaN tr, tf [ns]. One hard-switching pair of edges per PWM cycle.
    private static LossItem Switching(PowerDevice part, double bus, double avg, double khz, bool english, PfcWaveform? wave)//估算开关损耗，返回一个 LossItem 对象，包含开关损耗和详细说明
    {
        string name = Text(english, "高频开关", "HF switching");
        // Infineon dynamic characteristics (see PowerDevice.Source): Etot for
        // hard switching; Eoff alone for ideal zero-current turn-on. Integrate
        // Ipk*f over the line cycle before scaling the reference energy.
        LossItem Energy(double uj, double off, double volts, double amps) => wave != null
            ? new(name, off * (bus / volts) * wave.TurnOffAmpKHz / amps / 1000,
                Text(english, $"{part.Model} · Eoff {off} μJ（{volts} V / {amps} A），按峰值电流与频率逐相位折算，仅计关断",
                    $"{part.Model} · Eoff {off} µJ at {volts} V / {amps} A, scaled by peak current and frequency. Turn-off only."))
            : new(name,
            uj * (bus / volts) * (avg / amps) * khz / 1000,
            Text(english, $"{part.Model} · 参考 {uj} μJ（{volts} V / {amps} A），按母线电压和整流平均电流线性折算", $"{part.Model} · {uj} μJ at {volts} V / {amps} A, scaled to bus voltage and average rectified current"));
        LossItem Overlap(double rise, double fall) => wave != null
            ? new(name, 0.5 * bus * wave.TurnOffAmpKHz * fall * 1e-6,
                Text(english, $"{part.Model} · 下降时间 {fall} ns，按关断峰值和频率积分，仅计关断交叠。",
                    $"{part.Model} · {fall} ns fall time, integrated peak current × frequency. Turn-off overlap only."))
            : new(name,
            0.5 * bus * avg * (rise + fall) * khz * 1e-6,
            Text(english, $"{part.Model} · 按典型上升 / 下降时间 {rise} / {fall} ns 估算交叠损耗，不含反向恢复和输出电容损耗", $"{part.Model} · overlap from rise/fall times {rise}/{fall} ns. Excludes reverse recovery and output capacitance."));
        if (part.RiseNs is decimal rise && part.FallNs is decimal fall) return Overlap((double)rise, (double)fall);
        return part.Model switch
        {
            "IMW65R050M2H" => Energy(120, 11, 400, 18.2),
            "IMZA65R026M2H" => Energy(76, 33, 400, 34.5),
            "IMZA65R015M2H" => Energy(222, 138, 400, 64.2),
            "IMZA120R040M2H" => Energy(237, 45, 800, 18),
            "IGT65R055D2" => Overlap(8, 14),
            "IGT65R025D2" => Overlap(12, 9),
            "IGL65R110D2" => Overlap(7, 20),
            "IPW65R041CFD7" => Overlap(12, 3),
            "IPW60R070CFD7" => Overlap(23, 6),
            "IPP60R099P7" => Overlap(15, 5),
            _ => new(name, null, Text(english, "缺少该型号的开关参数。", "No switching data for this model."))
        };
    }

    private static LossItem EstimateCore(PfcConditions c, CoreDesign core, bool english)//估算磁芯损耗，返回一个 LossItem 对象，包含磁芯损耗和详细说明
    {
        // Magnetics Powder Core Catalog pp. 67, 109, 173, 180, 183: Kool Mµ toroids,
        // 60 µ, mW/cm³ = 44.30 Bpk[T]^1.988 f[kHz]^1.541. Average over a line half-cycle.
        double khz = c.KHz!.Value, peak = Math.Sqrt(2) * c.Input!.Value, output = c.Output!.Value;
        string name = Text(english, "磁芯损耗", "Core");
        if (c.WaveError is string error) return new(name, null, error);
        if (c.Wave is { } w)
        {
            if (w.MinKHz < 5 - 1e-9 || w.MaxKHz > 300 + 1e-9)
                return new(name, null, Text(english, $"{w.Frequencies} 超出磁芯曲线范围（5–300 kHz），请调整电感或限频。", $"{w.Frequencies} exceeds the core curve (5–300 kHz). Adjust L or cap the frequency."));
            double scale = core.MicroHenries / (2 * core.Turns * core.AreaMm2);
            double ac = scale * w.Peak;
            if (ac > .5) return new(name, null, Text(english, "交流磁通幅值超出 0.5 T 曲线范围。", "AC flux amplitude exceeds 0.5 T."));
            double loss = 44.30 * Math.Pow(scale, 1.988) * w.CoreMoment * core.VolumeCm3 / 1000;
            return new(name, loss, Text(english, $"{core.Code} × {core.Count} · {w.Frequencies}，交流磁通幅值最高 {ac * 1000:F1} mT，按半周积分。",
                $"{core.Code} × {core.Count} · {w.Frequencies}, max AC flux {ac * 1000:F1} mT. Half-cycle average."));
        }
        if (khz is < 5 or > 300) return new(name, null, Text(english, "开关频率超出磁芯曲线范围（5 至 300 kHz）。", "Switching frequency outside the core curve (5–300 kHz)."));
        const int samples = 256;
        double sum = 0, maxB = 0;
        for (int i = 0; i < samples; i++)
        {
            double v = peak * Math.Sin(Math.PI * (i + 0.5) / samples);
            double b = v * (1 - v / output) * 1000 / (2 * khz * core.Turns * core.AreaMm2);
            maxB = Math.Max(maxB, b);
            sum += Math.Pow(b, 1.988);
        }
        if (maxB > .5) return new(name, null, Text(english, "交流磁通密度超出磁芯曲线范围，请检查电感设计。", "AC flux density is outside the core curve. Check the inductor design."));
        double watts = 44.30 * Math.Pow(khz, 1.541) * sum / samples * core.VolumeCm3 / 1000;
        return new(name, watts, Text(english, $"Kool Mµ 60 · {core.Code} × {core.Count}，{core.Turns} 匝，交流磁通幅值最高 {maxB * 1000:F1} mT。按半周平均估算。", $"Kool Mµ 60 · {core.Code} × {core.Count}, {core.Turns} turns, peak AC flux {maxB * 1000:F1} mT. Half-cycle average."));
    }
}
