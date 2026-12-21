using System.Globalization;
using System.Text.Json.Serialization;

namespace PFCWpf;

internal sealed record PowerDevice(string Model, string Family, string Package, decimal Volts, decimal Amps,
    decimal Conduction, decimal GateCharge, string? Manufacturer = null, decimal? RiseNs = null,
    decimal? FallNs = null, decimal? DiodeVf = null, decimal? MinTj = null, decimal? MaxTj = null)//器件参数类，包含型号、类型、封装、额定电压、额定电流、导通电阻、栅极电荷、制造商、上升时间、下降时间、二极管正向压降、结温下限和结温上限等参数
{
    public const string Sic = "SiC MOSFET", Gan = "GaN HEMT", Si = "硅 MOSFET", Igbt = "IGBT";
    public static readonly string[] HighTypes = [Sic, Gan, Si], LineTypes = [Si, Igbt];
    [JsonIgnore] public bool Custom => Manufacturer != null;
    [JsonIgnore] public string Maker => Manufacturer ?? Ui.T("英飞凌", "Infineon");
    [JsonIgnore] public string JunctionText => JunctionRange is { } t ? $"{t.Min} ~ {t.Max} °C" : "—";
    [JsonIgnore] public string? CurrentNote => Model == "IMZA120R040M2H"
        ? Ui.T("手册首页与表 2 的电流标注不一致。此处按表 2 取壳温 25 °C 时的 48 A，壳温 100 °C 时为 34 A。", "The cover and Table 2 differ. Table 2 specifies 48 A at 25 °C and 34 A at 100 °C case temperature.") : null;
    [JsonIgnore] public string Source => Family == Sic || Model == "IGL65R110D2"
        ? $"https://www.infineon.com/assets/row/public/documents/24/49/infineon-{Model.ToLowerInvariant()}-datasheet-en.pdf"
        : $"https://www.infineon.com/part/{Model}";
    [JsonIgnore] public string ConductionText => Family == Igbt ? $"{Conduction} V" : $"{Conduction} mΩ";
    [JsonIgnore] public string ConductionName => Family == Igbt ? "典型饱和压降" : "最大导通电阻";
    // Only families offered for the line arm have a junction-temperature filter.
    [JsonIgnore] public (decimal Min, decimal Max)? JunctionRange => Custom
        ? MinTj.HasValue && MaxTj.HasValue ? (MinTj.Value, MaxTj.Value) : null
        : Family switch
    {
        Si => (-55, 150), Igbt => (-40, 175), _ => null
    };

    // Infineon product pages (Source) and linked datasheets. DC current at Tc=25 °C,
    // RDS(on) max in mΩ at Tj=25 °C (SiC: 18 V, Si: 10 V), or VCE(sat) typ in V
    // at nominal IC and Tj=25 °C for IGBTs. Qg typ in nC at each datasheet's test point.
    // IMZA65R026M2H: table 5, 18 V drive. IMZA120R040M2H: table 2, Tc=25 °C.
    public static readonly PowerDevice[] Catalog =
    [
        new("IMW65R050M2H",  Sic, "TO-247-3", 650, 38, 62, 22),
        new("IMZA65R026M2H", Sic, "TO-247-4", 650, 64, 33, 42),
        new("IMZA65R015M2H", Sic, "TO-247-4", 650, 103, 18, 79),
        new("IMZA120R040M2H", Sic, "TO-247-4", 1200, 48, 51, 39),
        new("IGT65R055D2", Gan, "TOLL", 650, 31, 66, 4.7m),
        new("IGT65R025D2", Gan, "TOLL", 650, 70, 30, 11),
        new("IGL65R110D2", Gan, "ThinPAK 8×8", 650, 16, 140, 2.4m),
        new("IPW65R041CFD7", Si, "TO-247-3", 650, 50, 41, 102),
        new("IPW60R070CFD7", Si, "TO-247-3", 600, 31, 70, 67),
        new("IPP60R099P7", Si, "TO-220", 600, 31, 99, 45),
        new("IKW30N65H5", Igbt, "TO-247-3", 650, 55, 1.65m, 70),
        new("IKW40N65H5", Igbt, "TO-247-3", 650, 74, 1.65m, 95),
        new("IKW50N65H5", Igbt, "TO-247-3", 650, 80, 1.65m, 120)
    ];

    internal void ValidateCustom()//检查自定义器件的有效性，若无效则抛出异常
    {
        static bool Invalid(string? text) => string.IsNullOrWhiteSpace(text) || text.Length > 40 ||
            text != text.Trim() || text.Any(char.IsControl);
        if (Invalid(Model) || Invalid(Manufacturer) || Invalid(Package) || Package == DeviceArm.AllPackages ||
            !HighTypes.Contains(Family) && !LineTypes.Contains(Family))
            throw new ArgumentException(Ui.T("请填写厂家、型号、类型和具体封装。", "Enter manufacturer, model, type and package."));
        if (Volts is <= 0 or > 1000000 || Amps is <= 0 or > 1000000 || Conduction is <= 0 or > 1000000 ||
            GateCharge is <= 0 or > 1000000 || RiseNs is <= 0 or > 1000000 || FallNs is <= 0 or > 1000000 ||
            DiodeVf is <= 0 or > 1000)
            throw new ArgumentException(Ui.T("额定值和器件参数须为有效正数。", "Ratings and device values must be positive and in range."));
        if (RiseNs.HasValue != FallNs.HasValue || (Family == Igbt ? RiseNs.HasValue : DiodeVf.HasValue))
            throw new ArgumentException(Ui.T("请核对器件类型，上升和下降时间须同时填写或同时留空。", "Check type and provide both rise and fall times or neither."));
        if (MinTj.HasValue != MaxTj.HasValue || MinTj < -273.15m || MaxTj > 2000 || MinTj >= MaxTj)
            throw new ArgumentException(Ui.T("结温范围须成对填写，且 −273.15 ≤ 下限 < 上限 ≤ 2000 °C。", "Provide both temperatures with −273.15 ≤ min < max ≤ 2000 °C."));
    }
}

