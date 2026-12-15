using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PFCWpf
{
    public partial class DeviceView : UserControl
    {
        public DeviceView()
        {
            InitializeComponent();
            CandidateGrid.ItemsSource = new ObservableCollection<MosfetCandidate>
            {
                new("SIC-A", "650 V", "45 A", "40 mΩ", "52 nC", "TO-247-3"),
                new("SIC-B", "650 V", "60 A", "30 mΩ", "68 nC", "TO-247-3"),
                new("SIC-C", "750 V", "36 A", "55 mΩ", "41 nC", "TO-247-3")
            };
            CandidateGrid.SelectedIndex = 0;
        }

        private void OpenSchemeFolderButton_Click(object sender, RoutedEventArgs e)
        {
            SchemeFolderService.OpenSchemeFolder();
        }

        private void HighFrequencyArmButton_Click(object sender, RoutedEventArgs e)
        {
            SetBridgeArmMode(isHighFrequency: true);
        }

        private void LowFrequencyArmButton_Click(object sender, RoutedEventArgs e)
        {
            SetBridgeArmMode(isHighFrequency: false);
        }

        private void SetBridgeArmMode(bool isHighFrequency)
        {
            var accentBrush = (Brush)FindResource("AccentBrush");
            var inactiveBrush = new SolidColorBrush(Color.FromRgb(0x65, 0x75, 0x8A));

            HighFrequencyArmButton.Foreground = isHighFrequency ? accentBrush : inactiveBrush;
            HighFrequencyArmButton.FontWeight = isHighFrequency ? FontWeights.Bold : FontWeights.Normal;
            HighFrequencyArmButton.BorderBrush = accentBrush;
            HighFrequencyArmButton.BorderThickness = isHighFrequency ? new Thickness(0, 0, 0, 3) : new Thickness(0);

            LowFrequencyArmButton.Foreground = isHighFrequency ? inactiveBrush : accentBrush;
            LowFrequencyArmButton.FontWeight = isHighFrequency ? FontWeights.Normal : FontWeights.Bold;
            LowFrequencyArmButton.BorderBrush = accentBrush;
            LowFrequencyArmButton.BorderThickness = isHighFrequency ? new Thickness(0) : new Thickness(0, 0, 0, 3);

            CharacteristicLabel.Text = isHighFrequency ? "最大栅极电荷" : "参考结温";
            CharacteristicUnitText.Text = isHighFrequency ? "nC" : "°C";

            DeviceTypeComboBox.Items.Clear();
            var deviceTypes = isHighFrequency
                ? new[] { "SiC MOSFET", "GaN HEMT", "硅 MOSFET" }
                : new[] { "Si MOSFET", "IGBT" };

            foreach (var deviceType in deviceTypes)
            {
                DeviceTypeComboBox.Items.Add(new ComboBoxItem { Content = deviceType });
            }

            DeviceTypeComboBox.SelectedIndex = 0;
        }

        private sealed record MosfetCandidate(
            string Model,
            string Voltage,
            string Current,
            string OnResistance,
            string GateCharge,
            string Package);
    }
}
