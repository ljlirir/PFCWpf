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
    private sealed record Candidate(PowerDevice Part, PowerLosses.LegEstimate Loss, bool Applied)
    {
        public string LossText => PfcConditions.Value(Loss.Watts, "W", Loss.Watts is > 0 and < .01 ? "G3" : "F2");
        public string LossHint => Loss.Description;
        public string Label => $"{Part.Maker} · {Part.Model} · {Part.Package}";
    }
    private Candidate? Selected => CandidateGrid.SelectedItem as Candidate;
    internal static readonly Plan Blank = new(new(PowerDevice.Sic), new(PowerDevice.Si));
    internal Plan Design { get; private set; } = Blank;
    private bool updating;
    internal PowerDevice? AppliedHigh => Design.Find(Design.High.Applied);
    internal PowerDevice? AppliedLine => Design.Find(Design.Line.Applied);
    private bool High => Design.IsHigh;
    private DeviceArm Arm
    {
        get => High ? Design.High : Design.Line;
        set => Design = High ? Design with { High = value } : Design with { Line = value };
    }
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(82, 103, 132));
    private static readonly Brush Warning = new SolidColorBrush(Color.FromRgb(179, 71, 16));

    public DeviceView()//器件选择界面，包含高频桥臂和工频桥臂的器件筛选、预览和应用
    {
        InitializeComponent();
        HighFrequencyArmButton.Checked += (_, _) => SwitchArm(true);
        LowFrequencyArmButton.Checked += (_, _) => SwitchArm(false);
        DeviceTypeComboBox.SelectionChanged += (_, _) =>
        {
            if (updating || DeviceTypeComboBox.SelectedItem is not string family) return;
            bool switchUnits = (family == PowerDevice.Igbt) != (Arm.Family == PowerDevice.Igbt);
            Arm = Arm with { Family = family, Package = DeviceArm.AllPackages, Limit = switchUnits ? "" : Arm.Limit };
            ShowArm();
        };
        PackageBox.SelectionChanged += (_, _) => Refresh();
        foreach (var field in new[] { Voltage, Current, Limit, Characteristic, VoltageMargin, CurrentMargin })
            field.TextChanged += (_, _) => Refresh();
        BindUnit(Voltage, VoltageUnit, 1000m);
        BindUnit(Current, CurrentUnit, 0.001m);
        SortBox.SelectionChanged += (_, _) => Refresh(previewFirst: true);
        ShowArm();
    }

    private void BindUnit(TextBox field, ComboBox unit, decimal scale)//绑定器件参数输入框和单位选择框，scale为单位换算比例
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

    private void SwitchArm(bool high)//切换高频桥臂或工频桥臂的器件筛选界面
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

    internal void Apply(Plan plan, PfcConditions conditions)
    {
        supply = conditions;
        Design = plan;
        ShowArm();
    }

    internal void RefreshLanguage() => ShowArm();

    // Keep the original keys in SelectedItem and the scheme even when labels are translated.
    private void ShowArm()//显示高频桥臂或工频桥臂的器件筛选界面
    {
        updating = true;
        var a = Arm;
        HighFrequencyArmButton.IsChecked = High;
        LowFrequencyArmButton.IsChecked = !High;
        DeviceTypeComboBox.ItemsSource = High ? PowerDevice.HighTypes : PowerDevice.LineTypes;
        DeviceTypeComboBox.SelectedItem = a.Family;
        PackageBox.ItemsSource = Design.Packages(a.Family);
        (VoltageMargin.Text, CurrentMargin.Text) = (a.VoltageMargin, a.CurrentMargin);
        PackageBox.SelectedItem = a.Package;
        (VoltageUnit.SelectedIndex, CurrentUnit.SelectedIndex) = (a.VoltageUnit, a.CurrentUnit);
        (Voltage.Text, Current.Text, Limit.Text, Characteristic.Text) = (a.Voltage, a.Current, a.Limit, a.Characteristic);
        bool igbt = a.Family == PowerDevice.Igbt;
        LimitLabel.Text = igbt ? Ui.T("典型饱和压降上限", "Max. typ. VCE(sat)") : Ui.T("最大导通电阻", "Max. RDS(on)");
        LimitUnitText.Text = igbt ? "V" : "mΩ";
        CharacteristicLabel.Text = High ? Ui.T("典型栅极电荷上限", "Max. typ. Qg") : Ui.T("参考结温", "Reference Tj");
        CharacteristicUnitText.Text = High ? "nC" : "°C";
        ConductColumn.Header = igbt ? "VCE(sat)" : "RDS(on)";
        ExtraColumn.Header = High ? "Qg" : Ui.T("工作结温", "Tj range");
        ExtraColumn.Binding = High ? new Binding("Part.GateCharge") { StringFormat = "{0} nC" }
                                   : new Binding("Part.JunctionText");
        int order = Math.Max(0, SortBox.SelectedIndex);
        SortBox.ItemsSource = new[] { Ui.T("预计损耗 ↑", "Loss ↑"), igbt ? "VCE(sat) ↑" : "RDS(on) ↑",
            Ui.T("额定电流 ↓", "Current ↓"), Ui.T("额定耐压 ↓", "Voltage ↓"), Ui.T("型号 A–Z", "Model A–Z") };
        SortBox.SelectedIndex = order;
        TestConditions.SetResourceReference(TextBlock.TextProperty, High ? "Text.SortLossHF" : "Text.SortLossLF");
        LossTitle.ToolTip = High ? Ui.T("整条高频桥臂的导通与开关损耗之和。", "HF leg: conduction plus switching.") :
            Ui.T("整条工频桥臂的导通损耗。", "Line leg: conduction only.");
        updating = false;
        Refresh();
    }

    private void Refresh(bool previewFirst = false)//刷新器件筛选结果，previewFirst为true时优先显示预览器件
    {
        if (updating) return;
        var a = Arm with { Voltage = Voltage.Text, Current = Current.Text, VoltageUnit = VoltageUnit.SelectedIndex,
            CurrentUnit = CurrentUnit.SelectedIndex, Limit = Limit.Text, Characteristic = Characteristic.Text,
            VoltageMargin = VoltageMargin.Text, CurrentMargin = CurrentMargin.Text, Package = (string)PackageBox.SelectedItem };
        Candidate[] matches = [];
        string? error = null;
        DeviceFilter? filter = null;
        try
        {
            filter = a.Filter(High, supply);
            var candidates = Design.Parts.Where(d => filter.Accepts(a, d)).Select(d =>
                new Candidate(d, PowerLosses.EstimateLeg(supply, d, High, Ui.English), a.Applied == d.Model));
            var sorted = SortBox.SelectedIndex switch
            {
                1 => candidates.OrderBy(row => row.Part.Conduction),
                2 => candidates.OrderByDescending(row => row.Part.Amps),
                3 => candidates.OrderByDescending(row => row.Part.Volts),
                4 => candidates.OrderBy(row => row.Part.Model, StringComparer.OrdinalIgnoreCase),
                _ => candidates.OrderBy(row => row.Loss.Watts ?? double.PositiveInfinity)
            };
            matches = sorted.ThenBy(row => row.Part.Conduction).ThenBy(row => row.Part.Model, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        catch (ArgumentException ex) { error = ex.Message; }
        var preview = previewFirst ? matches.FirstOrDefault() :
            matches.FirstOrDefault(row => row.Part.Model == a.Preview) ?? matches.FirstOrDefault(row => row.Applied) ?? matches.FirstOrDefault();
        Arm = a with { Preview = preview?.Part.Model };
        updating = true;
        CandidateGrid.ItemsSource = matches;
        CandidateGrid.SelectedItem = preview;
        updating = false;
        if (preview != null) CandidateGrid.ScrollIntoView(preview);
        CandidateCount.Text = Ui.T($"共 {matches.Length} 款", $"{matches.Length} found");
        EmptyMessage.Text = matches.Length > 0 ? "" : error != null ? Ui.T("请修正筛选条件。", "Check the filter values.") : Ui.T("没有匹配的器件，请放宽筛选条件或重置。", "No matches. Adjust or reset the filters.");
        PreviewEmpty.Text = error != null ? Ui.T("请检查输入值", "Check values") : preview == null ? Ui.T("暂无匹配器件", "No matches") : "";
        bool excluded = a.Applied != null && !matches.Any(row => row.Applied);
        Hint.Foreground = error != null || excluded ? Warning : Muted;
        string rating = filter == null ? "" : Ui.T($"初筛 ≥ {filter.Volts:0.###} V  /  ≥ {filter.Amps:0.###} A", $"Min. {filter.Volts:0.###} V  /  {filter.Amps:0.###} A");
        string? note = excluded ? Ui.T($"{a.Applied} 需重选", $"Reselect {a.Applied}") : PendingRatings;
        Hint.Text = error ?? (filter is { Volts: 0, Amps: 0 } && note != null ? note : rating + (note == null ? "" : $"  ·  {note}"));
        Hint.ToolTip = Hint.Text + "\n" + (supply.Wave is { } wave ? Ui.T(
            $"按桥臂有效值 {wave.Rms:F2} A 加裕量初筛。峰值 {wave.Peak:F2} A 需另核脉冲额定值与温升。",
            $"Screen on {wave.Rms:F2} A RMS plus margin. Check {wave.Peak:F2} A peak and thermal ratings separately.") : Ui.T("母线电压、输入电流有效值分别乘以 (1 + 裕量%)，与手动下限取较大值。裕量留空按 0% 计算。\n电流仅作初筛，未计开关纹波和温度降额。",
            "Use the greater of the manual minimum and bus voltage or input RMS × (1 + margin%). Blank = 0%.\nCurrent screening excludes ripple and thermal derating."));
        VoltageMargin.ToolTip = CurrentMargin.ToolTip = Hint.ToolTip;
        ShowPreview();
    }

    private void CandidateChanged(object sender, SelectionChangedEventArgs e)//预览器件选择改变时更新预览器件的参数和示意图
    {
        if (updating) return;
        Arm = Arm with { Preview = Selected?.Part.Model };
        ShowPreview();
    }

    private void DisplayApplied(TextBlock label, DeviceArm arm, bool high)
    {
        var model = arm.Applied;
        var device = Design.Find(model);
        bool invalid;
        try { invalid = device != null && !arm.Filter(high, supply).Accepts(arm, device); }
        catch (ArgumentException) { invalid = true; }
        label.Text = model == null ? Ui.T("未应用", "None") : invalid ? Ui.T($"{model} · 需重选", $"{model} · Reselect") : model;//若已应用器件无效则显示“需重选”，否则显示型号
        label.Foreground = model == null ? Muted : invalid ? Warning : Brushes.SeaGreen;
        label.ToolTip = label.Text;
    }

    private void ShowPreview()//显示预览器件的参数和示意图
    {
        var d = Selected?.Part;
        DisplayApplied(HighApplied, Design.High, true);
        DisplayApplied(LineApplied, Design.Line, false);
        PreviewPanel.Visibility = d == null ? Visibility.Collapsed : Visibility.Visible;
        DataSheet.Visibility = d is { Custom: false } ? Visibility.Visible : Visibility.Collapsed;
        EditPart.Visibility = d is { Custom: true } ? Visibility.Visible : Visibility.Collapsed;
        ApplyButton.IsEnabled = d != null;
        ApplyButton.Content = d != null && d.Model == Arm.Applied ? Ui.T("取消应用", "Remove device") : Ui.T("应用所选器件", "Apply device");//若预览器件已应用则显示“取消应用”，否则显示“应用所选器件”
        if (d == null)
        {
            if (CandidateGrid.Items.Count > 0) PreviewEmpty.Text = Ui.T("请在下方选择器件", "Select a device below");
            return;
        }
        PreviewEmpty.Text = "";
        PreviewModel.Text = d.Model;
        DetailType.Text = $"{d.Maker}  ·  {Ui.DeviceLabel(d.Family)}";
        DetailType.ToolTip = Selected!.Label;
        DetailVoltage.Text = $"{d.Volts} V";
        DetailCurrent.Text = $"{d.Amps} A";
        CurrentDescription.Text = d.CurrentNote == null ? Ui.T("连续电流", "DC current") : Ui.T("连续电流 · 表 2", "DC (Table 2)");
        CurrentDescription.ToolTip = DetailCurrent.ToolTip = d.CurrentNote;
        DetailConductLabel.Text = (string)ConductColumn.Header;
        DetailConduct.Text = d.ConductionText;
        DetailExtraLabel.Text = High ? Ui.T("典型栅极电荷", "Typ. Qg") : Ui.T("工作结温", "Tj range");
        DetailExtra.Text = High ? $"{d.GateCharge} nC" : d.JunctionText;
        PackageCaption.Text = d.Custom ? Ui.T("通用示意图", "Illustration") : Ui.T($"{d.Package} 示意图", $"{d.Package} outline");
        Sketch.Source = PackageSketch.Draw(d);
        if (d.Custom)
        {
            DetailConduct.ToolTip = Ui.T("使用当前方案中录入的参数。", "Uses the ratings entered in this design.");
            return;
        }
        DataSheet.ToolTip = Ui.T($"查看英飞凌 {d.Model} 原厂资料", $"View Infineon {d.Model} datasheet");
        DetailConduct.ToolTip = d.Family switch
        {
            PowerDevice.Sic => Ui.T("栅源电压 18 V，结温 25 °C 下的最大导通电阻", "Maximum RDS(on) at VGS = 18 V and Tj = 25 °C"),
            PowerDevice.Si => Ui.T("栅源电压 10 V，结温 25 °C 下的最大导通电阻", "Maximum RDS(on) at VGS = 10 V and Tj = 25 °C"),
            PowerDevice.Igbt => Ui.T("栅射电压 15 V，额定集电极电流，结温 25 °C 下的典型值", "Typical value at VGE = 15 V, rated IC and Tj = 25 °C"),
            _ => Ui.T("各型号在原厂规定的栅极电流和结温 25 °C 下的最大导通电阻", "Maximum on-resistance at the specified gate current and Tj = 25 °C")
        };
    }

    private void NewPart_Click(object sender, RoutedEventArgs e) => OpenEditor(null);
    private void EditPart_Click(object sender, RoutedEventArgs e) => OpenEditor(Selected?.Part);

    private void OpenEditor(PowerDevice? part)//打开器件编辑界面，若 part 不为空则编辑该器件，否则新建器件
    {
        var editor = new DeviceEditor(Design, part) { Owner = Window.GetWindow(this) };
        if (editor.ShowDialog() != true || editor.Edited is not { } edited) return;
        Apply(editor.Updated, supply);
        if (Selected?.Part.Model != edited.Model)
        {
            Hint.Foreground = Warning;
            Hint.Text = Ui.T($"{edited.Model} 已加入方案，未通过当前筛选。", $"{edited.Model} added to design, outside current filters.");
            Hint.ToolTip = $"{Hint.Text}\n{Hint.ToolTip}";
        }
    }

    private void Apply_Click(object sender, RoutedEventArgs e)//应用或取消应用预览器件
    {
        if (Selected?.Part is not PowerDevice d) return;
        Arm = Arm with { Applied = Arm.Applied == d.Model ? null : d.Model };//若预览器件已应用则取消应用，否则应用该器件
        Refresh();
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        Arm = High ? Blank.High : Blank.Line;
        ShowArm();
    }

    private void Source_Click(object sender, RoutedEventArgs e)//打开原厂资料，若预览器件为自定义器件则不显示该按钮
    {
        if (Selected?.Part is not { Custom: false } d) return;
        try { Process.Start(new ProcessStartInfo(d.Source) { UseShellExecute = true }); }
        catch (Win32Exception ex) { MessageBox.Show(ex.Message, Ui.T("无法打开原厂资料", "Cannot open datasheet")); }//若无法打开原厂资料则显示错误提示
    }
}
