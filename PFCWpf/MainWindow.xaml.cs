using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PFCWpf
{
    public partial class MainWindow : Window
    {
        private readonly DashboardView _dashboardView = new();
        private readonly InductorView _inductorView = new();
        private readonly CapacitorView _capacitorView = new();
        private readonly DeviceView _deviceView = new();
        private readonly LossView _lossView = new();
        private readonly CompareView _compareView = new();
        private readonly SettingsView _settingsView = new();

        public MainWindow()
        {
            InitializeComponent();
            ShowView(_dashboardView, OverviewNavButton);
        }

        private void OverviewNavButton_Click(object sender, RoutedEventArgs e) => ShowView(_dashboardView, OverviewNavButton);

        private void InductorNavButton_Click(object sender, RoutedEventArgs e) => ShowView(_inductorView, InductorNavButton);

        private void CapacitorNavButton_Click(object sender, RoutedEventArgs e) => ShowView(_capacitorView, CapacitorNavButton);

        private void DeviceNavButton_Click(object sender, RoutedEventArgs e) => ShowView(_deviceView, DeviceNavButton);

        private void LossNavButton_Click(object sender, RoutedEventArgs e) => ShowView(_lossView, LossNavButton);

        private void CompareNavButton_Click(object sender, RoutedEventArgs e) => ShowView(_compareView, CompareNavButton);

        private void SettingsNavButton_Click(object sender, RoutedEventArgs e) => ShowView(_settingsView, SettingsNavButton);

        private void ShowView(UserControl view, Button activeButton)
        {
            PageHost.Content = view;
            SetActiveNavigation(activeButton);
        }

        private void SetActiveNavigation(Button activeButton)
        {
            foreach (var button in new[]
            {
                OverviewNavButton,
                InductorNavButton,
                CapacitorNavButton,
                DeviceNavButton,
                LossNavButton,
                CompareNavButton,
                SettingsNavButton
            })
            {
                var isActive = button == activeButton;
                button.Background = isActive ? new SolidColorBrush(Color.FromRgb(23, 100, 232)) : Brushes.Transparent;
                button.Foreground = isActive ? Brushes.White : new SolidColorBrush(Color.FromRgb(226, 236, 248));
                button.FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }
    }
}