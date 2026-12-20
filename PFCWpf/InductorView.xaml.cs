using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PFCWpf;

public partial class InductorView : UserControl
{
    internal sealed record Design(int Method, bool Auto, string Limit, int CurrentUnit,
        string L, int LUnit, string Rms, int Core, string Count, string Al, string Retention,
        string Bmax, string Bare, string Coated, string Strands, string Jmax, string FillMax, bool CurveBias = false,
        string PulseInductance = "");
    internal static readonly Design Default = new(0, false, "", 0, "", 0, "", 1,
        "", "", "", "", "", "", "", "", "", CurveBias: true);
    private static readonly string[] Titles = ["电感量计算", "磁芯选型", "绕组设计"];
    private PfcConditions supply = PfcConditions.Empty;
    internal Design Defaults { get; set; } = Default;
    private bool updating;
    private int Page => CoreTab.IsChecked == true ? 1 : WireTab.IsChecked == true ? 2 : 0;
    private Ring SelectedRing => (Ring)Core.SelectedItem;
    private double LScale => LUnit.SelectedIndex switch { 1 => 1000, 2 => 1e6, _ => 1 };
    private double IScale => LimitUnit.SelectedIndex == 1 ? .001 : 1;
    private static readonly Brush Blue = new SolidColorBrush(Color.FromRgb(23, 100, 232));
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(82, 103, 132));
    private static readonly Brush Good = new SolidColorBrush(Color.FromRgb(0, 134, 80));
    private static readonly Brush Warn = new SolidColorBrush(Color.FromRgb(185, 78, 12));

    public InductorView()
    {
        InitializeComponent();
        RefreshLanguage();
        Core.ItemsSource = Ring.Catalog;
        foreach (var tab in new[] { RippleTab, CoreTab, WireTab })
            tab.Checked += (_, _) => { CloseSearch(); Fields.ScrollToTop(); Refresh(); };
        foreach (var field in new[] { PulseL, Limit, L, Rms, StackCount, Al, Retention, Bmax, Bare, Coated, Strands, Jmax, FillMax })
            field.TextChanged += (_, _) => Refresh();
        Manual.Checked += (_, _) => Refresh();
        Auto.Checked += (_, _) => Refresh();
        Method.SelectionChanged += (_, _) => { if (!updating && Method.SelectedIndex == 1) Manual.IsChecked = true; Refresh(); };
        Core.SelectionChanged += (_, _) =>
        {
            if (updating || Core.SelectedItem == null) return;
            Al.Text = SelectedRing.Al.ToString("G");
            Refresh();
        };
        AutoBias.Checked += (_, _) =>
        {
            if (updating) return;
            manualRetention = Retention.Text;
            Refresh();
        };
        ManualBias.Checked += (_, _) =>
        {
            if (updating) return;
            Retention.Text = manualRetention;
            Refresh();
        };
        LimitUnit.SelectionChanged += (_, e) => ChangeUnit(Limit, e, IScale, [1, .001]);
        LUnit.SelectionChanged += (_, e) => ChangeUnit(L, e, LScale, [1, 1000, 1e6]);
        Apply(Default);
    }

    internal void RefreshLanguage()//刷新界面语言
    {
        int index = Method.SelectedIndex;
        updating = true;
        Method.ItemsSource = Ui.English ? new[] { "Find L from ripple", "Find ripple from L" } : new[] { "按纹波电流计算", "按电感量反算纹波" };
        Method.SelectedIndex = index;
        updating = false;
    }

    private void ChangeUnit(TextBox field, SelectionChangedEventArgs e, double scale, double[] factors)//根据单位选择框的变化调整输入框中的数值，scale为当前单位的缩放系数，factors为各单位的缩放系数数组
    {
        if (updating || e.RemovedItems.Count == 0 || e.AddedItems.Count == 0) return;
        int previous = ((ComboBox)e.Source).Items.IndexOf(e.RemovedItems[0]);
        if (TryNumber(field.Text, out double value)) field.Text = (value * factors[previous] / scale).ToString("G12");
        Refresh();
    }

    private static bool TryNumber(string text, out double value) =>
        (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
         double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) && double.IsFinite(value) && value > 0;

    private sealed class MissingInput(string message) : ArgumentException(message);

    private static double Read(TextBox field, double max = 1e6, bool integer = false)//读取输入框中的数值，若输入为空或不合法则抛出异常，max为最大允许值，integer为true时要求输入为整数
    {
        if (!TryNumber(field.Text, out double v) || v > max || v < 1e-9 || (integer && v != Math.Floor(v)))
        {
            string label = System.Windows.Automation.AutomationProperties.GetName(field);
            if (string.IsNullOrWhiteSpace(field.Text)) throw new MissingInput(Ui.T($"请在电感设计中填写{label}。", $"Inductor: enter {label}."));
            throw new ArgumentException(Ui.T($"{label}应为不超过 {max:g} 的正{(integer ? "整数" : "数")}。", $"{label} must be a positive {(integer ? "integer" : "number")} up to {max:g}."));
        }
        return v;
    }

    private static double Recommend(double minimum)
    {
        double scale = Math.Pow(10, Math.Floor(Math.Log10(minimum)));
        double[] e12 = [1, 1.2, 1.5, 1.8, 2.2, 2.7, 3.3, 3.9, 4.7, 5.6, 6.8, 8.2, 10];
        return e12.First(n => n * scale >= minimum * (1 - 1e-12)) * scale;
    }

    private record Check(string Metric, string Value, string? Violation, params (string Label, string Value)[] Rows)
    {
        public string? MissingLimit { get; init; }
        public string Problem => Violation ?? MissingLimit ?? "";
        public double? Used { get; init; }
        public double? Ceiling { get; init; }
    }
    private string? ConditionError => supply.VoltageError ?? supply.SwitchingError;
    internal PfcConditions OperatingConditions { get; private set; } = PfcConditions.Empty;
    internal event Action<PfcConditions>? OperatingChanged;
    private bool ManualPulse => !string.IsNullOrWhiteSpace(PulseL.Text);
    private double SelectedL() => supply.Pulsed
        ? ManualPulse ? Read(PulseL) : PfcWaveform.Target(supply)
        : SelectedInductance(PeakVoltTime());

    private PfcConditions ResolveConditions()
    {
        if (!supply.Pulsed || supply.PulseInputError != null) return supply;
        double selected;
        try { selected = SelectedL(); }
        catch (ArgumentException ex) { return supply.WithInductance(error: ex.Message); }
        var preliminary = supply.WithInductance(selected);
        if (preliminary.Wave == null || string.IsNullOrWhiteSpace(StackCount.Text)) return preliminary;
        try
        {
            var point = CoreFor(selected);
            if (point.Extrapolated) return preliminary;
            return supply.WithInductance(point.Design.MicroHenries, wound: true);
        }
        catch (ArgumentException) { return preliminary; } // Core not ready: keep the electrical design usable.
    }

    private PfcWaveform Wave => OperatingConditions.Wave ?? throw (supply.PulseInputError != null
        ? new MissingInput(supply.PulseInputError) : new ArgumentException(OperatingConditions.WaveError ?? NeedCurrent));
    private double WindingCurrent() => supply.Pulsed ? Wave.Rms : InputCurrent();
    private static string NeedCurrent => Ui.T("请在电感量计算页填写输入电流，或在总览补充功率、效率和功率因数。", "Enter input current under Inductance or power, efficiency and power factor in Overview.");
    private double InputCurrent() => string.IsNullOrWhiteSpace(Rms.Text)
        ? supply.InputRms ?? throw new MissingInput(NeedCurrent) : Read(Rms);

    private double PeakVoltTime()
    {
        if (ConditionError is string error)
        {
            if (supply.Input == null || supply.Output == null || supply.KHz == null) throw new MissingInput(error);
            throw new ArgumentException(error);
        }
        // CCM boost: max[v(1-v/Vo)] over the rectified input sinusoid.
        double output = supply.Output!.Value;
        double v = Math.Min(Math.Sqrt(2) * supply.Input!.Value, output / 2);
        return v * (1 - v / output) * 1000 / supply.KHz!.Value;
    }

    private double SelectedInductance(double voltTime)
    {
        double selected = Auto.IsChecked == true ? Recommend(voltTime / (Read(Limit) * IScale)) : Read(L) * LScale;
        if (selected is < .001 or > 1e6) throw new ArgumentException(Ui.T("请将电感量调整至 0.001 μH 至 1 H 范围内。", "Inductance must be between 0.001 μH and 1 H."));
        return selected;
    }

    private double NominalAl => string.IsNullOrWhiteSpace(Al.Text) ? SelectedRing.Al : Read(Al);
    private sealed record OperatingCore(CoreDesign Design, double Retained, double? BiasOe)
    {
        // The manufacturer's DC bias chart stops at 30% of initial permeability.
        public bool Extrapolated => BiasOe != null && Retained < 30;
    }

    private OperatingCore CoreFor(double selected)//根据选定电感量和磁芯参数计算工况，返回工况的磁芯设计、保留率和偏置磁场强度
    {
        var ring = SelectedRing;
        double count = Read(StackCount, 20, true);
        double stackAl = NominalAl * count;
        double turns, retained;
        double? bias = null;
        if (AutoBias.IsChecked == true)
        {
            // The bias point is the crest of the rectified line current, before switching ripple.
            double crest = Math.Sqrt(2) * (supply.Pulsed ? supply.InputRms ?? throw new MissingInput(NeedCurrent) : InputCurrent());
            (turns, retained) = ring.Solve(selected, stackAl, crest);
            // For CrM/DCM the target is an upper bound. Round down on the
            // monotonic biased-L curve, then recompute retention at the new N.
            if (supply.Pulsed && stackAl * turns * turns * retained / 100000 > selected * (1 + 1e-12))
            {
                turns--;
                retained = Ring.RetentionPercent(ring.Field(turns, crest));
            }
            bias = ring.Field(turns, crest);
        }
        else
        {
            retained = Read(Retention, 100);
            double exact = Math.Sqrt(selected * 100000 / (stackAl * retained));
            turns = supply.Pulsed ? Math.Floor(exact + 1e-12) : Math.Ceiling(exact);
            if (turns > 1e6) throw new ArgumentException(Ui.T("匝数过大，请检查电感系数与保留率。", "Too many turns. Check AL and retention."));
        }
        if (turns < 1) throw new ArgumentException(Ui.T("单匝电感已超过目标，请降低 AL 或减少叠片。", "One turn exceeds the target. Reduce AL or the stack."));
        return new(new(ring.Code, count, turns, stackAl * turns * turns * retained / 100000,
            ring.Ae * count, ring.VolumeCm3 * count, ring.OD - ring.ID + 2 * ring.Height * count), retained, bias);
    }

    private OperatingCore OperatingPoint() => CoreFor(SelectedL());//根据选定电感量和磁芯参数计算工况，返回工况的磁芯设计、保留率和偏置磁场强度
    internal CoreDesign ReadCore()
    {
        if (supply.Pulsed) _ = Wave;
        var point = OperatingPoint();
        if (point.Extrapolated) throw new ArgumentException(Ui.T("AL 保留率低于 30%，请调整磁芯或输入实测保留率。",
            "AL retention below 30%. Change the core or enter measured retention."));
        return point.Design;
    }

    private (double Area, double Coated, int Strands) ReadWire()//读取导线参数，返回总铜截面积、含漆外径和并绕股数
    {
        double bare = Read(Bare, 20), coated = Read(Coated, 20);
        if (coated < bare) throw new ArgumentException(Ui.T("单股含漆外径不能小于裸铜直径。", "Coated diameter cannot be less than bare diameter."));
        int strands = (int)Read(Strands, 10000, true);
        return (Math.PI * bare * bare * strands / 4, coated, strands);
    }

    internal WindingDesign ReadWinding()
    {
        double current = WindingCurrent();
        var wire = ReadWire();
        return new(current, wire.Area, wire.Coated, !supply.Pulsed && !string.IsNullOrWhiteSpace(Rms.Text));
    }

    private Check Calculate(int page, OperatingCore? point = null)//根据当前页和工况计算检查结果，page为0时计算纹波或电感量，1时计算磁芯，2时计算绕组
    {
        var pulse = supply.Pulsed ? Wave : null;
        if (page == 0 && pulse != null)
            return new("设计电感上限", $"{pulse.TargetUh:G6} μH", pulse.Warning,
                (OperatingConditions.Wound ? "取整后电感量" : "选用电感量", $"{pulse.ActualUh:G6} μH"),
                ("峰值 / 绕组有效值", $"{pulse.Peak:F2} / {pulse.Rms:F2} A"),
                ("实际开关频率", pulse.Frequencies),
                supply.Mode == "DCM" ? ("最小零电流占比", $"{pulse.IdlePercent:F2}%") : ("平均开关频率", $"{pulse.MeanKHz:F2} kHz"));
        double voltTime = pulse == null ? PeakVoltTime() : 0;
        if (page == 0)
        {
            double limit = Read(Limit) * IScale;
            double minimum = voltTime / limit;
            double selected = SelectedInductance(voltTime);
            double ripple = voltTime / selected;
            bool reverse = Method.SelectedIndex == 1;
            return new(reverse ? "最大纹波峰峰值" : "最小电感量", reverse ? $"{ripple:F2} A" : $"{minimum:F2} μH",
                ripple > limit * (1 + 1e-12) ? "纹波超限" : null, ("选用电感量", $"{selected:G6} μH"),
                (reverse ? "最小电感量" : "最大纹波峰峰值", reverse ? $"{minimum:F2} μH" : $"{ripple:F2} A"), ("允许纹波峰峰值", $"{limit:F2} A"));
        }

        double current = WindingCurrent();
        point ??= OperatingPoint();
        var core = point.Design;
        double turns = core.Turns, actual = core.MicroHenries;
        if (page == 1)
        {
            double peak = pulse?.Peak ?? (Math.Sqrt(2) * current + voltTime / actual / 2);
            double flux = point.BiasOe.HasValue ? Ring.FluxTesla(SelectedRing.Field(turns, peak)) : actual * peak / (turns * core.AreaMm2);
            double? allowed = string.IsNullOrWhiteSpace(Bmax.Text) ? null : Read(Bmax, 10);
            string? status = flux > allowed ? "磁密超限" : point.Extrapolated ? "偏置过深" : null;
            return new Check(point.Extrapolated ? "外推匝数" : "建议绕制匝数", $"{turns} 匝", status,
                ("取整后电感量", $"{actual:F2} μH"), ("峰值电流上界", $"{peak:F2} A"),
                ("估算峰值磁密 / 上限", $"{flux:F3} / {allowed?.ToString("G4") ?? "—"} T"), ("有效截面积", $"{core.AreaMm2:G6} mm²"))
                { Used = flux, Ceiling = allowed, MissingLimit = allowed == null ? "待填磁密上限" : null };
        }

        var (area, coated, strands) = ReadWire();
        double density = current / area, maxDensity = Read(Jmax, 1000);
        double fill = SelectedRing.WindowFill(turns, strands, coated);
        double? maxFill = string.IsNullOrWhiteSpace(FillMax.Text) ? null : Read(FillMax, 100);
        string? problem = density > maxDensity && fill > (maxFill ?? 100) ? "两项超限" : density > maxDensity ? "电流密度超限" :
            fill > (maxFill ?? 100) ? "窗口超限" : point.Extrapolated ? "偏置过深" : null;
        return new Check("总铜截面积", $"{area:F3} mm²", problem, ("绕制匝数", $"{turns} 匝"),
            ("电流密度 / 上限", $"{density:F2} / {maxDensity:G4} A/mm²"),
            maxFill.HasValue ? ("窗口占用率 / 上限", $"{fill:F1}% / {maxFill:G4}%") : ("窗口占用率", $"{fill:F1}%"),
            ("按电流密度所需股数", $"≥ {Math.Ceiling(current / maxDensity / (area / strands))} 股"))
            { Used = fill, Ceiling = maxFill, MissingLimit = maxFill == null ? "待填占用率上限" : null };
    }

    private void ShowPulseDesign()//显示脉冲工况设计信息
    {
        PulseForm.Visibility = supply.Pulsed ? Visibility.Visible : Visibility.Collapsed;
        CcmForm.Visibility = supply.Pulsed ? Visibility.Collapsed : Visibility.Visible;
        if (!supply.Pulsed) return;
        PulseLTitle.Text = Ui.T("指定电感（选填）", "Override L (optional)");
        AutoLHint.Text = !ManualPulse && supply.Wave is { } model ? Ui.T($"{model.TargetUh:G6}（自动）", $"{model.TargetUh:G6} (auto)") : "";
        PulseTip.Text = supply.Mode == "DCM" ? Ui.T($"DCM · 定频，波峰处目标零电流占比 {supply.IdlePercent:G5}%。", $"DCM · fixed frequency, {supply.IdlePercent:G5}% target idle time at line crest.") :
            Ui.T($"CrM · 最低频率 {supply.KHz:G5} kHz。", $"CrM · minimum {supply.KHz:G5} kHz.") +
            (supply.CeilingKHz is double ceiling ? Ui.T($"限频 {ceiling:G5} kHz，达到上限后插入零电流区间。", $" Capped at {ceiling:G5} kHz with idle time.") : Ui.T("自由变频。", " Free running."));
        PulseTip.Text += Ui.T("电感留空时按总览计算。匝数向下取整，磁芯参数齐全后按实际电感复算。", " Leave L blank for automatic sizing. Turns round down. The wound L is used once the core is defined.");
        PulseInfo.Text = OperatingConditions.Wave is not { } w ? "" :
            Ui.T($"总览输入有效值 {supply.InputRms:F2} A · {(OperatingConditions.Wound ? "已按绕制值复算" : "暂按选用电感估算")} ",
                $"Line RMS {supply.InputRms:F2} A · {(OperatingConditions.Wound ? "wound L" : "preliminary L")} ") +
            (w.Limited ? Ui.T("· 含限频 DCM 区间", "· includes DCM") : "");
    }

    private void Refresh(bool validate = false)//刷新界面显示，validate为true时验证输入框内容
    {
        if (updating) return;
        updating = true;
        var previous = OperatingConditions;
        try
        {
            OperatingConditions = ResolveConditions();
            ConditionsBar.Display(OperatingConditions);
            ShowPulseDesign();
            int page = Page;
            PreviousStep.IsEnabled = page > 0;
            NextStep.IsEnabled = page < 2;
            RippleForm.Visibility = Photo.Visibility = page == 0 ? Visibility.Visible : Visibility.Collapsed;
            CoreForm.Visibility = page == 1 ? Visibility.Visible : Visibility.Collapsed;
            WireForm.Visibility = page == 2 ? Visibility.Visible : Visibility.Collapsed;
            Diagram.Visibility = page == 0 ? Visibility.Collapsed : Visibility.Visible;
            OverviewRms.Text = string.IsNullOrWhiteSpace(Rms.Text) && supply.InputRms is double current
                ? Ui.T($"{current:F2}（总览）", $"{current:F2} (auto)") : "";
            Auto.IsEnabled = Method.SelectedIndex == 0;
            Auto.Opacity = Auto.IsEnabled ? 1 : .47;
            L.IsReadOnly = !supply.Pulsed && Auto.IsChecked == true;
            L.Foreground = L.IsReadOnly ? Blue : Foreground;
            Retention.IsReadOnly = AutoBias.IsChecked == true;
            Retention.Foreground = Retention.IsReadOnly ? Blue : Foreground;
            if (Retention.IsReadOnly) Retention.Clear();
            CatalogAl.Text = string.IsNullOrWhiteSpace(Al.Text) ? Ui.T($"{SelectedRing.Al:g}（型号库）", $"{SelectedRing.Al:g} (catalog)") : "";
            (PreviewTitle.Text, Caption.Text, CheckTitle.Text) = page switch
            {
                1 => (Ui.T("磁芯尺寸", "Core dimensions"), "Kool Mµ  ·  μᵣ = 60", Ui.T("磁密校核", "Flux check")),
                2 => (Ui.T("绕组截面", "Cross-section"), Ui.T("漆包圆铜线", "Round magnet wire"), Ui.T("绕组校核", "Winding check")),
                _ => (Ui.T("电感预览", "Inductor"), Ui.T("结构示意", "Illustration"), supply.Pulsed ? Ui.T("工况校核", "Mode check") : Ui.T("纹波校核", "Ripple check"))
            };
            Rows.Children.Clear();
            Sketch.Children.Clear();
            Meter.Visibility = Visibility.Collapsed;
            ErrorText.Text = "";
            Metric.Text = Ui.Metric(page switch { 1 => "建议绕制匝数", 2 => "总铜截面积", _ => supply.Pulsed ? "设计电感上限" : Method.SelectedIndex == 1 ? "最大纹波峰峰值" : "最小电感量" });
            Result.Text = "—";
            if (page == 1)
            {
                DrawCore();
                BiasInfo.Foreground = Muted;
                BiasInfo.Text = $"Magnetics  ·  {SelectedRing.Code}   /   ℓₑ = {SelectedRing.PathMm:g} mm";
            }
            if (L.IsReadOnly) L.Clear();
            OperatingCore? point = null;
            try
            {
                if (L.IsReadOnly) L.Text = (SelectedInductance(PeakVoltTime()) / LScale).ToString("G12");
                if (supply.Pulsed) _ = Wave;
                if (page > 0) point = OperatingPoint();
            }
            finally
            {
                if (page == 2) RecommendWire(point?.Design.Turns);
            }
            if (point?.BiasOe is double h)
            {
                Retention.Text = point.Retained.ToString("0.##");
                BiasInfo.Text = $"Magnetics  ·  ℓₑ {SelectedRing.PathMm:g} mm  ·  H {h:F1} Oe";
                if (point.Extrapolated) BiasInfo.Text += Ui.T("\n保留率低于 30%，仅供外推参考。请增加叠片。", "\nBelow 30%: extrapolation only. Increase stack.");
                BiasInfo.Foreground = Retention.Foreground = point.Extrapolated ? Warn : Blue;
            }
            else BiasInfo.Foreground = Muted;
            if (page == 2 && wireChoice is { Fill: double fill } preview &&
                string.IsNullOrWhiteSpace(Bare.Text) && string.IsNullOrWhiteSpace(Coated.Text) && string.IsNullOrWhiteSpace(Strands.Text))
            {
                DrawWires(preview.Gauge.Bare, preview.Gauge.Coated, preview.Strands);
                Caption.Text = Ui.T("推荐预览", "Suggested wire");
                Status.Foreground = Blue;
                Status.Text = Ui.T("待应用", "Not applied");
                ErrorText.Foreground = Muted;
                ErrorText.Text = Ui.T("点击“应用推荐”填入线径和股数，或直接填写实际绕组参数。",
                    "Apply the suggested wire or enter the actual dimensions and strand count.");
                ShowMeter(fill, string.IsNullOrWhiteSpace(FillMax.Text) ? null : Read(FillMax, 100), false);
                MeterTitle.Text = Ui.T("预计窗口占用率", "Estimated fill");
                return;
            }
            var check = Calculate(page, point);
            if (page == 2) DrawWires(Read(Bare), Read(Coated), (int)Read(Strands));
            if (check.Used is double used) ShowMeter(used, check.Ceiling, page == 1);
            Metric.Text = Ui.Metric(check.Metric);
            Result.Text = Ui.Metric(check.Value);
            Status.Text = check.Problem == "" ? Ui.T("✓  满足要求", "✓  Pass") : "!  " + Ui.Metric(check.Problem);
            Status.Foreground = check.Problem == "" ? Good : Warn;
            foreach (var (label, value) in check.Rows)
            {
                var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(new TextBlock { Text = Ui.Metric(label), Foreground = Muted, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Right,
                    Child = new TextBlock { Text = Ui.Metric(value), FontWeight = FontWeights.SemiBold, FontSize = 14 } });
                Rows.Children.Add(new Border { Child = row, BorderBrush = (Brush)FindResource("BorderBrushLight"),
                    BorderThickness = new Thickness(0, Rows.Children.Count == 0 ? 0 : 1, 0, 0) });
            }
        }
        catch (ArgumentException ex)
        {
            Status.Text = supply.Pulsed && ex is not MissingInput ? Ui.T("需调整", "Review") : Ui.T("待完善", "Incomplete");
            Status.Foreground = ErrorText.Foreground = validate ? Warn : Muted;
            ErrorText.Text = ex.Message;
            if (Page == 2) Label(UseWire.IsEnabled ? Ui.T("应用推荐或手填线径和股数", "Apply a wire choice or enter dimensions") :
                Ui.T("等待绕组参数", "Waiting for winding inputs"), 210, 106, Muted);
        }
        finally
        {
            updating = false;
            if (previous != OperatingConditions) OperatingChanged?.Invoke(OperatingConditions);
        }
    }

    private void Calculate_Click(object sender, RoutedEventArgs e) => Refresh(validate: true);
    private void Reset_Click(object sender, RoutedEventArgs e) => Apply(Defaults, Page);

    internal void SetConditions(PfcConditions conditions)
    {
        supply = conditions;
        Refresh();
    }

    internal Design Capture() => new(Method.SelectedIndex, Auto.IsChecked == true, Limit.Text, LimitUnit.SelectedIndex,
        Auto.IsChecked == true ? "" : L.Text, LUnit.SelectedIndex, Rms.Text, Core.SelectedIndex, StackCount.Text, Al.Text, AutoBias.IsChecked == true ? "" : Retention.Text, Bmax.Text,
        Bare.Text, Coated.Text, Strands.Text, Jmax.Text, FillMax.Text, AutoBias.IsChecked == true, PulseL.Text);

    internal void Apply(Design d, int page = -1)
    {
        updating = true;
        if (page is -1 or 0)
        {
            Method.SelectedIndex = d.Method;
            Auto.IsChecked = d.Auto;
            Manual.IsChecked = !d.Auto;
            PulseL.Text = d.PulseInductance;
            LimitUnit.SelectedIndex = d.CurrentUnit;
            LUnit.SelectedIndex = d.LUnit;
            (Limit.Text, L.Text, Rms.Text) = (d.Limit, d.Auto ? "" : d.L, d.Rms);
        }
        if (page is -1 or 1)
        {
            CloseSearch();
            Core.SelectedIndex = d.Core;
            manualRetention = d.Retention;
            AutoBias.IsChecked = d.CurveBias;
            ManualBias.IsChecked = !d.CurveBias;
            (StackCount.Text, Al.Text, Retention.Text, Bmax.Text) = (d.Count, d.Al, d.Retention, d.Bmax);
        }
        if (page is -1 or 2)
            (Bare.Text, Coated.Text, Strands.Text, Jmax.Text, FillMax.Text) = (d.Bare, d.Coated, d.Strands, d.Jmax, d.FillMax);
        updating = false;
        Refresh();
    }

    internal static bool IsValid(Design d) => d.Core >= 0 && d.Core < Ring.Catalog.Length &&
        d.Method is 0 or 1 && !(d.Method == 1 && d.Auto) && d.CurrentUnit is 0 or 1 && d.LUnit is >= 0 and <= 2;

    internal ModuleProgress Progress()//根据当前输入和计算结果生成设计进度报告，返回一个 ModuleProgress 对象
    {
        var d = Capture();
        bool started = supply.Pulsed && OperatingConditions.Wave != null || new[] { d.PulseInductance, d.Limit, d.L, d.Rms, d.Count, d.Al, d.Retention, d.Bmax,
            d.Bare, d.Coated, d.Strands, d.Jmax, d.FillMax }.Any(value => !string.IsNullOrWhiteSpace(value));
        DesignStep Step(string title, int page)
        {
            string name = Ui.T(title, Ui.Section(title));
            if (!started) return new(name, false);
            try
            {
                var check = Calculate(page);
                if (check.Violation != null) return new(name, false, Ui.Metric(check.Violation));
                return check.MissingLimit == null ? new(name, true) : new(name, false, Hint: Ui.Metric(check.MissingLimit));
            }
            catch (MissingInput ex) { return new(name, false, Hint: ex.Message); }
            catch (ArgumentException ex) { return new(name, false, Ui.T($"请检查{title}", $"Check {name}"), ex.Message); }
        }
        return new(started, Ui.T("磁芯与绕组校核通过", "Checks passed"), Titles.Select(Step).ToArray());
    }

    internal DesignSection[] ReportSections()
    {
        DesignSection Section(int page)
        {
            string title = Titles[page];
            try
            {
                var point = page == 0 ? null : OperatingPoint();
                var check = Calculate(page, point);
                ReportField[] inputs = page switch
                {
                    0 when supply.Pulsed => [new("工作模式", Wave.Limited ? "CrM / DCM" : supply.ModeName),
                          new(ManualPulse ? "指定电感" : "自动电感", $"{SelectedL():G6} μH"),
                          supply.Mode == "DCM" ? new("目标零电流占比", $"{supply.IdlePercent:G6}%") :
                              new("频率上限", supply.CeilingKHz is double limit ? $"{limit:G6} kHz" : "不限")],
                    0 => [new("计算方式", Method.SelectedIndex == 0 ? "按纹波电流计算" : "按电感量反算纹波"),
                          new("电感取值", Auto.IsChecked == true ? "自动推荐" : "手动指定"),
                          new("工作模式", supply.Mode)],
                    1 => [new("磁芯型号", SelectedRing.Code), new("叠加数量", $"{Read(StackCount)} 片"),
                          new("单片标称 AL", $"{NominalAl:G6} nH/匝²"), new(point!.Extrapolated ? "AL 保留率（外推）" : point.BiasOe == null ? "AL 保留率（手动）" : "AL 保留率（曲线）", $"{point.Retained:F2}%")],
                    _ => [new("裸铜 / 含漆直径", $"{Read(Bare):G6} / {Read(Coated):G6} mm"),
                          new("并绕股数", $"{Read(Strands)} 股"),
                          new(supply.Pulsed ? "绕组电流有效值" : "输入电流有效值", $"{WindingCurrent():F2} A"),
                          new("电流来源", supply.Pulsed ? "半周波形积分" : string.IsNullOrWhiteSpace(Rms.Text) ? "设计总览" : "手动指定")]
                };
                return new(title, check.Metric, check.Value, check.Problem,
                    [.. inputs, .. check.Rows.Select(r => new ReportField(r.Label, r.Value))]);
            }
            catch (ArgumentException ex) { return DesignSection.Pending(title, ex.Message); }
        }
        return Enumerable.Range(0, Titles.Length).Select(Section).ToArray();
    }
}
