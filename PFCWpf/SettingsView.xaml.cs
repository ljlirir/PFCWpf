using Microsoft.Win32;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PFCWpf;

public partial class SettingsView : UserControl
{
    private readonly SettingsStore store;
    private bool displaying;
    private UpdateState updateState;
    private string? latest;
    internal UserSettings Saved { get; private set; }
    internal event Action<UserSettings>? SavedSettings;
    internal event Action? UpdateAvailable;

    public SettingsView() : this(new SettingsStore()) { }

    internal SettingsView(SettingsStore store)//设置界面，store 为设置存储对象
    {
        this.store = store;
        Saved = store.Load(out bool failed);
        InitializeComponent();
        ModeBox.ItemsSource = Enum.GetValues<OperatingMode>();
        foreach (var box in new[] { ModeBox, UnitBox, LanguageBox, StartupBox })
            box.SelectionChanged += (_, _) => Edited();
        FolderBox.TextChanged += (_, _) => Edited();
        AutoUpdate.Checked += (_, _) => Edited();
        AutoUpdate.Unchecked += (_, _) => Edited();
        FolderHint.Text = SchemeFolderService.DefaultFolder;
        VersionLabel.Text = "v" + UpdateService.VersionText;
        Display(Saved);
        if (failed) Notify("无法读取设置，已使用默认值。请检查后重新保存。", true);
    }

    private void Display(UserSettings options)//显示设置界面，options 为要显示的设置
    {
        displaying = true;
        LanguageBox.SelectedIndex = options.English ? 1 : 0;
        ModeBox.SelectedItem = options.Mode;
        StartupBox.SelectedIndex = options.ResumePage ? 1 : 0;
        AutoUpdate.IsChecked = options.CheckUpdates;
        UnitBox.SelectedIndex = options.SiUnits ? 1 : 0;
        FolderBox.Text = options.SchemeFolder;
        displaying = false;
        Edited();
        ShowUpdateState();
    }

    private UserSettings ReadForm() => new(LanguageBox.SelectedIndex == 1, (OperatingMode)ModeBox.SelectedItem,
        StartupBox.SelectedIndex == 1, AutoUpdate.IsChecked == true, UnitBox.SelectedIndex == 1, FolderBox.Text.Trim());

    private void Edited()
    {
        if (displaying) return;
        UnitsPreview.Text = UnitBox.SelectedIndex == 1 ? "W · Hz · pu · H · F · s" : "kW · kHz · % · μH · μF · ms";
        FolderHint.Visibility = string.IsNullOrWhiteSpace(FolderBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        Notify(ReadForm() == Saved ? "" : Ui.T("有未保存的设置", "Unsaved changes"));
    }

    private void Notify(string message, bool error = false)
    {
        Status.Text = message;
        Status.Foreground = error ? Brushes.Firebrick : (Brush)FindResource("AccentBrush");
    }

    private void Browse_Click(object sender, RoutedEventArgs e)//浏览按钮点击事件，弹出文件夹选择对话框
    {
        var picker = new OpenFolderDialog
        {
            Title = Ui.T("选择方案保存位置", "Select a design folder"),
            InitialDirectory = SchemeFolderService.DirectoryFor(null, FolderBox.Text.Trim())
        };
        try
        {
            if (picker.ShowDialog(Window.GetWindow(this)) == true) FolderBox.Text = picker.FolderName;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException or ArgumentException)
        {
            Notify(ex.Message, true);
        }
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        Display(new());
        Notify(Ui.T("已恢复默认值，点击“保存设置”后生效。", "Defaults restored. Click Save settings to apply."));
    }

    private void Save_Click(object sender, RoutedEventArgs e) => Save();

    internal void Save()
    {
        try { Saved = store.Save(ReadForm()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Notify(Ui.T("设置未保存：", "Could not save settings: ") + ex.Message, true);
            return;
        }
        SavedSettings?.Invoke(Saved);
        Display(Saved);
        Notify(Ui.T("设置已保存", "Settings saved"));
    }

    private async void Check_Click(object sender, RoutedEventArgs e) => await CheckUpdatesAsync();

    internal async Task CheckUpdatesAsync()
    {
        if (updateState == UpdateState.Checking) return;
        updateState = UpdateState.Checking;
        ShowUpdateState();
        (updateState, latest) = await UpdateService.CheckAsync();
        ShowUpdateState();
        if (updateState == UpdateState.Available) UpdateAvailable?.Invoke();
    }

    private void Release_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(UpdateService.ReleasePage) { UseShellExecute = true }); }
        catch (Win32Exception ex) { Notify(ex.Message, true); }
    }

    internal void ShowUpdateState()//显示更新状态
    {
        CheckButton.IsEnabled = updateState != UpdateState.Checking;
        ReleaseButton.Visibility = updateState == UpdateState.Available ? Visibility.Visible : Visibility.Collapsed;
        UpdateStatus.Text = updateState switch
        {
            UpdateState.Checking => Ui.T("正在检查更新…", "Checking for updates…"),
            UpdateState.Current => Ui.T("已是最新版本。", "You are up to date."),
            UpdateState.Available => Ui.T($"发现新版本 v{latest}。", $"Version {latest} is available."),
            UpdateState.NoRelease => Ui.T("未找到可访问的正式发布版本。", "No public release was found."),
            UpdateState.Failed => Ui.T("暂时无法检查更新，请稍后重试。", "Unable to check for updates. Try again later."),
            _ => Ui.T("用于 PFC 电路参数估算、器件选型与设计校核。", "PFC design calculations, device selection and verification.")
        };
    }
}