internal sealed record DeviceFilter(decimal Volts, decimal Amps, decimal? Limit, decimal? Extra, bool High)//器件筛选条件类，包含最低耐压、最小连续电流、导通电阻上限、栅极电荷上限或参考结温以及是否为高频桥臂等参数
{
    internal bool Accepts(DeviceArm arm, PowerDevice d) => d.Family == arm.Family &&
        (arm.Package == DeviceArm.AllPackages || d.Package == arm.Package) && d.Volts >= Volts && d.Amps >= Amps &&
        (Limit == null || d.Conduction <= Limit) && (Extra == null || (High ? d.GateCharge <= Extra :
            d.JunctionRange is { } t && Extra >= t.Min && Extra <= t.Max));
}

internal sealed record DeviceArm(string Family, string Package = DeviceArm.AllPackages, string Voltage = "", string Current = "",
    string Limit = "", string Characteristic = "", int VoltageUnit = 0, int CurrentUnit = 0,
    string? Preview = null, string? Applied = null, string VoltageMargin = "", string CurrentMargin = "")//器件桥臂参数类，包含类型、封装、耐压、连续电流、导通电阻上限、栅极电荷上限或参考结温、耐压单位、连续电流单位、预览型号、已应用型号以及耐压裕量和电流裕量等参数
{
    public const string AllPackages = "全部封装";
    public static bool TryNumber(string text, out decimal value) =>
        decimal.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
        decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    public static decimal? Read(string text, string label, bool temperature = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (!TryNumber(text, out var value) || value > 1e12m || (temperature ? value < -273.15m : value <= 0))
            throw new ArgumentException(temperature ? Ui.T("参考结温须为不低于 −273.15 °C 的数值。", "Junction temperature must be at least −273.15 °C.") : Ui.T($"{label}须为正数，最大 10¹²。", $"{label} must be positive and at most 10¹²."));
        return value;
    }

    private static decimal Margin(string text, string label)//根据耐压裕量或电流裕量计算倍率，返回倍率值
    {
        if (string.IsNullOrWhiteSpace(text)) return 1;
        if (!TryNumber(text, out var value) || value is < 0 or > 10000)
            throw new ArgumentException(Ui.T($"{label}应为 0 至 10000%。", $"{label} must be 0–10000%."));
        return 1 + value / 100;
    }

    // Preliminary continuous-current screen, using path RMS including the triangular pulses in CrM/DCM.
    internal DeviceFilter Filter(bool high, PfcConditions supply)//根据工况参数计算器件筛选条件，返回一个 DeviceFilter 对象
    {
        var bus = (decimal)(supply.Output ?? 0) * Margin(VoltageMargin, Ui.T("耐压裕量", "Voltage margin"));
        var rms = (decimal)(supply.PathRms ?? 0) * Margin(CurrentMargin, Ui.T("电流裕量", "Current margin"));
        var minV = Math.Max(bus, (Read(Voltage, Ui.T("最低耐压", "Minimum voltage")) ?? 0) * (VoltageUnit == 1 ? 1000 : 1));
        var minA = Math.Max(rms, (Read(Current, Ui.T("最小连续电流", "Minimum current")) ?? 0) * (CurrentUnit == 1 ? .001m : 1));
        var limit = Read(Limit, Family == PowerDevice.Igbt ? Ui.T("饱和压降上限", "VCE(sat) limit") : Ui.T("导通电阻上限", "RDS(on) limit"));
        var extra = Read(Characteristic, high ? Ui.T("栅极电荷上限", "Gate charge limit") : Ui.T("参考结温", "Junction temperature"), !high);
        return new(minV, minA, limit, extra, high);
    }
}
