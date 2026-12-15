using Microsoft.Win32;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PFCWpf;

public partial class CapacitorView : UserControl
{
    private record Design(PfcConditions? Supply, string Limit = "", string Hold = "", string Floor = "",
        string Cap = "", string Count = "", int VoltUnit = 0, int TimeUnit = 0, int FloorUnit = 0, int CapUnit = 0,
        bool Estimate = true, string High = "", string LowEsr = "", string HighEsr = "", bool Voltage = true,
        string Rated = "", string Rating = "", string Tolerance = "", string Reserve = "");
    private static readonly Design Default = new(Supply: null);
    private readonly Design?[] drafts = new Design?[3];
    private readonly (string Name, TextBox[] Fields)[] sections;
    private int slot;
    private bool updating;
    private PfcConditions supply = PfcConditions.Empty;
    private int Page => RippleTab.IsChecked == true ? 1 : SelectionTab.IsChecked == true ? 2 : 0;
    private static readonly Brush Blue = new SolidColorBrush(Color.FromRgb(23, 100, 232));
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(82, 103, 132));
    private static readonly Brush Good = new SolidColorBrush(Color.FromRgb(0, 134, 80));
    private static readonly Brush Warn = new SolidColorBrush(Color.FromRgb(185, 78, 12));
    private static readonly double[] Volts = [1, .001], Seconds = [.001, 1], FloorVolts = [1, 1000], Farads = [1e-6, 1e-3, 1e-9];

    public CapacitorView()
    {
        InitializeComponent();
        foreach (var tab in new[] { CapacityTab, RippleTab, SelectionTab })
            tab.Checked += (_, _) => { Fields.ScrollToTop(); Refresh(); };
        sections = [("电容量计算", [Limit, Hold, Minimum, Cap, CountBox]), ("纹波分析", [High, LowEsr, HighEsr]),
                    ("电容选型", [Rated, Rating, Tolerance, Reserve])];
        foreach (var field in sections.SelectMany(section => section.Fields))
            field.TextChanged += (_, _) => Refresh();
        foreach (var choice in new[] { Auto, Manual, Voltage, Current }) choice.Checked += (_, _) => Refresh();
        BindUnit(Limit, LimitUnit, Volts);
        BindUnit(Hold, HoldUnit, Seconds);
        BindUnit(Minimum, MinimumUnit, FloorVolts);
        BindUnit(Cap, CapUnit, Farads);
        Scheme.SelectionChanged += (_, _) =>
        {
            if (Scheme.SelectedIndex < 0) return;
            drafts[slot] = Capture();
            slot = Scheme.SelectedIndex;
            supply = PfcConditions.Empty;
            Restore.Visibility = File.Exists(FileName) ? Visibility.Visible : Visibility.Collapsed;
            Apply(drafts[slot] ?? Default);
        };
        Apply(Default);
        if (File.Exists(FileName)) Restore.Visibility = Visibility.Visible;
    }

    private void BindUnit(TextBox field, ComboBox unit, double[] scales)
    {
        unit.SelectionChanged += (_, e) =>
        {
            if (updating || e.RemovedItems.Count == 0 || e.AddedItems.Count == 0) return;
            int old = unit.Items.IndexOf(e.RemovedItems[0]);
            if (TryNumber(field.Text, out var v)) field.Text = (v * scales[old] / scales[unit.SelectedIndex]).ToString("G12");
            Refresh();
        };
    }

    private static bool TryNumber(string text, out double value) =>
        (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
         double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) && double.IsFinite(value);

    private double Read(TextBox field, double max = 1e12, bool zero = false)
    {
        if (TryNumber(field.Text, out var v) && v <= max && (zero ? v >= 0 : v >= 1e-12)) return v;
        string name = System.Windows.Automation.AutomationProperties.GetName(field);
        string tab = field == Rated || field == Rating || field == Tolerance || field == Reserve ? "电容选型" :
            field == High || field == LowEsr || field == HighEsr ? "纹波分析" : field.IsDescendantOf(CapacityForm) ? "电容量计算" : "当前工况";
        if (string.IsNullOrWhiteSpace(field.Text)) throw new ArgumentException($"请在电容设计的{tab}中填写{name}。");
        throw new ArgumentException($"请检查{tab}中的“{name}”，需输入{(zero ? "非负数" : "正数")}，上限为 {max:G}。");
    }

    private string? ConditionError => supply.VoltageError ?? supply.LineError ??
        (supply.Watts == null ? "请在设计总览填写额定输出功率，用于计算电容量和纹波。" :
        Auto.IsChecked == true && supply.Mode != "CCM" ? $"当前为 {supply.Mode}，请在纹波分析中手动输入高频电流。" : null);

    internal CapacitorRipple ReadRipple()
    {
        if (ConditionError is string error) throw new ArgumentException(error);
        var bus = new BusConditions(supply.Input!.Value, supply.Output!.Value, supply.Hz!.Value, supply.Watts!.Value);
        double count = Read(CountBox, 999);
        if (count != Math.Floor(count)) throw new ArgumentException("电容量计算页的并联数量须为 1 至 999 的整数。");
        return new(bus, (int)count, Read(LowEsr, 1e6, true) / 1000, Read(HighEsr, 1e6, true) / 1000,
            Auto.IsChecked == true ? null : Read(High, 1e7, true));
    }

    private CapacitorBank Calculate()
    {
        var ripple = ReadRipple();
        var bus = ripple.Bus;
        double floor = Read(Minimum) * FloorVolts[MinimumUnit.SelectedIndex];
        if (floor >= bus.Output) throw new ArgumentException("电容量计算页的最低母线电压须低于输出电压。");
        double limit = Read(Limit) * Volts[LimitUnit.SelectedIndex];
        if (limit >= 2 * bus.Output) throw new ArgumentException("电容量计算页的允许纹波峰峰值应小于输出电压的两倍。");
        double c = Read(Cap, 1e13) * Farads[CapUnit.SelectedIndex];
        if (c is < 1e-10 or > 100) throw new ArgumentException("电容量计算页的单只电容量应在 0.1 nF 到 100 F 之间。");
        return new(ripple, limit, Read(Hold) * Seconds[HoldUnit.SelectedIndex], floor, c,
            Read(Tolerance, 99.99, true) / 100, Read(Rated), Read(Reserve, 99.99, true) / 100, Read(Rating));
    }

    private record Check(string Metric, string Value, string Problem, params (string Label, string Value, bool Ok)[] Lines);
    private static Check Inspect(CapacitorBank b, int page) => page switch
    {
        0 => new("所需有效容量", $"{b.Minimum * 1e6:F2} μF", b.CapacityOk ? "" : "容量不足",
            ("计入偏差后容量", $"{b.Effective * 1e6:G6} μF", b.Effective >= b.Minimum),
            ("母线纹波峰峰值", $"{b.Ripple:F2} V", b.Ripple <= b.Limit),
            ("掉电保持时间", $"{b.HoldTime * 1000:F2} ms", b.HoldTime >= b.HoldSeconds),
            ("母线储能", $"{b.StoredEnergy:F2} J", true)),
        1 => new("总纹波电流", $"{b.TotalRms:F2} A", !b.CurrentOk ? "电流超限" : b.Ripple > b.Limit ? "电压纹波超限" : "",
            ("低频电流有效值", $"{b.LowRms:F2} A", true), ("低频纹波 / 上限", $"{b.Ripple:F2} / {b.Limit:G5} V", b.Ripple <= b.Limit),
            ("单只电流 / 上限", $"{b.PerPart:F2} / {b.RatedAmps:G5} A", b.CurrentOk), ("整组 ESR 损耗", $"{b.Loss:F3} W", true)),
        _ => new("建议并联数量", b.Recommended is int n ? $"{n} 只" : b.Allowed <= b.Bus.Output ? "提高耐压" : "超过 999 只",
            !b.VoltageOk ? "耐压余量不足" : !b.CurrentOk ? "电流超限" : !b.CapacityOk ? "容量不足" : "",
            ("标称总容量", $"{b.SingleFarads * b.Count * 1e6:G6} μF", true),
            ("有效容量 / 需求", $"{b.Effective * 1e6:G6} / {b.Minimum * 1e6:F2} μF", b.CapacityOk),
            ("母线峰值 / 允许值", $"{b.Peak:F2} / {b.Allowed:G6} V", b.VoltageOk),
            ("单只电流 / 上限", $"{b.PerPart:F2} / {b.RatedAmps:G5} A", b.CurrentOk))
    };

    private string? MissingInput()
    {
        if (ConditionError is string error) return error;
        foreach (var (name, fields) in sections)
        {
            foreach (var field in fields)
            {
                if (!field.IsReadOnly && string.IsNullOrWhiteSpace(field.Text))
                    return $"请在“{name}”中填写{System.Windows.Automation.AutomationProperties.GetName(field)}。";
            }
        }
        return null;
    }

    private void Refresh(bool validate = false)
    {
        if (updating) return;
        updating = true;
        try
        {
            int page = Page;
            CapacityForm.Visibility = Photo.Visibility = page == 0 ? Visibility.Visible : Visibility.Collapsed;
            RippleForm.Visibility = page == 1 ? Visibility.Visible : Visibility.Collapsed;
            SelectionForm.Visibility = page == 2 ? Visibility.Visible : Visibility.Collapsed;
            Diagram.Visibility = page == 0 ? Visibility.Collapsed : Visibility.Visible;
            High.IsReadOnly = Auto.IsChecked == true;
            High.Foreground = High.IsReadOnly ? Blue : Foreground;
            (PreviewTitle.Text, Caption.Text, CheckTitle.Text) = page switch
            {
                1 => (Voltage.IsChecked == true ? "母线电压波形" : "低频电流波形", PfcConditions.Value(2 * supply.Hz, "Hz"), "纹波校核"),
                2 => ("电容组预览", "并联示意", "选型校核"),
                _ => ("电容预览", "外观示例", "容量校核")
            };
            Rows.Children.Clear();
            Sketch.Children.Clear();
            ErrorText.Text = "";
            ErrorText.Foreground = Warn;
            if (!validate && MissingInput() is string hint)
            {
                Status.Text = "未计算";
                Status.Foreground = Muted;
                Metric.Text = page switch { 1 => "总纹波电流", 2 => "建议并联数量", _ => "所需有效容量" };
                Result.Text = "—";
                ErrorText.Foreground = Muted;
                ErrorText.Text = hint;
                if (page > 0) Label("等待输入参数", 210, 106, Muted);
                if (High.IsReadOnly) High.Clear();
                Match.IsEnabled = false;
                Match.Content = "应用建议并联数量";
                return;
            }
            var b = Calculate();
            if (High.IsReadOnly) High.Text = b.HighRms.ToString("0.####");
            Match.IsEnabled = b.Recommended.HasValue;
            Match.Content = b.Recommended is int n ? $"应用建议数量（{n} 只并联）" : "请调整单只规格";
            if (page == 1) DrawWave(b);
            if (page == 2) DrawBank(b);
            var check = Inspect(b, page);
            Metric.Text = check.Metric;
            Result.Text = check.Value;
            Status.Text = check.Problem == "" ? "✓  满足要求" : "!  " + check.Problem;
            Status.Foreground = check.Problem == "" ? Good : Warn;
            foreach (var (label, value, ok) in check.Lines)
            {
                var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(new TextBlock { Text = label, Foreground = Muted, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Right,
                    Child = new TextBlock { Text = value, Foreground = ok ? Foreground : Warn, FontWeight = FontWeights.SemiBold, FontSize = 14 } });
                Rows.Children.Add(new Border { Child = row, BorderBrush = (Brush)FindResource("BorderBrushLight"),
                    BorderThickness = new Thickness(0, Rows.Children.Count == 0 ? 0 : 1, 0, 0) });
            }
        }
        catch (ArgumentException ex)
        {
            Metric.Text = "计算结果";
            Result.Text = "—";
            Status.Text = "待完善";
            Status.Foreground = Warn;
            ErrorText.Text = ex.Message;
            Match.IsEnabled = false;
            Match.Content = "请检查设计参数";
            if (High.IsReadOnly) High.Text = "";
            if (Page > 0) Label("请检查设计参数", 210, 106, Muted);
        }
        finally { updating = false; }
    }

    private void Match_Click(object sender, RoutedEventArgs e)
    {
        if (Calculate().Recommended is int n) CountBox.Text = n.ToString();
    }

    private void Label(string text, double x, double y, Brush brush, double size = 13)
    {
        var label = new TextBlock { Text = text, Foreground = brush, FontSize = size, FontWeight = FontWeights.SemiBold };
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(label, x - label.DesiredSize.Width / 2);
        Canvas.SetTop(label, y - label.DesiredSize.Height / 2);
        Sketch.Children.Add(label);
    }

    private void Stroke(double x1, double y1, double x2, double y2, Brush brush, double width = 1) =>
        Sketch.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = brush, StrokeThickness = width });

    private void DrawWave(CapacitorBank b)
    {
        bool voltage = Voltage.IsChecked == true;
        double dc = voltage ? b.Bus.Output : 0;
        double amplitude = voltage ? b.Ripple / 2 : b.LowRms * Math.Sqrt(2);
        double duration = 1000 / b.Bus.Hz;
        var grid = (Brush)FindResource("BorderBrushLight");
        Label(voltage ? "V" : "A", 32, 14, Muted);
        Label(voltage ? $"峰峰值  {b.Ripple:G5} V" : $"有效值  {b.LowRms:G5} A", 226, 14, Blue, 14);
        for (int k = 0; k <= 4; k++)
        {
            double x = 68 + 80 * k, y = 40 + 34 * k;
            Stroke(x, 40, x, 176, grid);
            Stroke(68, y, 388, y, k == 2 ? Muted : grid);
            Label($"{duration * k / 4:G4}", x, 193, Muted, 12);
            if (k % 2 == 0) Label($"{dc + (1 - k / 2) * amplitude:G5}", 32, y, Muted, 12);
        }
        Label("ms", 408, 193, Muted, 11);
        var trace = new Polyline { Stroke = Blue, StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round };
        for (int i = 0; i <= 320; i++)
        {
            double phase = i * Math.PI / 80;
            double sample = voltage ? b.ReactivePeak * Math.Sin(phase) + b.ResistivePeak * Math.Cos(phase) : amplitude * Math.Cos(phase);
            trace.Points.Add(new Point(68 + i, 108 + 68 * sample / amplitude));
        }
        Sketch.Children.Add(trace);
    }

    private void DrawBank(CapacitorBank b)
    {
        Label($"{b.Count} × {b.SingleFarads * 1e6:G6} μF   ·   {b.RatedVolts:G5} V", 210, 21, Foreground, 16);
        int shown = Math.Min(b.Count, 5);
        double spacing = Math.Min(106, 272d / Math.Max(1, shown - 1));
        double left = 210 - (shown - 1) * spacing / 2;
        Label("+", 27, 53, Blue, 19);
        Label("−", 27, 157, Muted, 19);
        Stroke(43, 53, 420 - left, 53, Blue, 2);
        Stroke(43, 157, 420 - left, 157, Muted, 2);
        for (int i = 0; i < shown; i++)
        {
            double x = left + i * spacing;
            if (b.Count > shown && i == 3) { Label("···", x, 105, Muted, 24); continue; }
            Stroke(x, 53, x, 99, Blue, 2);
            Stroke(x, 111, x, 157, Muted, 2);
            Stroke(x - 19, 99, x + 19, 99, Blue, 4);
            Stroke(x - 19, 111, x + 19, 111, Muted, 4);
            Label("+", x - 14, 84, Blue, 15);
            Label($"C{(i == shown - 1 ? b.Count : i + 1)}", x + 17, 133, Muted, 12);
            foreach (int y in new[] { 53, 157 })
            {
                var dot = new Ellipse { Width = 7, Height = 7, Fill = y == 53 ? Blue : Muted };
                Canvas.SetLeft(dot, x - 3.5); Canvas.SetTop(dot, y - 3.5); Sketch.Children.Add(dot);
            }
        }
        Label($"单只纹波电流  {b.PerPart:G4} A", 210, 189, b.CurrentOk ? Blue : Warn, 15);
    }

    private void OpenSchemeFolderButton_Click(object sender, RoutedEventArgs e) => SchemeFolderService.OpenSchemeFolder();
    private void Calculate_Click(object sender, RoutedEventArgs e) => Refresh(validate: true);
    private void Reset_Click(object sender, RoutedEventArgs e) => Apply(Default, Page);

    internal void SetConditions(PfcConditions conditions)
    {
        supply = conditions;
        ConditionsBar.Display(conditions);
        Refresh();
    }

    private Design Capture() => new(supply, Limit.Text, Hold.Text, Minimum.Text, Cap.Text, CountBox.Text,
        LimitUnit.SelectedIndex, HoldUnit.SelectedIndex, MinimumUnit.SelectedIndex, CapUnit.SelectedIndex,
        Auto.IsChecked == true, High.Text, LowEsr.Text, HighEsr.Text, Voltage.IsChecked == true,
        Rated.Text, Rating.Text, Tolerance.Text, Reserve.Text);

    private void Apply(Design d, int page = -1)
    {
        updating = true;
        if (page is -1 or 0)
        {
            (LimitUnit.SelectedIndex, HoldUnit.SelectedIndex, MinimumUnit.SelectedIndex, CapUnit.SelectedIndex) =
                (d.VoltUnit, d.TimeUnit, d.FloorUnit, d.CapUnit);
            (Limit.Text, Hold.Text, Minimum.Text, Cap.Text, CountBox.Text) = (d.Limit, d.Hold, d.Floor, d.Cap, d.Count);
        }
        if (page is -1 or 1)
        {
            (Auto.IsChecked, Manual.IsChecked) = (d.Estimate, !d.Estimate);
            (Voltage.IsChecked, Current.IsChecked) = (d.Voltage, !d.Voltage);
            (High.Text, LowEsr.Text, HighEsr.Text) = (d.High, d.LowEsr, d.HighEsr);
        }
        if (page is -1 or 2)
            (Rated.Text, Rating.Text, Tolerance.Text, Reserve.Text) = (d.Rated, d.Rating, d.Tolerance, d.Reserve);
        updating = false;
        Refresh();
    }

    private static string Folder => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PFC Design");
    private string FileName => System.IO.Path.Combine(Folder, $"Capacitor-{(char)('A' + slot)}.json");
    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (Capture() with { Supply = null } != Default && MessageBox.Show("载入将替换本页设计参数，工况仍由设计总览提供。是否继续？", "载入方案",
            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            var d = JsonSerializer.Deserialize<Design>(File.ReadAllText(FileName));
            if (d == null || d.VoltUnit is < 0 or > 1 || d.TimeUnit is < 0 or > 1 || d.FloorUnit is < 0 or > 1 || d.CapUnit is < 0 or > 2)
                throw new JsonException("单位无效。");
            Apply(d);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            MessageBox.Show("无法读取电容方案，已保留当前输入。\n" + ex.Message, "电容设计");
        }
    }

    private string Report(CapacitorBank b)
    {
        var report = new StringBuilder().AppendLine($"电容设计 · 方案 {(char)('A' + slot)} · {supply.Mode}")
            .AppendLine($"{supply.Summary}，额定输出功率 {b.Bus.Watts} W")
            .AppendLine($"纹波上限 {b.Limit:G6} V，保持时间要求 {b.HoldSeconds * 1000:G6} ms，最低母线电压 {b.Floor:G6} V")
            .AppendLine($"{b.Count} 只并联，单只 {b.SingleFarads * 1e6:G6} μF / {b.RatedVolts} V，允许纹波电流 {b.RatedAmps} A")
            .AppendLine($"负偏差 {Tolerance.Text}%，预留耐压 {Reserve.Text}%，单只低频 / 高频 ESR 为 {LowEsr.Text} / {HighEsr.Text} mΩ")
            .AppendLine($"整组高频电流 {b.HighRms:F4} A（{(b.MeasuredHigh == null ? "CCM 估算" : "手动输入")}）");
        for (int page = 0; page < 3; page++)
        {
            var c = Inspect(b, page);
            report.AppendLine().AppendLine($"{c.Metric}  {c.Value}  ·  {(c.Problem == "" ? "满足要求" : c.Problem)}");
            foreach (var (label, value, ok) in c.Lines) report.AppendLine($"{label}  {value}{(ok ? "" : "  [未通过]")}");
        }
        return report.AppendLine("单相升压 PFC，按均流及最低容量估算。掉电从额定输出电压开始，母线纹波及耐压校核只计二倍工频分量。").ToString();
    }

    private void Save_Click(object sender, RoutedEventArgs e) => WriteDesign(false);
    private void Export_Click(object sender, RoutedEventArgs e) => WriteDesign(true);
    private void WriteDesign(bool export)
    {
        try
        {
            var bank = Calculate();
            Directory.CreateDirectory(Folder);
            if (!export)
            {
                File.WriteAllText(FileName, JsonSerializer.Serialize(Capture(), new JsonSerializerOptions { WriteIndented = true }));
                Restore.Visibility = Visibility.Visible;
                MessageBox.Show($"已保存至 {FileName}", "保存方案");
                return;
            }
            var picker = new SaveFileDialog { InitialDirectory = Folder, FileName = $"电容设计-方案{(char)('A' + slot)}.txt", Filter = "文本报告|*.txt" };
            if (picker.ShowDialog() == true) File.WriteAllText(picker.FileName, Report(bank), Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { MessageBox.Show(ex.Message, "电容设计", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
