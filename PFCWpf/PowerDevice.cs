using System.Globalization;

namespace PFCWpf;

internal sealed record PowerDevice(string Model, string Family, string Package, int Volts, int Amps,
    decimal Conduction, decimal GateCharge)
{
    public const string Sic = "SiC MOSFET", Gan = "GaN HEMT", Si = "硅 MOSFET", Igbt = "IGBT";
    public static readonly string[] HighTypes = [Sic, Gan, Si], LineTypes = [Si, Igbt];
    public string JunctionText => JunctionRange is { } t ? $"{t.Min} ~ {t.Max} °C" : "—";
    public string? CurrentNote => Model == "IMZA120R040M2H"
        ? Ui.T("手册首页与表 2 的电流标注不一致。此处按表 2 取壳温 25 °C 时的 48 A，壳温 100 °C 时为 34 A。", "The cover and Table 2 differ. Table 2 specifies 48 A at 25 °C and 34 A at 100 °C case temperature.") : null;
    public string Source => Family == Sic || Model == "IGL65R110D2"
        ? $"https://www.infineon.com/assets/row/public/documents/24/49/infineon-{Model.ToLowerInvariant()}-datasheet-en.pdf"
        : $"https://www.infineon.com/part/{Model}";
    public string ConductionText => Family == Igbt ? $"{Conduction} V" : $"{Conduction} mΩ";
    public string ConductionName => Family == Igbt ? "典型饱和压降" : "最大导通电阻";
    // Only families offered for the line arm have a junction-temperature filter.
    public (int Min, int Max)? JunctionRange => Family switch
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

    public static PowerDevice? Find(string? model) => Array.Find(Catalog, d => d.Model == model);
}

internal sealed record DeviceArm(string Family, string Package = DeviceArm.AllPackages, string Voltage = "", string Current = "",
    string Limit = "", string Characteristic = "", int VoltageUnit = 0, int CurrentUnit = 0,
    string? Preview = null, string? Applied = null)
{
    public const string AllPackages = "全部封装";
    public static string[] Packages(string family) =>
        [AllPackages, .. PowerDevice.Catalog.Where(d => d.Family == family).Select(d => d.Package).Distinct()];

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

    public PowerDevice[] Matches(bool high, decimal output)
    {
        var minV = Math.Max(output, (Read(Voltage, Ui.T("最低耐压", "Minimum voltage")) ?? 0) * (VoltageUnit == 1 ? 1000 : 1));
        var minA = (Read(Current, Ui.T("最小连续电流", "Minimum current")) ?? 0) * (CurrentUnit == 1 ? .001m : 1);
        var limit = Read(Limit, Family == PowerDevice.Igbt ? Ui.T("饱和压降上限", "VCE(sat) limit") : Ui.T("导通电阻上限", "RDS(on) limit"));
        var extra = Read(Characteristic, high ? Ui.T("栅极电荷上限", "Gate charge limit") : Ui.T("参考结温", "Junction temperature"), !high);
        return PowerDevice.Catalog.Where(d => d.Family == Family && (Package == AllPackages || d.Package == Package)
            && d.Volts >= minV && d.Amps >= minA && (limit == null || d.Conduction <= limit)
            && (extra == null || (high ? d.GateCharge <= extra : d.JunctionRange is { } t && extra >= t.Min && extra <= t.Max))).ToArray();
    }
}
