using Microsoft.Win32;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PFCWpf;

public partial class DashboardView : UserControl
{
    private sealed record Inputs(string Power = "", string Input = "", string Grid = "", string Output = "",
        string Switching = "", string Efficiency = "", string Factor = "", int Mode = 0, int PowerUnit = 0,
        int InputUnit = 0, int GridUnit = 0, int OutputUnit = 0, int SwitchingUnit = 0, int EfficiencyUnit = 0);
    private readonly Inputs[] drafts = [new(), new(), new()];
    private int slot;
    private bool updating;
    internal PfcConditions Conditions { get; private set; } = PfcConditions.Empty;
    internal event Action<PfcConditions>? ConditionsChanged;
    private static readonly Brush Ready = new SolidColorBrush(Color.FromRgb(10, 161, 91));
    private static readonly Brush Pending = new SolidColorBrush(Color.FromRgb(113, 129, 153));
    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PFC Design");
    private string FileName => Path.Combine(Folder, $"Dashboard-{(char)('A' + slot)}.json");

    public DashboardView()
    {
        InitializeComponent();
        foreach (var field in new[] { OutputPowerTextBox, InputVoltageTextBox, GridFrequencyTextBox, OutputVoltageTextBox,
                     SwitchingFrequencyTextBox, EfficiencyTextBox, PowerFactorTextBox })
            field.TextChanged += (_, _) => Recalculate();
        foreach (var choice in new[] { OperatingModeComboBox, OutputPowerUnitComboBox, InputVoltageUnitComboBox,
                     GridFrequencyUnitComboBox, OutputVoltageUnitComboBox, SwitchingFrequencyUnitComboBox, EfficiencyUnitComboBox })
            choice.SelectionChanged += (_, _) => Recalculate();
        Scheme.SelectionChanged += (_, _) =>
        {
            if (Scheme.SelectedIndex < 0) return;
            drafts[slot] = Capture();
            slot = Scheme.SelectedIndex;
            Apply(drafts[slot]);
        };
        Restore.Visibility = File.Exists(FileName) ? Visibility.Visible : Visibility.Collapsed;
    }

    private Inputs Capture() => new(OutputPowerTextBox.Text, InputVoltageTextBox.Text, GridFrequencyTextBox.Text,
        OutputVoltageTextBox.Text, SwitchingFrequencyTextBox.Text, EfficiencyTextBox.Text, PowerFactorTextBox.Text,
        OperatingModeComboBox.SelectedIndex, OutputPowerUnitComboBox.SelectedIndex, InputVoltageUnitComboBox.SelectedIndex,
        GridFrequencyUnitComboBox.SelectedIndex, OutputVoltageUnitComboBox.SelectedIndex, SwitchingFrequencyUnitComboBox.SelectedIndex,
        EfficiencyUnitComboBox.SelectedIndex);

