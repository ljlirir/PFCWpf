using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PFCWpf
{
    public partial class DashboardView : UserControl
    {
        public DashboardView()
        {
            InitializeComponent();
        }

        private void OpenSchemeFolderButton_Click(object sender, RoutedEventArgs e)
        {
            SchemeFolderService.OpenSchemeFolder();
        }

        private void ResetParametersButton_Click(object sender, RoutedEventArgs e)
        {
            OutputPowerTextBox.Text = "0";
            InputVoltageTextBox.Text = "0";
            GridFrequencyTextBox.Text = "0";
            OutputVoltageTextBox.Text = "0";
            SwitchingFrequencyTextBox.Text = "0";
            EfficiencyTextBox.Text = "0";
            PowerFactorTextBox.Text = "0";

            OutputPowerUnitComboBox.SelectedIndex = 0;
            InputVoltageUnitComboBox.SelectedIndex = 0;
            GridFrequencyUnitComboBox.SelectedIndex = 0;
            OutputVoltageUnitComboBox.SelectedIndex = 0;
            SwitchingFrequencyUnitComboBox.SelectedIndex = 0;
            EfficiencyUnitComboBox.SelectedIndex = 0;
            OperatingModeComboBox.SelectedIndex = 0;
            ResetCalculationResults();
        }

        private void CalculateButton_Click(object sender, RoutedEventArgs e)
        {
            ResetCalculationResults();

            if (!TryReadPositiveValue(OutputPowerTextBox, "额定输出功率", out var outputPower)
                || !TryReadPositiveValue(InputVoltageTextBox, "输入电压", out var inputVoltage)
                || !TryReadPositiveValue(OutputVoltageTextBox, "输出电压", out var outputVoltage)
                || !TryReadPositiveValue(EfficiencyTextBox, "目标效率", out var efficiency)
                || !TryReadPositiveValue(PowerFactorTextBox, "目标功率因数", out var powerFactor))
            {
                return;
            }

            var outputPowerWatts = outputPower * (OutputPowerUnitComboBox.SelectedIndex == 0 ? 1000d : 1d);
            var inputVoltageVolts = inputVoltage * (InputVoltageUnitComboBox.SelectedIndex == 0 ? 1d : 1000d);
            var outputVoltageVolts = outputVoltage * (OutputVoltageUnitComboBox.SelectedIndex == 0 ? 1d : 1000d);
            efficiency = EfficiencyUnitComboBox.SelectedIndex == 0 ? efficiency / 100d : efficiency;

            if (efficiency > 1d)
            {
                ShowValidationError("目标效率必须大于 0 且不超过 100%。");
                EfficiencyTextBox.Focus();
                return;
            }

            if (powerFactor > 1d)
            {
                ShowValidationError("目标功率因数必须大于 0 且不超过 1。");
                PowerFactorTextBox.Focus();
                return;
            }

            var inputPowerWatts = outputPowerWatts / efficiency;
            // Assume single-phase input: P = V_rms * I_rms * power factor.
            var inputCurrentRms = inputPowerWatts / (inputVoltageVolts * powerFactor);
            var outputCurrent = outputPowerWatts / outputVoltageVolts;
            var totalLossWatts = inputPowerWatts - outputPowerWatts;

            if (!double.IsFinite(inputPowerWatts)
                || !double.IsFinite(inputCurrentRms)
                || !double.IsFinite(outputCurrent)
                || !double.IsFinite(totalLossWatts))
            {
                ShowValidationError("参数数值超出可计算范围，请检查输入。");
                return;
            }

            InputPowerResultText.Text = (inputPowerWatts / 1000d).ToString("F2", CultureInfo.CurrentCulture);
            InputCurrentResultText.Text = inputCurrentRms.ToString("F2", CultureInfo.CurrentCulture);
            OutputCurrentResultText.Text = outputCurrent.ToString("F2", CultureInfo.CurrentCulture);
            LossResultText.Text = totalLossWatts.ToString("F2", CultureInfo.CurrentCulture);
            CalculationStatusIcon.Text = "✓";
            CalculationStatusIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x0A, 0xAF, 0x63));
            CalculationStatusText.Text = "已计算";
            CalculationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x0A, 0xAF, 0x63));
        }

        private static bool TryReadPositiveValue(TextBox textBox, string parameterName, out double value)
        {
            if (double.TryParse(textBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
                && double.IsFinite(value)
                && value > 0d)
            {
                return true;
            }

            ShowValidationError($"请输入大于 0 的有效{parameterName}。");
            textBox.Focus();
            return false;
        }

        private static void ShowValidationError(string message)
        {
            MessageBox.Show(message, "参数无效", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void ResetCalculationResults()
        {
            InputPowerResultText.Text = "—";
            InputCurrentResultText.Text = "—";
            OutputCurrentResultText.Text = "—";
            LossResultText.Text = "—";
            CalculationStatusIcon.Text = "○";
            CalculationStatusIcon.Foreground = new SolidColorBrush(Color.FromRgb(0x71, 0x81, 0x99));
            CalculationStatusText.Text = "未计算";
            CalculationStatusText.Foreground = new SolidColorBrush(Color.FromRgb(0x71, 0x81, 0x99));
        }
    }
}
