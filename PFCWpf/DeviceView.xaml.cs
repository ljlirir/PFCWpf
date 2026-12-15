using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;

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

        private sealed record MosfetCandidate(
            string Model,
            string Voltage,
            string Current,
            string OnResistance,
            string GateCharge,
            string Package);
    }
}
