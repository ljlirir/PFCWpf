using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PFCWpf;

public partial class InductorView : UserControl
{
    // Magnetics Kool Mµ 60µ, coated dimensions in mm, Ae in mm², AL in nH/turn².
    // https://www.mag-inc.com/advanced-part-number-finder?pn=77
    private record Ring(string Code, double OD, double ID, double Height, double Ae, double Al, double VolumeCm3);
    private static readonly Ring[] Rings = [
        new("0077071A7", 33.66, 19.46, 11.43, 65.6, 61, 5.34),
        new("0077439A7", 47.63, 23.32, 18.92, 199, 135, 21.3),
        new("0077537A7", 54.90, 28.10, 15.30, 174, 104, 22.0)
    ];
    private record Design(PfcConditions? Supply, int Method, bool Auto, string Limit, int CurrentUnit,
        string L, int LUnit, string Rms, int Core, string Count, string Al, string Retention,
        string Bmax, string Bare, string Coated, string Strands, string Jmax, string FillMax);
    private static readonly Design Default = new(null, 0, false, "", 0, "", 0, "", 1,
        "", "", "", "", "", "", "", "", "");
    private readonly Design?[] drafts = new Design?[3];
    private readonly (string Name, TextBox[] Fields)[] sections;
    private int slot;
    private PfcConditions supply = PfcConditions.Empty;
    private bool updating;
    private int Page => CoreTab.IsChecked == true ? 1 : WireTab.IsChecked == true ? 2 : 0;
    private Ring SelectedRing => Rings[Core.SelectedIndex];
    private double LScale => LUnit.SelectedIndex switch { 1 => 1000, 2 => 1e6, _ => 1 };
    private double IScale => LimitUnit.SelectedIndex == 1 ? .001 : 1;
    private static readonly Brush Blue = new SolidColorBrush(Color.FromRgb(23, 100, 232));
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(82, 103, 132));
    private static readonly Brush Good = new SolidColorBrush(Color.FromRgb(0, 134, 80));
    private static readonly Brush Warn = new SolidColorBrush(Color.FromRgb(185, 78, 12));

    public InductorView()
    {
        InitializeComponent();
        Method.ItemsSource = new[] { "按纹波电流计算", "按电感量反算纹波" };
        Core.ItemsSource = Rings.Select(r => $"{r.Code}  Φ{r.OD:g} mm");
        foreach (var tab in new[] { RippleTab, CoreTab, WireTab })
            tab.Checked += (_, _) => { Fields.ScrollToTop(); Refresh(); };
        sections = [("电感量计算", [Limit, L]), ("磁芯选型", [StackCount, Al, Retention, Bmax]),
                    ("绕组设计", [Bare, Coated, Strands, Jmax, FillMax])];
        foreach (var field in sections.SelectMany(section => section.Fields))
            field.TextChanged += (_, _) => Refresh();
        Rms.TextChanged += (_, _) => Refresh();
        Manual.Checked += (_, _) => Refresh();
        Auto.Checked += (_, _) => Refresh();
        Method.SelectionChanged += (_, _) => { if (!updating && Method.SelectedIndex == 1) Manual.IsChecked = true; Refresh(); };
        Core.SelectionChanged += (_, _) => { if (!updating) Al.Text = $"{SelectedRing.Al}"; Refresh(); };
        LimitUnit.SelectionChanged += (_, e) => ChangeUnit(Limit, e, IScale, [1, .001]);
        LUnit.SelectionChanged += (_, e) => ChangeUnit(L, e, LScale, [1, 1000, 1e6]);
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

    private void ChangeUnit(TextBox field, SelectionChangedEventArgs e, double scale, double[] factors)
    {
        if (updating || e.RemovedItems.Count == 0 || e.AddedItems.Count == 0) return;
        int previous = ((ComboBox)e.Source).Items.IndexOf(e.RemovedItems[0]);
        if (TryNumber(field.Text, out double value)) field.Text = (value * factors[previous] / scale).ToString("G12");
        Refresh();
    }

    private static bool TryNumber(string text, out double value) =>
        (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
         double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) && double.IsFinite(value) && value > 0;

    private static double Read(TextBox field, double max = 1e6, bool integer = false)
    {
        if (!TryNumber(field.Text, out double v) || v > max || v < 1e-9 || (integer && v != Math.Floor(v)))
        {
            string label = System.Windows.Automation.AutomationProperties.GetName(field);
            if (string.IsNullOrWhiteSpace(field.Text)) throw new ArgumentException($"请在电感设计中填写{label}。");
            throw new ArgumentException($"{label}应为不超过 {max:g} 的正{(integer ? "整数" : "数")}。");
        }
        return v;
    }

    private static double Recommend(double minimum)
    {
        double scale = Math.Pow(10, Math.Floor(Math.Log10(minimum)));
        double[] e12 = [1, 1.2, 1.5, 1.8, 2.2, 2.7, 3.3, 3.9, 4.7, 5.6, 6.8, 8.2, 10];
        return e12.First(n => n * scale >= minimum * (1 - 1e-12)) * scale;
    }

    private record Check(string Metric, string Value, string Problem, params (string Label, string Value)[] Rows);
    private string? ConditionError => supply.VoltageError ?? supply.SwitchingError ??
        (supply.Mode != "CCM" ? $"当前为 {supply.Mode}，电感计算仅支持 CCM。请在设计总览切换模式。" : null);
    private const string NeedCurrent = "请在电感量计算页填写输入电流，或在总览补充功率、效率和功率因数。";
    private double InputCurrent() => string.IsNullOrWhiteSpace(Rms.Text)
        ? supply.InputRms ?? throw new ArgumentException(NeedCurrent) : Read(Rms);

    private double PeakVoltTime()
    {
        if (ConditionError is string error) throw new ArgumentException(error);
        // CCM boost: max[v(1-v/Vo)] over the rectified input sinusoid.
        double output = supply.Output!.Value;
        double v = Math.Min(Math.Sqrt(2) * supply.Input!.Value, output / 2);
        return v * (1 - v / output) * 1000 / supply.KHz!.Value;
    }

    private double SelectedInductance(double voltTime)
    {
        double selected = Auto.IsChecked == true ? Recommend(voltTime / (Read(Limit) * IScale)) : Read(L) * LScale;
        if (selected is < .001 or > 1e6) throw new ArgumentException("请将电感量调整至 0.001 μH 至 1 H 范围内。");
        return selected;
    }

    private CoreDesign CoreFor(double selected)
    {
        var ring = SelectedRing;
        double count = Read(StackCount, 20, true);
        double effectiveAl = Read(Al) * count * Read(Retention, 100) / 100;
        double turns = Math.Ceiling(Math.Sqrt(selected * 1000 / effectiveAl));
        if (turns > 1e6) throw new ArgumentException("匝数过大，请检查电感系数与保留率。");
        return new(ring.Code, count, turns, effectiveAl * turns * turns / 1000,
            ring.Ae * count, ring.VolumeCm3 * count, ring.OD - ring.ID + 2 * ring.Height * count);
    }

    internal CoreDesign ReadCore() => CoreFor(SelectedInductance(PeakVoltTime()));

    private (double Area, double Coated, int Strands) ReadWire()
    {
        double bare = Read(Bare, 20), coated = Read(Coated, 20);
        if (coated < bare) throw new ArgumentException("单股含漆外径不能小于裸铜直径。");
        int strands = (int)Read(Strands, 10000, true);
        return (Math.PI * bare * bare * strands / 4, coated, strands);
    }

    internal WindingDesign ReadWinding()
    {
        double current = InputCurrent();
        var wire = ReadWire();
        return new(current, wire.Area, wire.Coated, !string.IsNullOrWhiteSpace(Rms.Text));
    }

    private Check Calculate(int page, bool updateSelection = false)
    {
        double voltTime = PeakVoltTime();
        double limit = Read(Limit) * IScale;
        double minimum = voltTime / limit;
        double selected = SelectedInductance(voltTime);
        if (updateSelection && Auto.IsChecked == true) L.Text = (selected / LScale).ToString("G12");
        double ripple = voltTime / selected;
        bool reverse = Method.SelectedIndex == 1;
        if (page == 0) return new(reverse ? "最大纹波峰峰值" : "最小电感量", reverse ? $"{ripple:F2} A" : $"{minimum:F2} μH",
            ripple > limit * (1 + 1e-12) ? "纹波超限" : "", ("选用电感量", $"{selected:G6} μH"),
            (reverse ? "最小电感量" : "最大纹波峰峰值", reverse ? $"{minimum:F2} μH" : $"{ripple:F2} A"), ("允许纹波峰峰值", $"{limit:F2} A"));

        double current = InputCurrent();
        var core = CoreFor(selected);
        double turns = core.Turns, actual = core.MicroHenries;
        double peak = Math.Sqrt(2) * current + voltTime / actual / 2;
        double flux = actual * peak / (turns * core.AreaMm2);
        double allowed = Read(Bmax, 10);
        if (page == 1) return new("建议绕制匝数", $"{turns} 匝", flux > allowed ? "磁密超限" : "",
            ("取整后电感量", $"{actual:F2} μH"), ("峰值电流上界", $"{peak:F2} A"),
            ("估算峰值磁密 / 上限", $"{flux:F3} / {allowed:G4} T"), ("有效截面积", $"{core.AreaMm2:G6} mm²"));

        var (area, coated, strands) = ReadWire();
        double density = current / area, maxDensity = Read(Jmax, 1000);
        double fill = 100 * turns * strands * Math.Pow(coated / SelectedRing.ID, 2), maxFill = Read(FillMax, 100);
        string problem = density > maxDensity && fill > maxFill ? "两项超限" : density > maxDensity ? "电流密度超限" : fill > maxFill ? "窗口超限" : "";
        return new("总铜截面积", $"{area:F3} mm²", problem, ("绕制匝数", $"{turns} 匝"),
            ("电流密度 / 上限", $"{density:F2} / {maxDensity:G4} A/mm²"), ("窗口占用率 / 上限", $"{fill:F1}% / {maxFill:G4}%"),
            ("按电流密度所需股数", $"≥ {Math.Ceiling(current / maxDensity / (area / strands))} 股"));
    }

    private string? MissingInput()
    {
        if (ConditionError is string error) return error;
        if (Page > 0 && string.IsNullOrWhiteSpace(Rms.Text) && supply.InputRms == null) return NeedCurrent;
        foreach (var (name, fields) in sections.Take(Page + 1))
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
            RippleForm.Visibility = Photo.Visibility = page == 0 ? Visibility.Visible : Visibility.Collapsed;
            CoreForm.Visibility = page == 1 ? Visibility.Visible : Visibility.Collapsed;
            WireForm.Visibility = page == 2 ? Visibility.Visible : Visibility.Collapsed;
            Diagram.Visibility = page == 0 ? Visibility.Collapsed : Visibility.Visible;
            OverviewRms.Text = string.IsNullOrWhiteSpace(Rms.Text) && supply.InputRms is double current
                ? $"{current:F2}（总览）" : "";
            Auto.IsEnabled = Method.SelectedIndex == 0;
            Auto.Opacity = Auto.IsEnabled ? 1 : .47;
            L.IsReadOnly = Auto.IsChecked == true;
            L.Foreground = L.IsReadOnly ? Blue : Foreground;
            (PreviewTitle.Text, Caption.Text, CheckTitle.Text) = page switch
            {
                1 => ("磁芯尺寸", "Kool Mµ  ·  μᵣ = 60", "磁密校核"),
                2 => ("绕组截面", "漆包圆铜线", "绕组校核"),
                _ => ("电感预览", "结构示意", "纹波校核")
            };
            Rows.Children.Clear();
            Sketch.Children.Clear();
            ErrorText.Text = "";
            ErrorText.Foreground = Warn;
            if (!validate && MissingInput() is string hint)
            {
                Status.Text = "未计算";
                Status.Foreground = Muted;
                Metric.Text = page switch { 1 => "建议绕制匝数", 2 => "总铜截面积", _ => Method.SelectedIndex == 1 ? "最大纹波峰峰值" : "最小电感量" };
                Result.Text = "—";
                ErrorText.Foreground = Muted;
                ErrorText.Text = hint;
                if (page > 0) Label("等待输入参数", 210, 106, Muted);
                if (L.IsReadOnly) L.Clear();
                return;
            }
            var check = Calculate(page, updateSelection: true);
            if (page == 1) DrawCore();
            if (page == 2) DrawWires();
            Metric.Text = check.Metric;
            Result.Text = check.Value;
            Status.Text = check.Problem == "" ? "✓  满足要求" : "!  " + check.Problem;
            Status.Foreground = check.Problem == "" ? Good : Warn;
            foreach (var (label, value) in check.Rows)
            {
                var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(new TextBlock { Text = label, Foreground = Muted, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Right,
                    Child = new TextBlock { Text = value, FontWeight = FontWeights.SemiBold, FontSize = 14 } });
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
            if (L.IsReadOnly) L.Clear();
            if (Page > 0) Label("请检查设计参数", 210, 106, Muted);
        }
        finally { updating = false; }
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

    private Design Capture() => new(supply, Method.SelectedIndex, Auto.IsChecked == true, Limit.Text, LimitUnit.SelectedIndex,
        L.Text, LUnit.SelectedIndex, Rms.Text, Core.SelectedIndex, StackCount.Text, Al.Text, Retention.Text, Bmax.Text,
        Bare.Text, Coated.Text, Strands.Text, Jmax.Text, FillMax.Text);

    private void Apply(Design d, int page = -1)
    {
        updating = true;
        if (page is -1 or 0)
        {
            Method.SelectedIndex = d.Method;
            Auto.IsChecked = d.Auto;
            Manual.IsChecked = !d.Auto;
            LimitUnit.SelectedIndex = d.CurrentUnit;
            LUnit.SelectedIndex = d.LUnit;
            (Limit.Text, L.Text, Rms.Text) = (d.Limit, d.Auto ? "" : d.L, d.Rms);
        }
        if (page is -1 or 1)
        {
            Core.SelectedIndex = d.Core;
            (StackCount.Text, Al.Text, Retention.Text, Bmax.Text) = (d.Count, d.Al, d.Retention, d.Bmax);
        }
        if (page is -1 or 2)
            (Bare.Text, Coated.Text, Strands.Text, Jmax.Text, FillMax.Text) = (d.Bare, d.Coated, d.Strands, d.Jmax, d.FillMax);
        updating = false;
        Refresh();
    }

    private string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PFC Design");
    private string FileName => Path.Combine(Folder, $"Inductor-{(char)('A' + slot)}.json");
    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (Capture() with { Supply = null } != Default && MessageBox.Show("载入将替换本页设计参数，工况仍由设计总览提供。是否继续？", "载入方案",
            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            var d = JsonSerializer.Deserialize<Design>(File.ReadAllText(FileName));
            if (d == null || d.Core < 0 || d.Core >= Rings.Length || d.Method is < 0 or > 1 ||
                d.CurrentUnit is < 0 or > 1 || d.LUnit is < 0 or > 2)
                throw new JsonException("选项或单位无效。");
            Apply(d);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            MessageBox.Show("无法读取电感方案，已保留当前输入。\n" + ex.Message, "电感设计");
        }
    }

    internal DesignSection[] ReportSections()
    {
        DesignSection Section(int page)
        {
            string title = sections[page].Name;
            try
            {
                var check = Calculate(page);
                ReportField[] inputs = page switch
                {
                    0 => [new("计算方式", (string)Method.SelectedItem),
                          new("电感取值", Auto.IsChecked == true ? "自动推荐" : "手动指定"),
                          new("工作模式", supply.Mode)],
                    1 => [new("磁芯型号", SelectedRing.Code), new("叠加数量", $"{Read(StackCount)} 片"),
                          new("单片标称 AL", $"{Read(Al):G6} nH/匝²"), new("偏置后 AL 保留率", $"{Read(Retention):G6}%")],
                    _ => [new("裸铜 / 含漆直径", $"{Read(Bare):G6} / {Read(Coated):G6} mm"),
                          new("并绕股数", $"{Read(Strands)} 股"),
                          new("输入电流有效值", $"{InputCurrent():F2} A"),
                          new("电流来源", string.IsNullOrWhiteSpace(Rms.Text) ? "设计总览" : "手动指定")]
                };
                return new(title, check.Metric, check.Value, check.Problem,
                    [.. inputs, .. check.Rows.Select(r => new ReportField(r.Label, r.Value))]);
            }
            catch (ArgumentException ex) { return DesignSection.Pending(title, ex.Message); }
        }
        return Enumerable.Range(0, sections.Length).Select(Section).ToArray();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            for (int page = 0; page < sections.Length; page++) Calculate(page);
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FileName, JsonSerializer.Serialize(Capture(), new JsonSerializerOptions { WriteIndented = true }));
            Restore.Visibility = Visibility.Visible;
            MessageBox.Show($"已保存至 {FileName}", "保存方案");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { MessageBox.Show(ex.Message, "电感设计", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
