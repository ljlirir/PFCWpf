using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PFCWpf;

public partial class CapacitorView : UserControl
{
    internal sealed record Design(string Limit = "", string Hold = "", string Floor = "",
        string Cap = "", string Count = "", int VoltUnit = 0, int TimeUnit = 0, int FloorUnit = 0, int CapUnit = 0,
        bool Estimate = true, string High = "", string LowEsr = "", string HighEsr = "", bool Voltage = true,
        string Rated = "", string Rating = "", string Tolerance = "", string Reserve = "");
    internal static readonly Design Default = new();
    private readonly (string Name, TextBox[] Fields)[] sections;
    internal Design Defaults { get; set; } = Default;
    private bool updating;
    private string manualHigh = "";
    private PfcConditions supply = PfcConditions.Empty;
    private int Page => RippleTab.IsChecked == true ? 1 : SelectionTab.IsChecked == true ? 2 : 0;
    private static readonly Brush Blue = new SolidColorBrush(Color.FromRgb(23, 100, 232));
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(82, 103, 132));
    private static readonly Brush Good = new SolidColorBrush(Color.FromRgb(0, 134, 80));
    private static readonly Brush Warn = new SolidColorBrush(Color.FromRgb(185, 78, 12));
    private static readonly double[] Volts = [1, .001], Seconds = [.001, 1], FloorVolts = [1, 1000], Farads = [1e-6, 1e-3, 1e-9, 1];

    public CapacitorView()//电容界面上的三个步骤
    {
        InitializeComponent();
        foreach (var tab in new[] { CapacityTab, RippleTab, SelectionTab })
            tab.Checked += (_, _) => { Fields.ScrollToTop(); Refresh(); };
        sections = [("电容量计算", [Limit, Hold, Minimum]), ("纹波分析", [High, LowEsr, HighEsr]),
                    ("电容选型", [Cap, Rated, Rating, Tolerance, Reserve, CountBox])];
        foreach (var field in sections.SelectMany(section => section.Fields))
            field.TextChanged += (_, _) => Refresh();
        Auto.Checked += (_, _) =>
        {
            if (updating) return;
            manualHigh = High.Text;
            Refresh();
        };
        Manual.Checked += (_, _) =>
        {
            if (updating) return;
            High.Text = manualHigh;
            Refresh();
        };
        foreach (var choice in new[] { Voltage, Current }) choice.Checked += (_, _) => Refresh();
        BindUnit(Limit, LimitUnit, Volts);
        BindUnit(Hold, HoldUnit, Seconds);
        BindUnit(Minimum, MinimumUnit, FloorVolts);
        BindUnit(Cap, CapUnit, Farads);
        Apply(Default);
    }

    private void BindUnit(TextBox field, ComboBox unit, double[] scales)//切换单位时，自动转换数值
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

    private readonly Dictionary<TextBox, string> errors = new();

    private double? Number(TextBox field, double max = 1e12, bool zero = false)//数值限制
    {
        if (string.IsNullOrWhiteSpace(field.Text)) return null;
        if (TryNumber(field.Text, out var v) && v <= max && (zero ? v >= 0 : v >= 1e-12)) return v;
        var name = System.Windows.Automation.AutomationProperties.GetName(field);
        errors[field] = Ui.T($"{name}须为{(zero ? "非负数" : "正数")}，上限为 {max:G}。",
            $"{name} must be {(zero ? "non-negative" : "positive")} and at most {max:G}.");
        return null;
    }

    private CapacitorBank ReadBank()//读取电容组参数
    {
        errors.Clear();
        double? limit = Number(Limit) * Volts[LimitUnit.SelectedIndex];
        double? floor = Number(Minimum) * FloorVolts[MinimumUnit.SelectedIndex];
        double? cap = Number(Cap, 1e13) * Farads[CapUnit.SelectedIndex];
        double? count = Number(CountBox, 999);
        if (limit >= 2 * supply.Output)
        {
            errors[Limit] = Ui.T("允许纹波须小于输出电压的两倍。", "Ripple must be below twice the output voltage.");
            limit = null;
        }
        if (floor >= supply.Output)
        {
            errors[Minimum] = Ui.T("最低母线电压须低于输出电压。", "Minimum bus voltage must be below output voltage.");
            floor = null;
        }
        if (cap is < 1e-10 or > 100)
        {
            errors[Cap] = Ui.T("单只容量应在 0.1 nF 到 100 F 之间。", "Use 0.1 nF to 100 F per part.");
            cap = null;
        }
        if (count is double n && n != Math.Floor(n))
        {
            errors[CountBox] = Ui.T("并联数量须为 1 至 999 的整数。", "Use an integer count from 1 to 999.");
            count = null;
        }
        bool auto = Auto.IsChecked == true;
        return new(supply, limit, Number(Hold) * Seconds[HoldUnit.SelectedIndex], floor,
            auto, auto ? null : Number(High, 1e7, true), Number(LowEsr, 1e6, true) / 1000, Number(HighEsr, 1e6, true) / 1000,
            cap, Number(Tolerance, 99.99, true) / 100, Number(Rated), Number(Reserve, 99.99, true) / 100, Number(Rating), (int?)count);
    }

    private string? Hint(CapacitorBank b, int page)//提示用户输入错误
    {
        if (supply.Output == null) return Ui.T("请在设计总览填写输出电压。", "Enter output voltage in Overview.");
        if (supply.Watts == null) return Ui.T("请在设计总览填写额定输出功率。", "Enter rated output power in Overview.");
        if (page != 1 && supply.LineError != null) return supply.LineError;
        if (page != 0 && b.Estimate)
        {
            if (supply.WaveError != null) return supply.WaveError;
            if (supply.VoltageError != null) return supply.VoltageError;
        }
        var (name, fields) = sections[page];
        foreach (var field in fields)
            if (errors.TryGetValue(field, out var problem)) return problem;
        foreach (var field in fields)
        {
            if (field == CountBox || field == High && b.Estimate || !string.IsNullOrWhiteSpace(field.Text)) continue;
            string label = System.Windows.Automation.AutomationProperties.GetName(field);
            return Ui.T($"请在“{name}”中填写{label}。", $"{Ui.Section(name)}: enter {label}.");
        }
        if (page == 2)
        {
            if (b.Required == null) return Ui.T("请补全“电容量计算”中的纹波和保持时间要求。", "Complete the ripple and hold-up limits in Capacitance.");
            if (b.LowOhms == null) return Ui.T("请在纹波分析中填写有效的低频 ESR。", "Enter a valid LF ESR under Ripple.");
            if (b.HighRms == null) return Ui.T("请在纹波分析中填写有效的高频电流。", "Enter a valid HF current under Ripple.");
        }
        return null;
    }

    internal CapacitorRipple ReadRipple()//输入并联数量后，计算电容纹波损耗（LIN）
    {
        var b = ReadBank();
        if (Hint(b, 1) is string problem) throw new ArgumentException(problem);
        if (b.Count is not int count || b.RippleAt(count) is not { } ripple)
            throw new ArgumentException(Ui.T("请在电容选型中填写或应用有效的并联数量。", "Enter or apply a valid parallel count in Selection."));
        return ripple;
    }

    private record Check(string Metric, string? Value, string Problem, params ReportField[] Lines)//检查结果类，包含指标、数值、问题和详细信息
    {
        public bool Failed => Lines.Any(line => !line.Ok) || Problem == "超过 999 只";
    }
    private static string? Value(double? number, string unit, string format = "F2") =>
        number is double v ? $"{v.ToString(format)} {unit}" : null;
    private static string? Micro(double? farads) => Value(farads * 1e6, "μF");
    private static string Pair(double? value, double? limit, string unit) =>
        $"{value?.ToString("F2") ?? "—"} / {limit?.ToString("G6") ?? "—"} {unit}";

    private static Check CapacityCheck(CapacitorBank b)//计算电容容量需求（LIN）
    {
        var metric = b.Required != null ? "所需有效容量" : b.RippleMinimum != null ? "纹波所需容量" :
            b.HoldMinimum != null ? "保持所需容量" : "所需有效容量";
        string constraint = b.Required == null ? "—" : b.RippleMinimum == b.HoldMinimum ? "两项相同" :
            b.RippleMinimum > b.HoldMinimum ? "允许纹波" : "保持时间";
        return new(metric, Micro(b.Required ?? b.RippleMinimum ?? b.HoldMinimum), b.Required == null ? "待补充参数" : "",
            new("纹波所需容量", Micro(b.RippleMinimum) ?? "—"), new("保持所需容量", Micro(b.HoldMinimum) ?? "—"),
            new("决定容量的条件", constraint), new("所需容量对应储能", Value(b.StoredEnergy, "J") ?? "—"));
    }

    private static Check RippleCheck(CapacitorBank b)//计算电容纹波损耗（LIN）
    {
        // A one-part estimate is for this page and the labeled report row only.
        int count = b.Count ?? 1;
        string Loss(double? current, double? esr) => current is double amps && esr is double ohms
            ? $"{CapacitorRipple.ComponentLoss(amps, ohms, count):F3} W" : "—";//计算电容纹波损耗，若电流或 ESR 为 null，则返回“—”
        var ripple = b.RippleAt(count);
        string problem = ripple == null ? "待补充参数" : b.Count == null ? "按单只估算" : "";
        return new("总纹波电流", Value(b.TotalRms, "A"), problem,
            new("低频电流有效值", Value(b.LowRms, "A") ?? "—"),
            new("高频电流有效值", Value(b.HighRms, "A") ?? "—"),
            new("低频 / 高频损耗", $"{Loss(b.LowRms, b.LowOhms)} / {Loss(b.HighRms, b.HighOhms)}"),
            new(b.Count == null ? "单只 ESR 损耗估算" : "整组 ESR 损耗", Value(ripple?.Loss, "W", "F3") ?? "—"));
    }

    // An omitted LF ESR permits an ideal preview only. Invalid entries never fall back to zero.
    private CapacitorBank SelectionPlan(CapacitorBank b) =>
        string.IsNullOrWhiteSpace(LowEsr.Text) ? b with { LowOhms = 0 } : b;

    private Check SelectionCheck(CapacitorBank inputs)//计算电容选型建议（LIN）
    {
        var b = SelectionPlan(inputs);
        bool ideal = inputs.LowOhms == null && b.LowOhms != null;
        bool voltage = b.Allowed <= b.Bus.Output;
        string? suggestion = voltage ? "提高耐压" : b.NeededCount > 999 ? "超过 999 只" :
            b.Recommended is int n ? $"{n} 只" : null;
        bool preview = !b.Count.HasValue;
        if (preview && b.Recommended == null)
        {
            static string Bound(double? count) => count is double v ? $"{Math.Ceiling(v):G6} 只" : "—";
            return new("建议并联数量", suggestion, voltage ? "耐压余量不足" : suggestion ?? "待补充参数",
                new("单只最低容量", Micro(b.SingleMin) ?? "—"), new("允许母线峰值", Value(b.Allowed, "V") ?? "—", !voltage),
                new("按容量至少需要", Bound(b.CapacityCount)), new("按电流至少需要", Bound(b.CurrentCount)));
        }
        var plan = preview ? b with { Count = b.Recommended } : b;
        bool overVoltage = voltage || plan.Peak > plan.Allowed;
        bool overCurrent = plan.PerPart > plan.RatedAmps;
        bool tooSmall = plan.Effective < plan.Required;
        bool highRipple = plan.Ripple > plan.Limit;
        bool shortHold = plan.HoldTime < plan.HoldSeconds;
        string problem = overVoltage ? "耐压余量不足" : overCurrent ? "电流超限" : tooSmall ? "容量不足" :
            highRipple ? "电压纹波超限" : shortHold ? "保持时间不足" : suggestion == null ? "待补充参数" :
            ideal ? "未计低频 ESR" : preview ? "建议方案 · 待应用" : "";
        return new(ideal ? "预估并联数量" : "建议并联数量", suggestion, problem,
            new("有效容量 / 需求", Pair(plan.Effective * 1e6, plan.Required * 1e6, "μF"), !tooSmall),
            new("低频纹波 / 上限", Pair(plan.Ripple, plan.Limit, "V"), !highRipple),
            new("保持时间 / 要求", Pair(plan.HoldTime * 1000, plan.HoldSeconds * 1000, "ms"), !shortHold),
            new("母线峰值 / 允许值", Pair(plan.Peak, plan.Allowed, "V"), !overVoltage),
            new("单只电流 / 上限", Pair(plan.PerPart, plan.RatedAmps, "A"), !overCurrent));
    }

    private void Refresh(bool validate = false)//刷新电容界面上的三个步骤
    {
        if (updating) return;
        updating = true;
        try
        {
            int page = Page;
            CapacityForm.Visibility = Photo.Visibility = page == 0 ? Visibility.Visible : Visibility.Collapsed;//根据当前步骤显示不同的界面
            RippleForm.Visibility = page == 1 ? Visibility.Visible : Visibility.Collapsed;
            SelectionForm.Visibility = Match.Visibility = page == 2 ? Visibility.Visible : Visibility.Collapsed;
            CalculateButton.Visibility = page == 2 ? Visibility.Collapsed : Visibility.Visible;
            Diagram.Visibility = page == 0 ? Visibility.Collapsed : Visibility.Visible;
            var b = ReadBank();
            High.IsReadOnly = b.Estimate;
            High.Foreground = b.Estimate ? Blue : Foreground;
            if (b.Estimate) High.Text = b.HighRms?.ToString("0.####") ?? "";

            Sketch.Children.Clear();
            Check check;
            if (page == 0)
            {
                PreviewTitle.Text = Ui.T("电容预览", "Capacitor");
                Caption.Text = Ui.T("外观示例", "Example");
                CheckTitle.Text = Ui.T("容量需求", "Requirements");
                check = CapacityCheck(b);
            }
            else if (page == 1)
            {
                CheckTitle.Text = Ui.T("纹波与损耗", "Ripple and loss");
                DrawWave(b);
                check = RippleCheck(b);
            }
            else
            {
                PreviewTitle.Text = Ui.T("电容组预览", "Capacitor bank");
                Caption.Text = b.Count != null ? Ui.T("实际并联", "Installed") : Ui.T("建议方案", "Suggested");
                CheckTitle.Text = Ui.T("选型校核", "Selection check");
                int? suggested = SelectionPlan(b).Recommended;
                Match.IsEnabled = suggested.HasValue && suggested != b.Count;
                Match.Content = suggested is not int n ? Ui.T("应用建议并联数量", "Use suggested count") :
                    b.Count == n ? Ui.T("已应用数量", "Count applied") :
                    b.LowOhms == null ? Ui.T($"应用预估数量（{n} 只）", $"Use estimate ({n})") :
                    Ui.T($"应用建议数量（{n} 只）", $"Use {n} in parallel");
                if ((b.Count ?? suggested) is int count && b.SingleFarads != null) DrawBank(b with { Count = count });
                else Label(Ui.T("输入单只规格后预览并联方案", "Enter part ratings to preview the bank"), 210, 106, Muted, 15);
                check = SelectionCheck(b);
            }
            ShowCheck(check, Hint(b, page), validate);//显示检查结果
        }
        finally { updating = false; }
    }

    private void ShowCheck(Check check, string? hint, bool validate)//显示检查结果，包括指标、数值、问题和详细信息
    {
        Metric.Text = Ui.Metric(check.Metric);
        Result.Text = Ui.Metric(check.Value ?? "—");
        Status.Text = check.Problem switch
        {
            "" => Page == 2 ? Ui.T("✓  满足要求", "✓  Pass") : Ui.T("已计算", "Calculated"),
            "待补充参数" when check.Value != null => Ui.T("部分结果", "Partial"),
            _ => Ui.Metric(check.Problem)
        };
        Status.Foreground = check.Failed ? Warn : check.Problem == "" ? Good : check.Value == null ? Muted : Blue;
        ErrorText.Visibility = hint == null ? Visibility.Collapsed : Visibility.Visible;
        ErrorText.Text = hint ?? "";
        ErrorText.Foreground = validate || sections[Page].Fields.Any(errors.ContainsKey) ? Warn : Muted;
        Rows.Children.Clear();
        foreach (var (label, value, ok) in check.Lines)//显示检查结果的详细信息，包括指标、数值和是否符合要求
        {
            var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new TextBlock { Text = Ui.Metric(label), Foreground = Muted, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Right,
                Child = new TextBlock { Text = Ui.Metric(value), Foreground = ok ? Foreground : Warn, FontWeight = FontWeights.SemiBold, FontSize = 14 } });
            Rows.Children.Add(new Border { Child = row, BorderBrush = (Brush)FindResource("BorderBrushLight"),
                BorderThickness = new Thickness(0, Rows.Children.Count == 0 ? 0 : 1, 0, 0) });
        }
    }

    private void Match_Click(object sender, RoutedEventArgs e)
    {
        if (SelectionPlan(ReadBank()).Recommended is int n) CountBox.Text = n.ToString();
    }

    private void Label(string text, double x, double y, Brush brush, double size = 13)//在电容界面上绘制文本标签
    {
        var label = new TextBlock { Text = text, Foreground = brush, FontSize = size, FontWeight = FontWeights.SemiBold };
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(label, x - label.DesiredSize.Width / 2);
        Canvas.SetTop(label, y - label.DesiredSize.Height / 2);
        Sketch.Children.Add(label);
    }

    private void Stroke(double x1, double y1, double x2, double y2, Brush brush, double width = 1) =>
        Sketch.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = brush, StrokeThickness = width });//在电容界面上绘制线条

    private void DrawWave(CapacitorBank b)//绘制电容纹波波形
    {
        bool voltage = Voltage.IsChecked == true;
        PreviewTitle.Text = voltage ? Ui.T("母线电压波形", "Bus voltage") : Ui.T("低频电流波形", "LF current");
        Caption.Text = PfcConditions.Value(2 * b.Bus.Hz, "Hz");
        if (b.Bus.Hz is not double hz || b.Bus.OutputAmps is not double load)
        {
            Label(Ui.T("请在设计总览补充功率、电压和电网频率", "Enter power, voltage and line frequency in Overview"), 210, 106, Muted);
            return;
        }
        double dc = 0, xPeak = 0, rPeak = load;
        if (voltage)
        {
            double? capacitance = b.Effective ?? b.Required ?? b.RippleMinimum ?? b.HoldMinimum;
            if (b.ReactivePeak(capacitance) is not double reactive)
            {
                Label(Ui.T("计算出容量后可查看电压波形", "Calculate capacitance to plot voltage"), 210, 94, Muted, 15);
                Label(Ui.T("也可切换到“低频电流”", "Or select LF current"), 210, 122, Blue, 14);
                return;
            }
            dc = b.Bus.Output!.Value;
            xPeak = reactive;
            rPeak = b.Effective != null ? b.ResistivePeak ?? 0 : 0;
            if (b.Effective == null || b.ResistivePeak == null)
                Caption.Text = Ui.T("理想估算 · ", "Ideal · ") + Caption.Text;
        }
        double amplitude = double.Hypot(xPeak, rPeak);
        double duration = 1000 / hz;
        var grid = (Brush)FindResource("BorderBrushLight");
        Label(voltage ? "V" : "A", 32, 14, Muted);
        Label(voltage ? Ui.T($"峰峰值  {2 * amplitude:G5} V", $"Peak-to-peak  {2 * amplitude:G5} V") :
            Ui.T($"有效值  {b.LowRms:G5} A", $"RMS  {b.LowRms:G5} A"), 226, 14, Blue, 14);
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
            double sample = xPeak * Math.Sin(phase) + rPeak * Math.Cos(phase);
            trace.Points.Add(new Point(68 + i, 108 + 68 * sample / amplitude));
        }
        Sketch.Children.Add(trace);
    }

    private void DrawBank(CapacitorBank b)//绘制电容组示意图
    {
        string rating = b.RatedVolts is double volts ? $"   ·   {volts:G5} V" : "";
        Label($"{b.Count} × {b.SingleFarads * 1e6:G6} μF{rating}", 210, 21, Foreground, 16);
        int shown = Math.Min(b.Count!.Value, 5);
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
        if (b.PerPart is double amps)
            Label(Ui.T($"单只纹波电流  {amps:G4} A", $"Ripple per part  {amps:G4} A"), 210, 189, amps > b.RatedAmps ? Warn : Blue, 15);
    }

    private void Calculate_Click(object sender, RoutedEventArgs e) => Refresh(validate: true);
    private void Reset_Click(object sender, RoutedEventArgs e) => Apply(Defaults, Page);

    internal void SetConditions(PfcConditions conditions)//设置电容设计条件
    {
        supply = conditions;
        ConditionsBar.Display(conditions);
        Refresh();
    }

    internal Design Capture() => new(Limit.Text, Hold.Text, Minimum.Text, Cap.Text, CountBox.Text,
        LimitUnit.SelectedIndex, HoldUnit.SelectedIndex, MinimumUnit.SelectedIndex, CapUnit.SelectedIndex,
        Auto.IsChecked == true, Auto.IsChecked == true ? "" : High.Text, LowEsr.Text, HighEsr.Text, Voltage.IsChecked == true,
        Rated.Text, Rating.Text, Tolerance.Text, Reserve.Text);

    internal void Apply(Design d, int page = -1)//应用电容设计参数
    {
        updating = true;
        if (page is -1 or 0)
        {
            (LimitUnit.SelectedIndex, HoldUnit.SelectedIndex, MinimumUnit.SelectedIndex) =
                (d.VoltUnit, d.TimeUnit, d.FloorUnit);
            (Limit.Text, Hold.Text, Minimum.Text) = (d.Limit, d.Hold, d.Floor);
        }
        if (page is -1 or 1)
        {
            manualHigh = d.High;
            (Auto.IsChecked, Manual.IsChecked) = (d.Estimate, !d.Estimate);
            (Voltage.IsChecked, Current.IsChecked) = (d.Voltage, !d.Voltage);
            (High.Text, LowEsr.Text, HighEsr.Text) = (d.High, d.LowEsr, d.HighEsr);
        }
        if (page is -1 or 2)
        {
            CapUnit.SelectedIndex = d.CapUnit;
            (Cap.Text, CountBox.Text) = (d.Cap, d.Count);
            (Rated.Text, Rating.Text, Tolerance.Text, Reserve.Text) = (d.Rated, d.Rating, d.Tolerance, d.Reserve);
        }
        updating = false;
        Refresh();
    }

    internal ModuleProgress Progress()//计算电容设计进度
    {
        var b = ReadBank();
        bool started = sections.SelectMany(section => section.Fields)
            .Any(field => !(field == High && b.Estimate) && !string.IsNullOrWhiteSpace(field.Text));
        DesignStep Step(int page, Check check)
        {
            var (title, fields) = sections[page];
            string name = Ui.T(title, Ui.Section(title));
            if (!started) return new(name, false);
            var invalid = fields.FirstOrDefault(errors.ContainsKey);
            if (invalid != null) return new(name, false, Ui.T($"请检查{title}", $"Check {name}"), errors[invalid]);
            if (check.Failed) return new(name, false, Ui.Metric(check.Problem));
            string? hint = Hint(b, page);
            if (hint != null) return new(name, false, Hint: hint);
            return check.Problem == "" ? new(name, true) : new(name, false, Hint: Ui.Metric(check.Problem));
        }
        // With ESR filled, the one-part estimate becomes final on the Selection tab.
        bool needsCount = b.Required != null && b.RippleAt(1) != null && b.Count == null;
        return new(started, Ui.T($"{b.Count} 只并联 · 校核通过", $"{b.Count} in parallel"),
            Step(0, CapacityCheck(b)), Step(1, RippleCheck(b)), Step(2, SelectionCheck(b)))
        {
            SuggestedStep = needsCount ? 2 : null,
            PendingText = needsCount && b.Recommended != null ? Ui.T("待应用并联数量", "Apply count") : null
        };
    }

    internal DesignSection[] ReportSections()//生成电容设计报告的各个部分
    {
        var b = ReadBank();
        DesignSection Section(int page, Check check, params ReportField[] inputs)
        {
            string title = sections[page].Name;
            bool hasDetails = page switch
            {
                1 => b.LowRms != null || b.HighRms != null,
                2 => b.SingleMin != null || b.Allowed != null || b.CurrentCount != null || b.Count != null,
                _ => false
            };
            if (check.Value == null && !hasDetails)
                return DesignSection.Pending(title, page switch
                {
                    0 => "请补充允许纹波或保持时间及最低母线电压。",
                    1 => "请补充计算纹波电流所需的工况。",
                    _ => "请补充单只电容规格和设计要求。"
                });
            return new(title, check.Metric, check.Value ?? "—", check.Problem, [.. inputs, .. check.Lines])
                { SuccessStatus = page == 2 ? "满足要求" : "已计算" };
        }
        return [
            Section(0, CapacityCheck(b), new("允许纹波峰峰值", Value(b.Limit, "V", "G6") ?? "—"),
                new("要求保持时间", Value(b.HoldSeconds * 1000, "ms", "G6") ?? "—"),
                new("最低母线电压", Value(b.Floor, "V", "G6") ?? "—"), new("容量计算依据", "理想电容")),
            Section(1, RippleCheck(b), new("高频电流来源", b.Estimate ? $"{supply.ModeName} 估算" : "手动指定"),
                new("损耗计算数量", b.Count is int n ? $"{n} 只" : "单只估算"),
                new("单只低频 ESR", Value(b.LowOhms * 1000, "mΩ", "G6") ?? "—"),
                new("单只高频 ESR", Value(b.HighOhms * 1000, "mΩ", "G6") ?? "—")),
            Section(2, SelectionCheck(b), new("实际并联数量", b.Count is int count ? $"{count} 只" : "未应用"),
                new("单只容量 / 负偏差", $"{Micro(b.SingleFarads) ?? "—"} / {PfcConditions.Value(b.Tolerance * 100, "%")}"),
                new("额定耐压 / 预留", $"{PfcConditions.Value(b.RatedVolts, "V")} / {PfcConditions.Value(b.Reserve * 100, "%")}"))
        ];
    }
}
