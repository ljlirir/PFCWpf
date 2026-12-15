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
            _dashboardView.ConditionsChanged += SyncConditions;
            foreach (var picker in SchemePickers) picker.SelectionChanged += SchemeChanged;
            _inductorView.ConditionsBar.EditConditions.Click += OverviewNavButton_Click;
            _capacitorView.ConditionsBar.EditConditions.Click += OverviewNavButton_Click;
            _deviceView.ConditionsBar.EditConditions.Click += OverviewNavButton_Click;
            _lossView.ConditionsBar.EditConditions.Click += OverviewNavButton_Click;
            ShowView(_dashboardView, OverviewNavButton);
        }

        private ComboBox[] SchemePickers => [_dashboardView.Scheme, _inductorView.Scheme, _capacitorView.Scheme, _deviceView.Scheme, _lossView.Scheme];
        private bool switchingScheme;

        private void SchemeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (switchingScheme || sender is not ComboBox { SelectedIndex: >= 0 } picker) return;
            switchingScheme = true;
            try
            {
                foreach (var other in SchemePickers) other.SelectedIndex = picker.SelectedIndex;
            }
            finally { switchingScheme = false; }
            SyncConditions(_dashboardView.Conditions);
        }

        private void SyncConditions(PfcConditions conditions)
        {
            // Let every page finish switching its own draft before recalculating the new scheme.
            if (switchingScheme || SchemePickers.Any(p => p.SelectedIndex != _dashboardView.Scheme.SelectedIndex)) return;
            _inductorView.SetConditions(conditions);
            _capacitorView.SetConditions(conditions);
            _deviceView.SetConditions(conditions);
            if (PageHost.Content == _lossView) RefreshLosses();
        }

        private void RefreshLosses()
        {
            var conditions = _dashboardView.Conditions;
            var losses = PowerLosses.Calculate(conditions, _deviceView.AppliedHigh, _deviceView.AppliedLine,
                _inductorView.ReadCore, _inductorView.ReadWinding, _capacitorView.ReadRipple);
            _lossView.Display(conditions, losses);
        }

        private void OverviewNavButton_Click(object sender, RoutedEventArgs e) => ShowView(_dashboardView, OverviewNavButton);

        private void InductorNavButton_Click(object sender, RoutedEventArgs e) => ShowView(_inductorView, InductorNavButton);

        private void CapacitorNavButton_Click(object sender, RoutedEventArgs e) => ShowView(_capacitorView, CapacitorNavButton);

        private void DeviceNavButton_Click(object sender, RoutedEventArgs e) => ShowView(_deviceView, DeviceNavButton);

        private void LossNavButton_Click(object sender, RoutedEventArgs e)
        {
            RefreshLosses();
            ShowView(_lossView, LossNavButton);
        }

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
