using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PFCWpf;

public partial class InductorView
{
    private void Place(FrameworkElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        Sketch.Children.Add(element);
    }

    private void Label(string text, double x, double y, Brush brush, double size = 14)
    {
        var label = new TextBlock { Text = text, Foreground = brush, FontSize = size, FontWeight = FontWeights.SemiBold };
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Place(label, x - label.DesiredSize.Width / 2, y - label.DesiredSize.Height / 2);
    }

    private void Line(double x, double y, double x2, double y2, Brush brush) =>
        Sketch.Children.Add(new Line { X1 = x, Y1 = y, X2 = x2, Y2 = y2, Stroke = brush, StrokeThickness = 1.1 });

    private void Dimension(double x, double x2, double y)
    {
        Line(x, y, x2, y, Blue);
        foreach (var (end, dx) in new[] { (x, 6), (x2, -6) })
        {
            Line(end, y, end + dx, y - 3, Blue);
            Line(end, y, end + dx, y + 3, Blue);
        }
    }

    private void DrawCore()//绘制磁芯示意图
    {
        var ring = SelectedRing;
        double inner = 76 * ring.ID / ring.OD;
        var coating = new LinearGradientBrush(Color.FromRgb(112, 139, 162), Color.FromRgb(28, 49, 77), 48);
        var center = new Point(116, 94);
        Sketch.Children.Add(new Path { Fill = coating, Stroke = Muted, Data = new CombinedGeometry(GeometryCombineMode.Exclude,
            new EllipseGeometry(center, 76, 76), new EllipseGeometry(center, inner, inner)) });
        Dimension(116 - inner, 116 + inner, 96);
        Label(Ui.T("内径", "ID"), 116, 81, Muted, 12);
        Label($"{ring.ID:g}", 116, 110, Blue, 13);
        Line(40, 98, 40, 188, Muted);
        Line(192, 98, 192, 188, Muted);
        Dimension(40, 192, 183);
        Label(Ui.T($"外径  {ring.OD:g} mm", $"OD  {ring.OD:g} mm"), 116, 199, Blue);
        bool hasStack = TryNumber(StackCount.Text, out double layers) && layers <= 20 && layers == Math.Floor(layers);
        int count = hasStack ? (int)layers : 1;
        double h = Math.Min(112 / (double)count, 140 * ring.Height / ring.OD);
        double top = 94 - h * count / 2;
        for (int i = 0; i < count; i++)
            Place(new Rectangle { Fill = coating, Width = 130, Height = h - 1, RadiusX = 3, RadiusY = 3 }, 245, top + i * h);
        Label(hasStack ? Ui.T($"{count} 片叠加", $"Stack: {count}") : Ui.T("单片示意", "Single core"), 310, top - 17, Muted);
        if (hasStack) Label(Ui.T($"总高  {ring.Height * count:G5} mm", $"Height  {ring.Height * count:G5} mm"), 310, top + count * h + 18, Blue);
        Label(Ui.T($"单片高度  {ring.Height:g} mm", $"Each  {ring.Height:g} mm"), 310, 199, Muted, 13);
    }

    private void DrawWires(double bare, double coated, int count)//绘制导线示意图，bare为裸铜直径，coated为含漆外径，count为并绕股数
    {
        var copper = new RadialGradientBrush(Color.FromRgb(255, 203, 130), Color.FromRgb(200, 89, 26)) { GradientOrigin = new Point(.33, .27) };
        var varnish = new SolidColorBrush(Color.FromRgb(111, 54, 32));
        // Center the closest points of a hexagonal lattice and scale to the preview area.
        int shown = Math.Min(127, count);
        var points = (from i in Enumerable.Range(-7, 15) from j in Enumerable.Range(-7, 15)
                      let x = i + (j & 1) * .5 let y = j * Math.Sqrt(3) / 2
                      orderby Math.Round(x * x + y * y, 5), Math.Atan2(y, x) select new Point(x, y)).Take(shown).ToArray();
        var bounds = new Rect(points[0], points[0]);
        foreach (var p in points) bounds.Union(p);
        double pitch = 158 / (1 + Math.Max(bounds.Width, bounds.Height));
        foreach (var p in points)
        {
            double x = 112 + (p.X - bounds.Left - bounds.Width / 2) * pitch;
            double y = 94 + (p.Y - bounds.Top - bounds.Height / 2) * pitch;
            double d = .975 * pitch;
            Place(new Ellipse { Width = d, Height = d, Fill = varnish }, x - d / 2, y - d / 2);
            d *= bare / coated;
            Place(new Ellipse { Width = d, Height = d, Fill = copper }, x - d / 2, y - d / 2);
        }
        Label(count == shown ? Ui.T($"{count} 股并绕", $"Strands: {count}") : Ui.T($"{count} 股并绕（局部）", $"Strands: {count} (detail)"), 112, 195, Muted);
        Place(new Ellipse { Width = 100, Height = 100, Fill = varnish }, 261, 25);
        double diameter = 100 * bare / coated;
        Place(new Ellipse { Width = diameter, Height = diameter, Fill = copper }, 311 - diameter / 2, 75 - diameter / 2);
        Dimension(261, 361, 138);
        Label(Ui.T($"含漆外径  {coated:G5} mm", $"Coated  {coated:G5} mm"), 311, 158, Blue);
        Label(Ui.T($"裸铜直径  {bare:G5} mm", $"Bare  {bare:G5} mm"), 311, 184, Muted);
    }
}
