using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PFCWpf;

public partial class InductorView
{
    private string manualRetention = "";
    private WireGauge.Choice? wireChoice;

    private void Previous_Click(object sender, RoutedEventArgs e)
    {
        if (Page == 1) RippleTab.IsChecked = true;
        else if (Page == 2) CoreTab.IsChecked = true;
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (Page == 0) CoreTab.IsChecked = true;
        else if (Page == 1) WireTab.IsChecked = true;
    }

    private void OpenSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchPane.Visibility = Visibility.Visible;
        Fields.Visibility = Visibility.Hidden;
        CoreSearch.Clear();
        FilterRings();
        CoreSearch.Focus();
    }

    private void CloseSearch()
    {
        SearchPane.Visibility = Visibility.Collapsed;
        Fields.Visibility = Visibility.Visible;
    }

    private void CloseSearch_Click(object sender, RoutedEventArgs e)
    {
        CloseSearch();
        OpenSearch.Focus();
    }

    private void Search_Changed(object sender, TextChangedEventArgs e) => FilterRings();

    private void FilterRings()
    {
        string q = CoreSearch.Text.Trim();
        SearchHint.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var results = Ring.Catalog.Where(r => r.Code.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(r => r.OD).ToArray();
        CoreMatches.ItemsSource = results;
        SearchCount.Text = results.Length == 0 ? Ui.T("未找到型号，请尝试部分编号。", "No match. Try part of the number.") :
            Ui.T($"Magnetics  ·  Kool Mµ 60μ   /   {results.Length} 个型号", $"Magnetics  ·  Kool Mµ 60µ   /   {results.Length} parts");
    }

    private void Search_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) CloseSearch_Click(sender, e);
        else if (e.Key == Key.Enter && CoreSearch.IsKeyboardFocused && CoreMatches.Items.Count > 0)
            SelectRing((Ring)CoreMatches.Items[0]);
        else return;
        e.Handled = true;
    }

    private void ChooseRing_Click(object sender, RoutedEventArgs e) => SelectRing((Ring)((Button)sender).Tag);

    private void SelectRing(Ring ring)
    {
        CloseSearch();
        Core.SelectedItem = ring;
        Al.Text = ring.Al.ToString("G");
        Core.Focus();
    }

    private void ShowMeter(double actual, double? limit, bool flux)//显示窗口占用率或磁密占上限的进度条，actual为实际值，limit为上限值，flux为true时显示磁密占上限，否则显示窗口占用率
    {
        // The window uses an absolute 0–100% scale. Flux is referenced to its user limit.
        if (flux && limit == null) return;
        double scale = flux ? limit!.Value : 100;
        double ratio = Math.Clamp(actual / scale, 0, 1);
        double threshold = (limit ?? scale) / scale;
        Meter.Visibility = Visibility.Visible;
        Filled.Width = new GridLength(ratio, GridUnitType.Star);
        Empty.Width = new GridLength(1 - ratio, GridUnitType.Star);
        BeforeLimit.Width = new GridLength(threshold, GridUnitType.Star);
        AfterLimit.Width = new GridLength(1 - threshold, GridUnitType.Star);
        LimitMark.Visibility = limit == null ? Visibility.Collapsed : Visibility.Visible;
        MeterTitle.Text = flux ? Ui.T("磁密占上限", "Flux vs. limit") : Ui.T("绕组窗口占用率", "Window fill");
        MeterValue.Text = flux ? $"{100 * actual / scale:F1}%" : limit == null ? $"{actual:F1}%" : $"{actual:F1}% / {limit:G4}%";
        MeterBar.Background = MeterValue.Foreground = limit == null ? Blue : actual > limit ? Warn : Good;
        Meter.ToolTip = MeterTitle.Text + "  " + MeterValue.Text;
    }

    private void RecommendWire(double? turns)//根据绕组匝数计算并显示推荐导线规格，若turns为null则不显示
    {
        wireChoice = null;
        UseWire.IsEnabled = false;
        WireAdvice.ToolTip = null;
        WireAdvice.Foreground = Muted;
        try
        {
            double current = WindingCurrent();
            double density = Read(Jmax, 1000);
            double? limit = string.IsNullOrWhiteSpace(FillMax.Text) ? null : Read(FillMax, 100);
            wireChoice = WireGauge.Suggest(current, density, OperatingConditions.Wave?.MaxKHz ?? supply.KHz, SelectedRing, turns, limit);
            if (wireChoice is not { } choice)
            {
                WireAdvice.Text = Ui.T("没有合适线规，请检查频率或窗口", "No fit. Check frequency and window.");
                WireAdvice.Foreground = Warn;
                return;
            }
            var wire = choice.Gauge;
            WireAdvice.Text = Ui.T($"推荐 AWG {wire.Awg} · Ø{wire.Bare:g} mm × {choice.Strands} 股",
                $"AWG {wire.Awg} · Ø{wire.Bare:g} mm × {choice.Strands}");
            string fill = choice.Fill is double f ? Ui.T($"窗口占用 {f:F1}%", $"Window fill {f:F1}%") : Ui.T("待校核窗口", "Window pending");
            WireAdvice.ToolTip = Ui.T($"含漆外径 {wire.Coated:g} mm · {fill}", $"Coated OD {wire.Coated:g} mm · {fill}");
            WireAdvice.Foreground = Blue;
            UseWire.IsEnabled = true;
        }
        catch (ArgumentException ex) { WireAdvice.Text = ex.Message; }
    }

    private void UseWire_Click(object sender, RoutedEventArgs e)//使用推荐导线规格
    {
        if (wireChoice is not { } choice) return;
        updating = true;
        (Bare.Text, Coated.Text, Strands.Text) = (choice.Gauge.Bare.ToString("G"), choice.Gauge.Coated.ToString("G"), choice.Strands.ToString());
        updating = false;
        Refresh();
    }
}
