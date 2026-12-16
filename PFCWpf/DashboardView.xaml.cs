using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PFCWpf;

public partial class DashboardView : UserControl
{
    internal sealed record Inputs(string Power = "", string Input = "", string Grid = "", string Output = "",
        string Switching = "", string Efficiency = "", string Factor = "", int Mode = 0, int PowerUnit = 0,
        int InputUnit = 0, int GridUnit = 0, int OutputUnit = 0, int SwitchingUnit = 0, int EfficiencyUnit = 0);
    internal Inputs Defaults { get; set; } = new();
    internal void RefreshLanguage() => Recalculate();
    private bool updating;
    internal PfcConditions Conditions { get; private set; } = PfcConditions.Empty;
    internal event Action<PfcConditions>? ConditionsChanged;
    private static readonly Brush Ready = new SolidColorBrush(Color.FromRgb(10, 161, 91));
    private static readonly Brush Pending = new SolidColorBrush(Color.FromRgb(113, 129, 153));
    public DashboardView()
    {
        InitializeComponent();
        foreach (var field in new[] { OutputPowerTextBox, InputVoltageTextBox, GridFrequencyTextBox, OutputVoltageTextBox,
                     SwitchingFrequencyTextBox, EfficiencyTextBox, PowerFactorTextBox })
            field.TextChanged += (_, _) => Recalculate();
        foreach (var choice in new[] { OperatingModeComboBox, OutputPowerUnitComboBox, InputVoltageUnitComboBox,
                     GridFrequencyUnitComboBox, OutputVoltageUnitComboBox, SwitchingFrequencyUnitComboBox, EfficiencyUnitComboBox })
            choice.SelectionChanged += (_, _) => Recalculate();
    }

    internal void ShowProgress(ModuleProgress inductor, ModuleProgress capacitor, ModuleProgress devices, PowerLosses result)
    {
        var losses = ModuleProgress.FromLosses(result, Conditions.LossWatts);
        Ui.ShowLossTotal(result, LossResultTitle, LossResultText, LossResultUnit);
        LossMetric.ToolTip = Ui.LossCoverage(result) + (Conditions.LossWatts is double budget
            ? Ui.T($"\n目标效率对应的损耗预算：{budget:F2} W", $"\nLoss budget at target efficiency: {budget:F2} W") : "");
        InductorProgress.DataContext = inductor;
        CapacitorProgress.DataContext = capacitor;
        DeviceProgress.DataContext = devices;
        LossProgress.DataContext = losses;
        var modules = new[] { inductor, capacitor, devices, losses };
        int done = modules.Count(module => module.Complete);
        CompletionText.Text = Ui.T($"已完成 {done} / {modules.Length} 个模块", $"{done} / {modules.Length} complete");
        CompletionText.Foreground = done == modules.Length ? Ready : (Brush)FindResource("AccentBrush");
    }

    internal Inputs Capture() => new(OutputPowerTextBox.Text, InputVoltageTextBox.Text, GridFrequencyTextBox.Text,
        OutputVoltageTextBox.Text, SwitchingFrequencyTextBox.Text, EfficiencyTextBox.Text, PowerFactorTextBox.Text,
        OperatingModeComboBox.SelectedIndex, OutputPowerUnitComboBox.SelectedIndex, InputVoltageUnitComboBox.SelectedIndex,
        GridFrequencyUnitComboBox.SelectedIndex, OutputVoltageUnitComboBox.SelectedIndex, SwitchingFrequencyUnitComboBox.SelectedIndex,
        EfficiencyUnitComboBox.SelectedIndex);

    internal void Apply(Inputs d)
    {
        updating = true;
        OperatingModeComboBox.SelectedIndex = d.Mode;
        (OutputPowerUnitComboBox.SelectedIndex, InputVoltageUnitComboBox.SelectedIndex, GridFrequencyUnitComboBox.SelectedIndex,
            OutputVoltageUnitComboBox.SelectedIndex, SwitchingFrequencyUnitComboBox.SelectedIndex, EfficiencyUnitComboBox.SelectedIndex) =
            (d.PowerUnit, d.InputUnit, d.GridUnit, d.OutputUnit, d.SwitchingUnit, d.EfficiencyUnit);
        (OutputPowerTextBox.Text, InputVoltageTextBox.Text, GridFrequencyTextBox.Text, OutputVoltageTextBox.Text,
            SwitchingFrequencyTextBox.Text, EfficiencyTextBox.Text, PowerFactorTextBox.Text) =
            (d.Power, d.Input, d.Grid, d.Output, d.Switching, d.Efficiency, d.Factor);
        updating = false;
        Recalculate();
    }

