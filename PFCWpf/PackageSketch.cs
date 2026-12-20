using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace PFCWpf;

// Scalable package illustrations, not mechanical drawings or pin assignments.
internal static class PackageSketch
{
    public static DrawingImage Draw(PowerDevice device)//绘制器件封装示意图，返回一个 DrawingImage 对象
    {
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            var metal = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, .08) };
            metal.GradientStops.Add(new(Colors.SlateGray, 0));
            metal.GradientStops.Add(new(Colors.WhiteSmoke, .37));
            metal.GradientStops.Add(new(Colors.LightSteelBlue, .64));
            metal.GradientStops.Add(new(Colors.DimGray, 1));
            var resin = new LinearGradientBrush(Color.FromRgb(62, 72, 88), Color.FromRgb(17, 21, 29), 54);
            var edge = new SolidColorBrush(Color.FromRgb(12, 19, 29));
            var gloss = new Pen(new SolidColorBrush(Color.FromArgb(95, 203, 220, 242)), 0.9);
            var shade = new SolidColorBrush(Color.FromArgb(32, 43, 67, 106));
            bool smd = device.Family == PowerDevice.Gan;
            bool small = device.Package == "TO-220";
            bool thin = device.Package == "ThinPAK 8×8";
            int pins = device.Package == "TO-247-4" ? 4 : 3;
            double w = smd ? 114 : small ? 69 : 92;
            double h = smd ? (thin ? 112 : 89) : 112;
            double top = small ? 33 : 0;
            double depth = thin ? 4 : 9;
            dc.PushTransform(new RotateTransform(smd ? 27 : 23));
            dc.PushTransform(new SkewTransform(-9, 0));
            dc.PushTransform(new ScaleTransform(1, smd ? .8 : .87));
            dc.DrawRoundedRectangle(shade, null, new Rect(12, 13, w, h), 6, 6);
            if (smd)
            {
                for (int i = 0; i < 8; i++)
                {
                    double x = 6 + i * 13.3;
                    dc.DrawRoundedRectangle(metal, null, new Rect(x, h - 2, 9, thin ? 8 : 19), 1, 1);
                    if (!thin) dc.DrawRectangle(gloss.Brush, null, new Rect(x, h + 12, 9, 2));
                }
            }
            else
            {
                for (int i = 0; i < pins; i++)
                {
                    double x = (w - 25) * i / (pins - 1) + 12.5;
                    dc.DrawRectangle(shade, null, new Rect(x + 5, h, 6, 66));
                    dc.DrawRectangle(metal, null, new Rect(x - 2, h, 6, 63));
                    dc.DrawRectangle(metal, null, new Rect(x - 4, h, 10, 19));
                    dc.DrawRectangle(gloss.Brush, null, new Rect(x - 4, h + 17, 10, 1.5));
                }
            }
            if (small)
            {
                dc.DrawRoundedRectangle(metal, null, new Rect(1, 0, w - 2, top + 8), 3, 3);
                dc.DrawEllipse(edge, gloss, new Point(w / 2, 16), 10, 10);
                dc.DrawEllipse(Brushes.AliceBlue, null, new Point(w / 2 + 1, 17), 8, 8);
            }
            for (int i = (int)depth; i > 0; i--)
                dc.DrawRoundedRectangle(edge, null, new Rect(i * .75, top + i, w, h - top), 4, 4);
            dc.DrawRoundedRectangle(resin, gloss, new Rect(0, top, w, h - top), 4, 4);
            if (!smd && !small)
            {
                dc.DrawEllipse(edge, gloss, new Point(w / 2, 22), 11, 11);
                dc.DrawEllipse(Brushes.AliceBlue, null, new Point(w / 2 + 2, 24), 8, 8);
                foreach (double x in new[] { 0.0, w })
                    dc.DrawEllipse(edge, null, new Point(x, 23), 3, 7);
            }
            dc.DrawEllipse(edge, gloss, new Point(10, h - 11), 2.7, 2.7);
            void Print(string text, double y, double size, bool bold)
            {
                var face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
                var label = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, Brushes.LightGray, 1);
                if (label.Width > w - 8)
                {
                    label.MaxTextWidth = w - 8;
                    label.MaxLineCount = 1;
                    label.Trimming = TextTrimming.CharacterEllipsis;
                }
                dc.DrawText(label, new Point((w - label.Width) / 2, y));
            }
            string mark = device.Family switch { PowerDevice.Sic => "SiC", PowerDevice.Gan => "GaN", PowerDevice.Igbt => "IGBT", _ => "Si" };
            double y = smd ? h / 2 - 22 : 47;
            Print(mark, y, 21, true);
            Print(device.Model, y + 31, small ? 8 : 9.2, false);
        }
        drawing.Freeze();
        return new DrawingImage(drawing);
    }
}
