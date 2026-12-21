using Microsoft.Win32;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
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
        private readonly SettingsView _settingsView;
        private readonly SettingsStore settingsStore;
        private StartPage currentPage;
        private UserSettings Preferences => _settingsView.Saved;

        public MainWindow() : this(new SettingsStore()) { }

        internal MainWindow(SettingsStore store)
        {
            settingsStore = store;
            _settingsView = new SettingsView(store);
            InitializeComponent();
            _settingsView.SavedSettings += ApplyPreferences;
            _settingsView.UpdateAvailable += () =>
            {
                if (currentPage != StartPage.Settings) UpdateDot.Visibility = Visibility.Visible;
            };
            _dashboardView.ConditionsChanged += SyncConditions;
            _inductorView.OperatingChanged += SyncOperatingPoint;
            _dashboardView.ExportReportButton.Click += ExportReport_Click;
            _dashboardView.InductorProgress.Click += (_, _) => OpenModule(StartPage.Inductor, _dashboardView.InductorProgress,
                _inductorView.RippleTab, _inductorView.CoreTab, _inductorView.WireTab);
            _dashboardView.CapacitorProgress.Click += (_, _) => OpenModule(StartPage.Capacitor, _dashboardView.CapacitorProgress,
                _capacitorView.CapacityTab, _capacitorView.RippleTab, _capacitorView.SelectionTab);
            _dashboardView.DeviceProgress.Click += (_, _) => OpenModule(StartPage.Device, _dashboardView.DeviceProgress,
                _deviceView.HighFrequencyArmButton, _deviceView.LowFrequencyArmButton);
            _dashboardView.LossProgress.Click += LossNavButton_Click;
            savedScheme = CaptureScheme();
            ApplyPreferences(Preferences);
            _inductorView.ConditionsBar.EditConditions.Click += OverviewNavButton_Click;
            _capacitorView.ConditionsBar.EditConditions.Click += OverviewNavButton_Click;
            _deviceView.ConditionsBar.EditConditions.Click += OverviewNavButton_Click;
            _lossView.ConditionsBar.EditConditions.Click += OverviewNavButton_Click;
            Navigate(Preferences.ResumePage ? store.LastPage() : StartPage.Overview);
            if (Preferences.CheckUpdates) ContentRendered += CheckAtStartup;
        }

        private async void CheckAtStartup(object? sender, EventArgs e)
        {
            ContentRendered -= CheckAtStartup;
            if (Preferences.CheckUpdates) await _settingsView.CheckUpdatesAsync();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (e.Cancel || !CaptureScheme().HasChangesSince(savedScheme)) return;

            var answer = MessageBox.Show(this,
                Ui.T($"“{SchemeName}”有未保存的修改。退出前是否保存？", $"Save changes to “{SchemeName}” before exiting?"),
                Ui.T("退出软件", "Exit application"), MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question, MessageBoxResult.Cancel);
            e.Cancel = answer switch
            {
                MessageBoxResult.Yes => !SaveScheme(),
                MessageBoxResult.No => false,
                _ => true
            };
        }

        protected override void OnClosed(EventArgs e)
        {
            if (Preferences.ResumePage) settingsStore.Remember(currentPage);
            base.OnClosed(e);
        }

        private void ApplyPreferences(UserSettings settings)
        {
            bool pristine = schemePath == null && !CaptureScheme().HasChangesSince(savedScheme);
            bool languageChanged = Ui.English != settings.English;
            Ui.SetLanguage(settings.English);
            _dashboardView.Defaults = settings.OverviewDefaults;
            _inductorView.Defaults = settings.InductorDefaults;
            _capacitorView.Defaults = settings.CapacitorDefaults;
            if (pristine)
            {
                _dashboardView.Apply(_dashboardView.Defaults);
                _inductorView.Apply(_inductorView.Defaults);
                _capacitorView.Apply(_capacitorView.Defaults);
                savedScheme = CaptureScheme();
            }
            if (languageChanged)
            {
                _dashboardView.RefreshLanguage();
                _inductorView.RefreshLanguage();
                _deviceView.RefreshLanguage();
                SyncConditions(_dashboardView.Conditions);
            }
            _settingsView.ShowUpdateState();
        }

        private string? schemePath;
        private string SchemeName => schemePath == null ? Ui.T("未命名方案", "Untitled") : Path.GetFileNameWithoutExtension(schemePath);
        private DesignScheme savedScheme;
        private bool openingScheme;

        private DesignScheme CaptureScheme() => new(DesignScheme.CurrentVersion, _dashboardView.Capture(),
            _inductorView.Capture(), _capacitorView.Capture(), _deviceView.Design);

        private void SetCurrentFile(string path)
        {
            savedScheme = CaptureScheme();
            schemePath = path;
            foreach (var label in new[] { _dashboardView.Scheme, _inductorView.Scheme, _capacitorView.Scheme,
                         _deviceView.Scheme, _lossView.Scheme })
            {
                label.Content = SchemeName;
                label.ToolTip = path;
            }
        }

        private void SaveScheme_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            e.Handled = true;
            if (currentPage == StartPage.Settings) _settingsView.Save();
            else SaveScheme();
        }

        private bool SaveScheme()
        {
            try
            {
                var picker = SchemeFolderService.SaveDialog(schemePath, Preferences.SchemeFolder);
                if (picker.ShowDialog(this) != true) return false;
                SaveSchemeTo(picker.FileName);
                return true;
            }
            catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or ArgumentException or JsonException or NotSupportedException)
            {
                MessageBox.Show(this, ex.Message, Ui.T("无法保存方案", "Cannot save design"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
        }

        private void SaveSchemeTo(string path)
        {
            if (!string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(path)))
                throw new ArgumentException(Ui.T("请填写方案名称并使用 .json 扩展名。", "Enter a file name with the .json extension."));
            CaptureScheme().Save(path);
            SetCurrentFile(path);
        }

        private void OpenScheme_Executed(object sender, ExecutedRoutedEventArgs e)
        {
            e.Handled = true;
            try
            {
                var picker = SchemeFolderService.OpenDialog(schemePath, Preferences.SchemeFolder);
                if (picker.ShowDialog(this) != true) return;
                var next = DesignScheme.Read(picker.FileName);
                if (CaptureScheme().HasChangesSince(savedScheme))
                {
                    var answer = MessageBox.Show(this, Ui.T($"“{SchemeName}”有未保存的修改。打开其他方案前是否保存？", $"Save changes to “{SchemeName}” before opening another design?"),
                        Ui.T("打开方案", "Open design"), MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
                    if (answer == MessageBoxResult.Cancel) return;
                    if (answer == MessageBoxResult.Yes)
                    {
                        if (!SaveScheme()) return;
                        if (string.Equals(schemePath, picker.FileName, StringComparison.OrdinalIgnoreCase)) return;
                    }
                }
                ApplyScheme(next);
                SetCurrentFile(picker.FileName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
            {
                string message = ex is JsonException ? Ui.T("文件内容不完整或格式不正确，请选择有效的 PFC 方案文件。", "The file is incomplete or invalid. Choose a PFC design file.") : ex.Message;
                MessageBox.Show(this, message, Ui.T("无法打开方案", "Cannot open design"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void ApplyScheme(DesignScheme scheme)
        {
            openingScheme = true;
            try
            {
                _dashboardView.Apply(scheme.Overview);
                _inductorView.Apply(scheme.Inductor);
                _capacitorView.Apply(scheme.Capacitor);
                _deviceView.Apply(scheme.Devices, _dashboardView.Conditions);
            }
            finally { openingScheme = false; }
            SyncConditions(_dashboardView.Conditions);
        }

        private void SyncConditions(PfcConditions conditions)
        {
            if (openingScheme) return;
            var previous = _inductorView.OperatingConditions;
            _inductorView.SetConditions(conditions);
            // No change event when loading a different design at the same operating point.
            if (previous == _inductorView.OperatingConditions) SyncOperatingPoint(previous);
        }

        private void SyncOperatingPoint(PfcConditions conditions)
        {
            if (openingScheme) return;
            _capacitorView.SetConditions(conditions);
            _deviceView.SetConditions(conditions);
            if (PageHost.Content == _lossView) RefreshLosses();
            if (PageHost.Content == _dashboardView) RefreshDesignProgress();
        }

        private void RefreshDesignProgress()
        {
            var conditions = _inductorView.OperatingConditions;
            _dashboardView.ShowProgress(_inductorView.Progress(), _capacitorView.Progress(), _deviceView.Progress(),
                CalculateLosses(conditions, Ui.English));
        }

        private void OpenModule(StartPage page, Button row, params RadioButton[] tabs)
        {
            if (!Navigate(page)) return;
            if (row.DataContext is ModuleProgress { NextStep: >= 0 } progress)
                tabs[progress.NextStep].IsChecked = true;
        }

        private PowerLosses CalculateLosses(PfcConditions conditions, bool english = false) =>
            PowerLosses.Calculate(conditions, _deviceView.AppliedHigh, _deviceView.AppliedLine,
                _inductorView.ReadCore, _inductorView.ReadWinding, _capacitorView.ReadRipple, english);

        private void RefreshLosses()
        {
            var conditions = _inductorView.OperatingConditions;
            _lossView.Display(conditions, CalculateLosses(conditions, Ui.English));
        }

        // Snapshot all editors before the PDF is written on a background thread.
        private DesignReport CaptureReport()
        {
            _dashboardView.ReportConditions();
            var conditions = _inductorView.OperatingConditions;
            return new(SchemeName, DateTime.Now, conditions,
                _inductorView.ReportSections(), _capacitorView.ReportSections(),
                _deviceView.ReportArm(true), _deviceView.ReportArm(false), CalculateLosses(conditions));
        }

        private async void ExportReport_Click(object sender, RoutedEventArgs e)//导出设计报告为 PDF
        {
            try
            {
                var report = CaptureReport();
                var picker = new SaveFileDialog
                {
                    Title = Ui.T("导出 PFC 设计报告", "Export PFC design report"), InitialDirectory = SchemeFolderService.DirectoryFor(schemePath, Preferences.SchemeFolder),
                    FileName = Ui.T($"PFC设计报告-{report.ShortName(75)}-{report.Created:yyyyMMdd-HHmmss}.pdf", $"PFC-report-{report.ShortName(75)}-{report.Created:yyyyMMdd-HHmmss}.pdf"),
                    Filter = Ui.T("PDF 文档 (*.pdf)|*.pdf", "PDF document (*.pdf)|*.pdf"), DefaultExt = ".pdf", AddExtension = true, OverwritePrompt = true
                };
                if (picker.ShowDialog(this) != true) return;
                string path = picker.FileName;
                if (!string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException(Ui.T("请使用 .pdf 扩展名保存报告。", "Save the report with the .pdf extension."));
                _dashboardView.ExportReportButton.IsEnabled = false;
                await Task.Run(() => ReportPdf.Save(report, path));
                MessageBox.Show(this, Ui.T($"“{report.Scheme}”的设计报告已导出至：\n{path}", $"Report for “{report.Scheme}” exported to:\n{path}"), Ui.T("导出报告", "Export report"));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.GetBaseException().Message, Ui.T("无法导出 PDF 报告", "Cannot export PDF report"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { _dashboardView.ExportReportButton.IsEnabled = true; }
        }

        private void OverviewNavButton_Click(object sender, RoutedEventArgs e) => Navigate(StartPage.Overview);
        private void InductorNavButton_Click(object sender, RoutedEventArgs e) => Navigate(StartPage.Inductor);
        private void CapacitorNavButton_Click(object sender, RoutedEventArgs e) => Navigate(StartPage.Capacitor);
        private void DeviceNavButton_Click(object sender, RoutedEventArgs e) => Navigate(StartPage.Device);
        private void LossNavButton_Click(object sender, RoutedEventArgs e) => Navigate(StartPage.Loss);
        private void SettingsNavButton_Click(object sender, RoutedEventArgs e) => Navigate(StartPage.Settings);

        private bool Navigate(StartPage page)
        {
            if (PageHost.Content == _dashboardView && page != StartPage.Overview &&
                !_dashboardView.TryValidateForLeaving(out var validationMessage))
            {
                MessageBox.Show(this, validationMessage, Ui.T("请完成设计总览", "Complete Overview"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            currentPage = page;
            if (page == StartPage.Overview) RefreshDesignProgress();
            if (page == StartPage.Loss) RefreshLosses();
            if (page == StartPage.Settings) UpdateDot.Visibility = Visibility.Collapsed;
            (UserControl view, Button button) = page switch
            {
                StartPage.Inductor => ((UserControl)_inductorView, InductorNavButton),
                StartPage.Capacitor => ((UserControl)_capacitorView, CapacitorNavButton),
                StartPage.Device => ((UserControl)_deviceView, DeviceNavButton),
                StartPage.Loss => ((UserControl)_lossView, LossNavButton),
                StartPage.Settings => ((UserControl)_settingsView, SettingsNavButton),
                _ => (_dashboardView, OverviewNavButton)
            };
            PageHost.Content = view;
            SetActiveNavigation(button);
            return true;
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
