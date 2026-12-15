using Microsoft.Win32;
using System.IO;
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
            _dashboardView.ExportReportButton.Click += ExportReport_Click;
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

        private PowerLosses CalculateLosses(PfcConditions conditions) =>
            PowerLosses.Calculate(conditions, _deviceView.AppliedHigh, _deviceView.AppliedLine,
                _inductorView.ReadCore, _inductorView.ReadWinding, _capacitorView.ReadRipple);

        private void RefreshLosses()
        {
            var conditions = _dashboardView.Conditions;
            _lossView.Display(conditions, CalculateLosses(conditions));
        }

        // Read the active drafts on the UI thread. Export never depends on which tabs were visited.
        private DesignReport CaptureReport()
        {
            var conditions = _dashboardView.ReportConditions();
            int slot = _dashboardView.Scheme.SelectedIndex;
            if (slot < 0 || switchingScheme || SchemePickers.Any(p => p.SelectedIndex != slot))
                throw new InvalidOperationException("请等待方案切换完成后再导出。");
            return new((char)('A' + slot), DateTime.Now, conditions,
                _inductorView.ReportSections(), _capacitorView.ReportSections(),
                _deviceView.ReportArm(true), _deviceView.ReportArm(false), CalculateLosses(conditions));
        }

        private async void ExportReport_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var report = CaptureReport();
                Directory.CreateDirectory(DashboardView.Folder);
                var picker = new SaveFileDialog
                {
                    Title = "导出 PFC 设计报告", InitialDirectory = DashboardView.Folder,
                    FileName = $"PFC设计报告-方案{report.Scheme}-{report.Created:yyyyMMdd-HHmmss}.pdf",
                    Filter = "PDF 文档 (*.pdf)|*.pdf", DefaultExt = ".pdf", AddExtension = true, OverwritePrompt = true
                };
                if (picker.ShowDialog(this) != true) return;
                string path = picker.FileName;
                if (!string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("请使用 .pdf 扩展名保存报告。");
                _dashboardView.ExportReportButton.IsEnabled = false;
                await Task.Run(() => ReportPdf.Save(report, path));
                MessageBox.Show(this, $"方案 {report.Scheme} 的设计报告已导出至：\n{path}", "导出报告");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.GetBaseException().Message, "无法导出 PDF 报告", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { _dashboardView.ExportReportButton.IsEnabled = true; }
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
