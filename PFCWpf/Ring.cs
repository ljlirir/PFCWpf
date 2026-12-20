namespace PFCWpf;

// Magnetics, Kool Mµ 60µ single toroids: https://www.mag-inc.com/advanced-part-number-finder?pn=77
// Coated dimensions and path length in mm, Ae in mm², AL in nH/turn², Ve in cm³.
internal sealed record Ring(string Code, double OD, double ID, double Height, double Ae, double Al,
    double VolumeCm3, double PathMm)
{
    // Append only: version 1 scheme files use the index, not the display order of search results.
    internal static readonly Ring[] Catalog = [
        new("0077071A7", 33.66, 19.46, 11.43, 65.6, 61, 5.34, 81.4),
        new("0077439A7", 47.63, 23.32, 18.92, 199, 135, 21.4, 107.4),
        new("0077537A7", 54.90, 28.10, 15.30, 174, 104, 22.0, 126),
        new("0077381A7", 18.03, 9.02, 7.11, 23.2, 43, .96, 41.4),
        new("0077059A7", 23.62, 13.34, 8.38, 31.7, 43, 1.80, 56.7),
        new("0077351A7", 24.33, 13.77, 9.65, 38.8, 51, 2.28, 58.8),
        new("0077894A7", 27.69, 14.10, 11.94, 65.4, 75, 4.15, 63.5),
        new("0077423A7", 30, 17.4, 10.9, 66.5, 61, 4.84, 72.7),
        new("0077586A7", 35.18, 22.56, 9.78, 46.4, 38, 4.15, 89.5),
        new("0077076A7", 36.70, 21.54, 11.35, 67.8, 56, 6.09, 89.8),
        new("0077083A7", 40.77, 23.32, 15.37, 107, 81, 10.6, 98.4),
        new("0077392A7", 40.94, 21.27, 17.89, 153.7, 122, 14.6, 95.1),
        new("0077451A7", 43.84, 23.39, 17.27, 147.5, 108, 15.1, 102),
        new("0077726A7", 51.51, 24, 21.59, 262, 175, 29.7, 113.5),
        new("0077716A7", 51.69, 30.94, 14.35, 125, 73, 15.9, 127),
        new("0077599A7", 60.6, 33, 20.5, 237, 125, 33.9, 143),
        new("0077617A7", 63.09, 31.70, 25.91, 360, 189, 51.8, 144),
        new("0077737A7", 75.21, 44.4, 35.92, 497, 204, 91.4, 184),
        new("0077777A7", 78.94, 38.33, 26.85, 492, 205, 87.1, 177.2),
        new("0077867A7", 78.94, 48.21, 13.84, 176, 68, 34.5, 196),
        new("0077907A7", 78.94, 48.21, 17.02, 221, 85, 43.4, 196),
        new("0077339A7", 133.96, 77.19, 26.8, 678, 158, 220, 324)
    ];

    public string Name => $"{Code}  ·  Ø{OD:g}";
    public string Specs => $"Ø{OD:g} × {ID:g} × {Height:g} mm   ·   AL {Al:g}";
    internal double WindowFill(double turns, int strands, double coated) =>
        100 * turns * strands * Math.Pow(coated / ID, 2);

    // Magnetics Powder Cores Catalog (PDF pp. 65 and 130), Kool Mµ toroids, 60µ.
    // H[Oe] = 0.4π NI / le[cm]. Stacking increases Ae and AL, not le.
    internal double Field(double turns, double amps) => 4 * Math.PI * turns * amps / PathMm;
    // Interpolate between the zero-bias value and the first point (10 Oe).
    internal static double RetentionPercent(double h) => h < 10
        ? 100 + (RetentionPercent(10) - 100) * h / 10 : 1 / (.01 + 2.142e-6 * Math.Pow(h, 1.855));

    internal static double FluxTesla(double h)
    {
        if (h > 300) throw new ArgumentException(Ui.T("峰值磁场超出 300 Oe，请增加叠片或改选磁芯。",
            "Peak field exceeds 300 Oe. Add cores or select a different size."));
        // Interpolate from the origin to the first point of the B-H plot.
        if (h < 1) return h * FluxTesla(1);
        return Math.Pow((.03601 + .01721 * h + .0005401 * h * h) /
            (1 + .05624 * h + .0005156 * h * h), 1.577);
    }

    internal (int Turns, double Retention) Solve(double targetUh, double stackAl, double crestAmps)//计算所需匝数和磁芯保持率，targetUh 为目标电感量，stackAl 为叠片 AL 值，crestAmps 为峰值电流
    {
        double perTurn = Field(1, crestAmps);
        // Limit exploratory calculations to 300 Oe; out-of-chart points are flagged in the UI.
        int upper = (int)Math.Min(1_000_000, Math.Floor(300 / perTurn));
        // For exponent 1.855 < 2, biased L(N) is strictly increasing. Search for
        // the first whole turn meeting target, using unrounded retention throughout.
        bool Enough(int n) => stackAl * n * n * RetentionPercent(perTurn * n) / 100000 >= targetUh;
        if (upper < 1 || !Enough(upper))
            throw new ArgumentException(Ui.T("在 300 Oe 内无法达到目标电感量，请增加叠片或选更大磁芯。",
                "Target L cannot be reached within 300 Oe. Increase the stack or core size."));
        int lower = 1;
        while (lower < upper)
        {
            int mid = (lower + upper) / 2;
            if (Enough(mid)) upper = mid;
            else lower = mid + 1;
        }
        return (lower, RetentionPercent(perTurn * lower));
    }
}
