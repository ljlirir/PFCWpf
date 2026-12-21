namespace PFCWpf;

internal sealed record WireGauge(int Awg, double Bare, double Coated)//导线规格类，包含 AWG 号、裸铜直径和绝缘直径，单位为毫米
{
    // Nominal AWG copper diameters (mm); heavy-build ODs converted from Magnetics Wire Table (cm).
    // https://www.mag-inc.com/Media/Magnetics/File-Library/Product%20Literature/Powder%20Core%20Literature/Wire-Table.pdf
    private static readonly WireGauge[] Sizes = [
        new(14, 1.628, 1.715), new(15, 1.45, 1.529), new(16, 1.291, 1.369), new(17, 1.15, 1.224),
        new(18, 1.024, 1.095), new(19, .912, 0.98), new(20, .812, 0.879), new(21, .723, 0.785),
        new(22, .644, 0.701), new(23, .573, 0.632), new(24, .511, 0.566), new(25, .455, 0.505),
        new(26, .405, 0.452), new(27, .361, 0.409), new(28, .321, 0.366), new(29, .286, 0.33),
        new(30, .255, 0.295), new(31, .227, 0.267), new(32, .202, 0.241), new(33, .18, 0.216),
        new(34, .16, 0.1905), new(35, .143, 0.1702), new(36, .127, 0.1524), new(37, .113, 0.1397),
        new(38, .101, 0.1245), new(39, .09, 0.1092), new(40, .08, 0.0965)
    ];

    internal sealed record Choice(WireGauge Gauge, int Strands, double? Fill);

    internal static Choice? Suggest(double amps, double maxDensity, double? khz,
        Ring ring, double? turns, double? maxFill)//根据电流、最大电流密度、频率、磁芯、绕组匝数和最大窗口占用率计算推荐导线规格，若没有合适的导线则返回 null
    {
        // Current density sets minimum copper. Prefer d <= 2 skin depths in copper
        // at 20 °C, then the fewest strands fitting the window. This is not an AC loss model.
        double maxBare = khz is > 0 ? 2e3 * Math.Sqrt(1.724e-8 / (Math.PI * 4e-7 * Math.PI * khz.Value * 1000)) : double.MaxValue;
        var candidates = new List<Choice>();
        foreach (var wire in Sizes)
        {
            if (wire.Bare > maxBare) continue;
            double strands = Math.Ceiling(4 * amps / (Math.PI * wire.Bare * wire.Bare * maxDensity));
            if (strands is < 1 or > 10000) continue;
            double? fill = turns.HasValue ? ring.WindowFill(turns.Value, (int)strands, wire.Coated) : null;
            candidates.Add(new(wire, (int)strands, fill));
        }
        return candidates.Where(c => c.Fill == null || c.Fill <= (maxFill ?? 100))
            .OrderBy(c => c.Strands).ThenBy(c => c.Gauge.Bare).FirstOrDefault();
    }
}
