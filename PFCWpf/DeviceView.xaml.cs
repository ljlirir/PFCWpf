using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace PFCWpf;

public partial class DeviceView : UserControl
{
    private PfcConditions supply = PfcConditions.Empty;
    private sealed record Plan(DeviceArm High, DeviceArm Line, bool IsHigh = true);
    private static readonly Plan Blank = new(new(PowerDevice.Sic), new(PowerDevice.Si));
    private readonly Plan[] drafts = [Blank, Blank, Blank];
    private int slot;
    private bool updating;
    private Plan Design { get => drafts[slot]; set => drafts[slot] = value; }
    internal PowerDevice? AppliedHigh => PowerDevice.Find(Design.High.Applied);
    internal PowerDevice? AppliedLine => PowerDevice.Find(Design.Line.Applied);
    private bool High => Design.IsHigh;
    private DeviceArm Arm
    {
        get => High ? Design.High : Design.Line;
        set => Design = High ? Design with { High = value } : Design with { Line = value };
    }
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(82, 103, 132));
    private static readonly Brush Warning = new SolidColorBrush(Color.FromRgb(179, 71, 16));

    public DeviceView()
    {
        InitializeComponent();
        HighFrequencyArmButton.Checked += (_, _) => SwitchArm(true);
        LowFrequencyArmButton.Checked += (_, _) => SwitchArm(false);
        Scheme.SelectionChanged += (_, _) =>
        {
            if (Scheme.SelectedIndex < 0) return;
            slot = Scheme.SelectedIndex;
            supply = PfcConditions.Empty;
            ShowPlan();
        };
        DeviceTypeComboBox.SelectionChanged += (_, _) =>
        {
            if (updating || DeviceTypeComboBox.SelectedItem is not string family) return;
            bool switchUnits = (family == PowerDevice.Igbt) != (Arm.Family == PowerDevice.Igbt);
            Arm = Arm with { Family = family, Package = DeviceArm.AllPackages, Limit = switchUnits ? "" : Arm.Limit };
            ShowArm();
        };
        PackageBox.SelectionChanged += (_, _) => Refresh();
        foreach (var field in new[] { Voltage, Current, Limit, Characteristic })
            field.TextChanged += (_, _) => Refresh();
        BindUnit(Voltage, VoltageUnit, 1000m);
        BindUnit(Current, CurrentUnit, 0.001m);
        ShowPlan();
    }

    private void BindUnit(TextBox field, ComboBox unit, decimal scale)
    {
        unit.SelectionChanged += (_, e) =>
        {
            if (updating || e.RemovedItems.Count == 0 || unit.SelectedIndex < 0) return;
            if (DeviceArm.TryNumber(field.Text, out var number) && number is > 0 and <= 1e12m)
            {
                updating = true;
                field.Text = (unit.SelectedIndex == 1 ? number / scale : number * scale).ToString("G29");
                updating = false;
            }
            Refresh();
        };
    }

    private void SwitchArm(bool high)
    {
        if (updating || High == high) return;
        Design = Design with { IsHigh = high };
        ShowArm();
    }

    internal void SetConditions(PfcConditions conditions)
    {
        supply = conditions;
        ConditionsBar.Display(conditions);
        Refresh();
    }

    private decimal OutputVoltage => (decimal)(supply.Output ?? 0);

    private void ShowPlan()
    {
        Restore.Visibility = System.IO.File.Exists(FileName) ? Visibility.Visible : Visibility.Collapsed;
        ShowArm();
    }

    private void ShowArm()
    {
        updating = true;
        var a = Arm;
        HighFrequencyArmButton.IsChecked = High;
        LowFrequencyArmButton.IsChecked = !High;
        DeviceTypeComboBox.ItemsSource = High ? PowerDevice.HighTypes : PowerDevice.LineTypes;
        DeviceTypeComboBox.SelectedItem = a.Family;
        PackageBox.ItemsSource = DeviceArm.Packages(a.Family);
        PackageBox.SelectedItem = a.Package;
        (VoltageUnit.SelectedIndex, CurrentUnit.SelectedIndex) = (a.VoltageUnit, a.CurrentUnit);
        (Voltage.Text, Current.Text, Limit.Text, Characteristic.Text) = (a.Voltage, a.Current, a.Limit, a.Characteristic);
        bool igbt = a.Family == PowerDevice.Igbt;
        LimitLabel.Text = igbt ? "典型饱和压降上限" : "最大导通电阻";
        LimitUnitText.Text = igbt ? "V" : "mΩ";
        CharacteristicLabel.Text = High ? "典型栅极电荷上限" : "参考结温";
        CharacteristicUnitText.Text = High ? "nC" : "°C";
        ConductColumn.Header = igbt ? "典型饱和压降" : "最大导通电阻";
        ExtraColumn.Header = High ? "典型栅极电荷" : "工作结温";
        ExtraColumn.Binding = High ? new Binding(nameof(PowerDevice.GateCharge)) { StringFormat = "{0} nC" }
                                   : new Binding(nameof(PowerDevice.JunctionText));
        ExtraColumn.CanUserSort = High;
        TestConditions.Text = igbt ? "连续电流按壳温 25 °C，压降按额定电流、结温 25 °C" : "连续电流按壳温 25 °C，导通电阻按结温 25 °C";
        updating = false;
        Refresh();
    }

    private void Refresh()
    {
        if (updating) return;
        var a = Arm with { Voltage = Voltage.Text, Current = Current.Text, VoltageUnit = VoltageUnit.SelectedIndex,
            CurrentUnit = CurrentUnit.SelectedIndex, Limit = Limit.Text, Characteristic = Characteristic.Text,
            Package = (string)PackageBox.SelectedItem };
        PowerDevice[] matches;
        string? error = null;
        try { matches = a.Matches(High, OutputVoltage); }
        catch (ArgumentException ex) { error = ex.Message; matches = []; }
        var preview = matches.FirstOrDefault(d => d.Model == a.Preview) ?? matches.FirstOrDefault(d => d.Model == a.Applied)
                      ?? matches.FirstOrDefault();
        Arm = a with { Preview = preview?.Model };
        updating = true;
        CandidateGrid.ItemsSource = matches;
        CandidateGrid.SelectedItem = preview;
        updating = false;
        if (preview != null) CandidateGrid.ScrollIntoView(preview);
        CandidateCount.Text = $"共 {matches.Length} 款";
        EmptyMessage.Text = matches.Length > 0 ? "" : error != null ? "请修正筛选条件。" : "没有匹配的器件，请放宽筛选条件或重置。";
        PreviewEmpty.Text = error != null ? "请检查输入值" : preview == null ? "暂无匹配器件" : "";
        bool excluded = a.Applied != null && !matches.Any(d => d.Model == a.Applied);
        Hint.Foreground = error != null || excluded ? Warning : Muted;
        Hint.Text = error ?? (excluded ? $"已应用的 {a.Applied} 不在本次筛选结果中。" : supply.Output.HasValue ?
            $"总览初筛：耐压 ≥ {supply.Output:G8} V。" : "请在总览填写输出电压，当前仅按手动条件筛选。");
        Hint.ToolTip = "以设计总览的输出电压为耐压下限，手动设置更高时取较大值。";
        ShowPreview();
    }

    private void CandidateChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updating) return;
        Arm = Arm with { Preview = (CandidateGrid.SelectedItem as PowerDevice)?.Model };
        ShowPreview();
    }

    private void DisplayApplied(TextBlock label, string? model)
    {
        var device = PowerDevice.Find(model);
        var invalid = device != null && device.Volts < OutputVoltage;
        label.Text = invalid ? $"{model} · 需重选" : model ?? "未应用";
        label.Foreground = invalid ? Warning : model == null ? Muted : (Brush)FindResource("AccentBrush");
        label.ToolTip = invalid ? "已选器件不满足总览初筛下限，请重新选择。" : model;
    }

    private void ShowPreview()
    {
        var d = CandidateGrid.SelectedItem as PowerDevice;
        DisplayApplied(HighApplied, Design.High.Applied);
        DisplayApplied(LineApplied, Design.Line.Applied);
        PreviewPanel.Visibility = d == null ? Visibility.Collapsed : Visibility.Visible;
        DataSheet.Visibility = d == null ? Visibility.Collapsed : Visibility.Visible;
        ApplyButton.IsEnabled = d != null;
        ApplyButton.Content = d != null && d.Model == Arm.Applied ? "取消应用" : "应用所选器件";
        if (d == null)
        {
            if (CandidateGrid.Items.Count > 0) PreviewEmpty.Text = "请在下方选择器件";
            return;
        }
        PreviewEmpty.Text = "";
        PreviewModel.Text = d.Model;
        DetailType.Text = $"英飞凌  ·  {d.Family}";
        DetailVoltage.Text = $"{d.Volts} V";
        DetailCurrent.Text = $"{d.Amps} A";
        CurrentDescription.Text = d.CurrentNote == null ? "连续电流" : "连续电流 · 表 2";
        CurrentDescription.ToolTip = DetailCurrent.ToolTip = d.CurrentNote;
        DetailConductLabel.Text = d.ConductionName;
        DetailConduct.Text = d.ConductionText;
        DetailExtraLabel.Text = High ? "典型栅极电荷" : "工作结温";
        DetailExtra.Text = High ? $"{d.GateCharge} nC" : d.JunctionText;
        PackageCaption.Text = $"{d.Package} 示意图";
        Sketch.Source = PackageSketch.Draw(d);
        DataSheet.ToolTip = $"查看英飞凌 {d.Model} 原厂资料";
        DetailConduct.ToolTip = d.Family switch
        {
            PowerDevice.Sic => "栅源电压 18 V，结温 25 °C 下的最大导通电阻",
            PowerDevice.Si => "栅源电压 10 V，结温 25 °C 下的最大导通电阻",
            PowerDevice.Igbt => "栅射电压 15 V，额定集电极电流，结温 25 °C 下的典型值",
            _ => "各型号在原厂规定的栅极电流和结温 25 °C 下的最大导通电阻"
        };
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (CandidateGrid.SelectedItem is not PowerDevice d) return;
        Arm = Arm with { Applied = Arm.Applied == d.Model ? null : d.Model };
        Refresh();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        Arm = High ? Blank.High : Blank.Line;
        ShowArm();
    }

    private void Source_Click(object sender, RoutedEventArgs e)
    {
        if (CandidateGrid.SelectedItem is not PowerDevice d) return;
        try { Process.Start(new ProcessStartInfo(d.Source) { UseShellExecute = true }); }
        catch (Win32Exception ex) { MessageBox.Show(ex.Message, "无法打开原厂资料"); }
    }
}