    private void Apply(Inputs d)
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
        Restore.Visibility = File.Exists(FileName) ? Visibility.Visible : Visibility.Collapsed;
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
            issue ??= $"请检查{name}的数值和单位。";
            return null;
        }
        static double Scale(int unit, double first, double second) =>
            unit switch { 0 => first, 1 => second, _ => double.NaN };

        var c = new PfcConditions(
            Input: Read(d.Input, "输入电压", Scale(d.InputUnit, 1, 1000), 1, 10000),
            Output: Read(d.Output, "输出电压", Scale(d.OutputUnit, 1, 1000), 1, 20000),
            Hz: Read(d.Grid, "电网频率", Scale(d.GridUnit, 1, 1000), 1, 1000),
            KHz: Read(d.Switching, "开关频率", Scale(d.SwitchingUnit, 1, .001), .01, 1e5),
            Watts: Read(d.Power, "额定输出功率", Scale(d.PowerUnit, 1000, 1), .01, 1e8),
            Efficiency: Read(d.Efficiency, "目标效率", Scale(d.EfficiencyUnit, .01, 1), 0, 1),
            PowerFactor: Read(d.Factor, "目标功率因数", 1, 0, 1),
            Mode: d.Mode switch { 0 => "CCM", 1 => "DCM", 2 => "CRM", _ => "" });
        if (c.Mode == "") issue ??= "请选择工作模式。";
        if (c.Input.HasValue && c.Output.HasValue) issue ??= c.VoltageError;
        if (c.Watts.HasValue && c.Efficiency.HasValue && (c.InputWatts == null ||
            (c.Input.HasValue && c.PowerFactor.HasValue && c.InputRms == null)))
            issue ??= "功率或电流超出计算范围，请检查总览参数。";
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
        LossResultText.Text = Result(next.LossWatts);
        bool ready = next.ConditionError == null;
        CalculationStatusIcon.Text = error != null ? "!" : ready ? "✓" : "○";
        CalculationStatusText.Text = error != null ? "请检查参数" : ready ? $"工况已同步 · {next.Mode}" : "工况待填写";
        CalculationStatusText.ToolTip = error ?? next.ConditionError ??
            "工况已同步至电感、电容和器件页。补充额定输出功率、效率和功率因数后可显示全部结果。";
        CalculationStatusIcon.Foreground = CalculationStatusText.Foreground = error != null ? Brushes.DarkOrange : ready ? Ready : Pending;
        if (next != Conditions)
        {
            Conditions = next;
            ConditionsChanged?.Invoke(next);
        }
        if (validate && (error ?? next.ConditionError) is string message)
            MessageBox.Show(message, "请检查总览参数", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void CalculateButton_Click(object sender, RoutedEventArgs e) => Recalculate(true);
    private void ResetParametersButton_Click(object sender, RoutedEventArgs e) => Apply(new());
    private void OpenSchemeFolderButton_Click(object sender, RoutedEventArgs e) => SchemeFolderService.OpenSchemeFolder();
    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var data = JsonSerializer.Deserialize<Inputs>(File.ReadAllText(FileName)) ?? throw new JsonException("方案为空。");
            CheckedOverview(data);
            var current = Capture();
            if (current != new Inputs() && current != data && MessageBox.Show("载入将替换本方案的总览参数，并更新三个设计页面的工况。是否继续？",
                "载入设计总览", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            Apply(data);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        { MessageBox.Show(ex.Message, "无法载入设计总览"); }
    }

    private void Save_Click(object sender, RoutedEventArgs e) => WriteOverview(false);
    private void Export_Click(object sender, RoutedEventArgs e) => WriteOverview(true);
    private void WriteOverview(bool export)
    {
        try
        {
            var data = Capture();
            var c = CheckedOverview(data);
            Directory.CreateDirectory(Folder);
            if (!export)
            {
                File.WriteAllText(FileName, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }), Encoding.UTF8);
                Restore.Visibility = Visibility.Visible;
                MessageBox.Show($"已保存总览参数至 {FileName}", "保存方案");
                return;
            }
            var name = $"设计总览-方案{(char)('A' + slot)}";
            var picker = new SaveFileDialog { InitialDirectory = Folder, FileName = name + ".txt", Filter = "文本报告|*.txt" };
            if (picker.ShowDialog() != true) return;
            var report = new StringBuilder().AppendLine($"{name} · {c.Mode}")
                .AppendLine(c.Summary)
                .AppendLine($"额定输出功率 {PfcConditions.Value(c.Watts, "W")}，效率 {PfcConditions.Value(c.Efficiency * 100, "%")}，功率因数 {c.PowerFactor?.ToString("G8") ?? "—"}")
                .AppendLine($"输入功率 {PfcConditions.Value(c.InputWatts, "W", "F2")}，输入电流有效值 {PfcConditions.Value(c.InputRms, "A", "F2")}")
                .AppendLine($"输出电流 {PfcConditions.Value(c.OutputAmps, "A", "F2")}，预计总损耗 {PfcConditions.Value(c.LossWatts, "W", "F2")}");
            File.WriteAllText(picker.FileName, report.ToString(), Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { MessageBox.Show(ex.Message, "设计总览", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
}
