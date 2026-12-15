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

    // Single-phase totem-pole boost in rectifier operation. Within each arm the two
    // identical devices share conduction time; the whole arm carries the line current.
    internal static PowerLosses Calculate(PfcConditions c, PowerDevice? high, PowerDevice? line,
        Func<CoreDesign> readCore, Func<WindingDesign> readWire, Func<CapacitorRipple> readCap)
    {
        string? modeError = c.Mode == "CCM" ? null : $"当前为 {c.Mode}，此项仅支持 CCM。";
        string? busError = c.VoltageError ?? modeError;
        string? currentError = busError ?? (c.InputRms == null ? "请在总览补充输出功率、效率和功率因数。" : null);
        string? DeviceError(PowerDevice? part, string arm) => currentError ??
            (part == null ? $"请在器件选型中应用{arm}桥臂型号。" :
            part.Volts < c.Output ? $"{part.Model} 耐压不足，请重新选型。" : null);
        string? highError = DeviceError(high, "高频"), lineError = DeviceError(line, "工频");
        double? avg = 2 * Math.Sqrt(2) / Math.PI * c.InputRms;
        var highOn = Conduction("高频桥臂导通", high, highError);
        var lineOn = Conduction("工频桥臂导通", line, lineError);
        LossItem Conduction(string title, PowerDevice? part, string? error)
        {
            if (error != null || part == null) return new(title, null, error ?? "未应用器件");
            if (part.Family == PowerDevice.Igbt)
            {
                // Rectification uses the antiparallel diode, not the forward VCE(sat).
                // Infineon IKW30/40/50N65H5, static characteristics, VF typ. at 25 °C.
                double? vf = part.Model switch { "IKW30N65H5" => 1.55, "IKW40N65H5" or "IKW50N65H5" => 1.45, _ => null };
                return vf == null ? new(title, null, "缺少反并联二极管压降。") :
                    new(title, avg * vf, $"{part.Model} · 反并联二极管 {vf} V × 整流平均电流 {avg:F2} A");
            }
            return new(title, c.InputRms * c.InputRms * (double)part.Conduction / 1000,
                $"{part.Model} · {c.InputRms:F2} A 有效值，25 °C 最大导通电阻 {part.ConductionText}");
        }
        var sw = (highError ?? c.SwitchingError) is string problem ? new LossItem("高频开关", null, problem) :
            Switching(high!, c.Output!.Value, avg!.Value, c.KHz!.Value);

        LossItem copper, coreLoss, capacitor;
        try
        {
            var core = readCore();
            coreLoss = EstimateCore(c, core);
            try
            {
                var wire = readWire();
                // First-layer mean length around the coated stack, copper at 20 °C.
                double length = (core.PerimeterMm + Math.PI * wire.DiameterMm) * core.Turns / 1000;
                double ohms = 0.01724 * length / wire.CopperMm2;
                copper = new("绕组铜损", wire.Amps * wire.Amps * ohms,
                    $"{core.Turns} 匝 · 约 {length:F2} m，20 °C 直流电阻 {ohms * 1000:F2} mΩ，{(wire.Manual ? "手填" : "总览")}电流 {wire.Amps:F2} A");
            }
            catch (ArgumentException e) { copper = new("绕组铜损", null, e.Message); }
        }
        catch (ArgumentException e)
        {
            copper = new("绕组铜损", null, e.Message);
            coreLoss = new("磁芯损耗", null, e.Message);
        }
        try
        {
            var cap = readCap();
            capacitor = new("电容 ESR 损耗", cap.Loss, $"{cap.Count} 只并联 · 低频 {cap.LowRms:F2} A / {cap.LowOhms * 1000:G5} mΩ，" +
                $"高频 {cap.HighRms:F2} A / {cap.HighOhms * 1000:G5} mΩ（{(cap.MeasuredHigh.HasValue ? "手填" : "估算")}）");
        }
        catch (ArgumentException e) { capacitor = new("电容 ESR 损耗", null, e.Message); }
        return new([highOn, lineOn, sw, copper, coreLoss, capacitor], c.Watts);
    }

    // Infineon dynamic characteristics, typical values: SiC Etot [µJ] at VDD, ID;
    // Si and GaN tr, tf [ns]. One hard-switching pair of edges per PWM cycle.
    private static LossItem Switching(PowerDevice part, double bus, double avg, double khz)
    {
        const string name = "高频开关";
        LossItem Energy(double uj, double volts, double amps) => new(name,
            uj * (bus / volts) * (avg / amps) * khz / 1000,
            $"{part.Model} · 参考 {uj} μJ（{volts} V / {amps} A），按母线电压和整流平均电流线性折算");
        LossItem Overlap(double rise, double fall) => new(name,
            0.5 * bus * avg * (rise + fall) * khz * 1e-6,
            $"{part.Model} · 按典型上升 / 下降时间 {rise} / {fall} ns 估算交叠损耗，不含反向恢复和输出电容损耗");
        return part.Model switch
        {
            "IMW65R050M2H" => Energy(120, 400, 18.2),
            "IMZA65R026M2H" => Energy(76, 400, 34.5),
            "IMZA65R015M2H" => Energy(222, 400, 64.2),
            "IMZA120R040M2H" => Energy(237, 800, 18),
            "IGT65R055D2" => Overlap(8, 14),
            "IGT65R025D2" => Overlap(12, 9),
            "IGL65R110D2" => Overlap(7, 20),
            "IPW65R041CFD7" => Overlap(12, 3),
            "IPW60R070CFD7" => Overlap(23, 6),
            "IPP60R099P7" => Overlap(15, 5),
            _ => new(name, null, "缺少该型号的开关参数。")
        };
    }

    private static LossItem EstimateCore(PfcConditions c, CoreDesign core)
    {
        // Magnetics Powder Core Catalog pp. 67, 109, 173, 180, 183: Kool Mµ toroids,
        // 60 µ, mW/cm³ = 44.30 Bpk[T]^1.988 f[kHz]^1.541. Average over a line half-cycle.
        double khz = c.KHz!.Value, peak = Math.Sqrt(2) * c.Input!.Value, output = c.Output!.Value;
        const string name = "磁芯损耗";
        if (khz is < 5 or > 300) return new(name, null, "开关频率超出磁芯曲线范围（5 至 300 kHz）。");
        const int samples = 256;
        double sum = 0, maxB = 0;
        for (int i = 0; i < samples; i++)
        {
            double v = peak * Math.Sin(Math.PI * (i + 0.5) / samples);
            double b = v * (1 - v / output) * 1000 / (2 * khz * core.Turns * core.AreaMm2);
            maxB = Math.Max(maxB, b);
            sum += Math.Pow(b, 1.988);
        }
        if (maxB > .5) return new(name, null, "交流磁通密度超出磁芯曲线范围，请检查电感设计。");
        double watts = 44.30 * Math.Pow(khz, 1.541) * sum / samples * core.VolumeCm3 / 1000;
        return new(name, watts, $"Kool Mµ 60 · {core.Code} × {core.Count}，{core.Turns} 匝，交流磁通幅值最高 {maxB * 1000:F1} mT。按半周平均估算。");
    }
}