    private static PfcConditions ReadConditions(Inputs d, out string? error)
    {
        string? issue = null;
        double? Read(string text, string name, double scale, double min, double max)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double value) ||
                double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                double converted = value * scale;
                if (converted > 0 && converted >= min && converted <= max) return converted;
            }
            issue ??= Ui.T($"请检查{name}的数值和单位。", $"Check the value and unit for {name}.");
            return null;
        }
        static double Scale(int unit, double first, double second) =>
            unit switch { 0 => first, 1 => second, _ => double.NaN };

        var c = new PfcConditions(
            Input: Read(d.Input, Ui.T("输入电压", "input voltage"), Scale(d.InputUnit, 1, 1000), 1, 10000),
            Output: Read(d.Output, Ui.T("输出电压", "output voltage"), Scale(d.OutputUnit, 1, 1000), 1, 20000),
            Hz: Read(d.Grid, Ui.T("电网频率", "line frequency"), Scale(d.GridUnit, 1, 1000), 1, 1000),
            KHz: Read(d.Switching, Ui.T("开关频率", "switching frequency"), Scale(d.SwitchingUnit, 1, .001), .01, 1e5),
            Watts: Read(d.Power, Ui.T("额定输出功率", "rated output power"), Scale(d.PowerUnit, 1000, 1), .01, 1e8),
            Efficiency: Read(d.Efficiency, Ui.T("目标效率", "target efficiency"), Scale(d.EfficiencyUnit, .01, 1), 0, 1),
            PowerFactor: Read(d.Factor, Ui.T("目标功率因数", "power factor"), 1, 0, 1),
            Mode: d.Mode switch { 0 => "CCM", 1 => "DCM", 2 => "CRM", _ => "" });
        if (c.Mode == "") issue ??= Ui.T("请选择工作模式。", "Select an operating mode.");
        if (c.Input.HasValue && c.Output.HasValue) issue ??= c.VoltageError;
        if (c.Watts.HasValue && c.Efficiency.HasValue && (c.InputWatts == null ||
            (c.Input.HasValue && c.PowerFactor.HasValue && c.InputRms == null)))
            issue ??= Ui.T("功率或电流超出计算范围，请检查总览参数。", "Power or current is out of range. Check the inputs.");
        error = issue;
        return c;
    }

    private static PfcConditions CheckedOverview(Inputs d)
    {
        var c = ReadConditions(d, out var error);
        if ((error ?? c.ConditionError) is string message) throw new ArgumentException(message);
        return c;
    }

    private void Recalculate(bool validate = false)
    {
        if (updating) return;
        var next = ReadConditions(Capture(), out var error);
        static string Result(double? value) => value?.ToString("F2") ?? "—";
        InputPowerResultText.Text = Result(next.InputWatts / 1000);
        InputCurrentResultText.Text = Result(next.InputRms);
        OutputCurrentResultText.Text = Result(next.OutputAmps);
        bool ready = next.ConditionError == null;
        CalculationStatusIcon.Text = error != null ? "!" : ready ? "✓" : "○";
        CalculationStatusText.Text = error != null ? Ui.T("请检查参数", "Check inputs") : ready ? Ui.T($"工况已同步 · {next.Mode}", $"Synced · {next.Mode}") : Ui.T("工况待填写", "Awaiting inputs");
        CalculationStatusText.ToolTip = error ?? next.ConditionError ??
            Ui.T("工况已同步至电感、电容和器件页。损耗随电感、电容和已应用的器件参数更新。", "Operating point synced. Losses update with the inductor, capacitor and applied devices.");
        CalculationStatusIcon.Foreground = CalculationStatusText.Foreground = error != null ? Brushes.DarkOrange : ready ? Ready : Pending;
        if (next != Conditions)
        {
            Conditions = next;
            ConditionsChanged?.Invoke(next);
        }
        if (validate && (error ?? next.ConditionError) is string message)
            MessageBox.Show(message, Ui.T("请检查总览参数", "Check inputs"), MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void CalculateButton_Click(object sender, RoutedEventArgs e) => Recalculate(true);
    private void ResetParametersButton_Click(object sender, RoutedEventArgs e) => Apply(Defaults);

    internal PfcConditions ReportConditions() => CheckedOverview(Capture());
}
