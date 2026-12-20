using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PFCWpf;

internal enum StartPage { Overview, Inductor, Capacitor, Device, Loss, Settings }
internal enum OperatingMode { CCM, DCM, CRM }

// Preferences are per Windows user. A scheme always keeps its own mode and input units.
internal sealed record UserSettings(bool English = false, OperatingMode Mode = OperatingMode.CCM,
    bool ResumePage = false, bool CheckUpdates = true, bool SiUnits = false, string SchemeFolder = "")
{
    internal DashboardView.Inputs OverviewDefaults => new(Mode: (int)Mode, PowerUnit: SiUnits ? 1 : 0,
        SwitchingUnit: SiUnits ? 1 : 0, EfficiencyUnit: SiUnits ? 1 : 0);
    internal InductorView.Design InductorDefaults => InductorView.Default with { LUnit = SiUnits ? 2 : 0 };
    internal CapacitorView.Design CapacitorDefaults => new(TimeUnit: SiUnits ? 1 : 0, CapUnit: SiUnits ? 3 : 0);
}

internal sealed class SettingsStore
{
    private readonly string folder;
    internal string AccountPath => Path.Combine(folder, "account.json");
    private string SettingsPath => Path.Combine(folder, "settings.json");
    private string PagePath => Path.Combine(folder, "last-page.txt");
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter<OperatingMode>(allowIntegerValues: false) }
    };

    internal SettingsStore(string? directory = null) => folder = directory ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PFCWpf");

    internal UserSettings Load(out bool failed)//加载用户设置，若加载失败则返回默认设置，failed 为是否加载失败的标志
    {
        failed = false;
        try
        {
            if (!File.Exists(SettingsPath)) return new();
            var settings = JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(SettingsPath), Options) ?? throw new JsonException();
            if (!Enum.IsDefined(settings.Mode)) throw new JsonException();
            return settings with { SchemeFolder = NormalizeFolder(settings.SchemeFolder) };
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            failed = true;
            return new();
        }
    }

    private static string NormalizeFolder(string input)//规范化文件夹路径，若输入为空则返回空字符串，若输入不合法则抛出异常
    {
        string path = input.Trim();
        if (path.Length == 0) return "";
        if (!Path.IsPathFullyQualified(path) || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ||
            path.Contains('*') || path.Contains('?') || path.AsSpan(2).Contains(':'))
            throw new ArgumentException(Ui.T("请输入完整的文件夹路径，或点击“浏览”选择。", "Enter a full folder path or use Browse."));
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    internal UserSettings Save(UserSettings settings)//保存用户设置，若保存失败则抛出异常
    {
        string path = NormalizeFolder(settings.SchemeFolder);
        if (path.Length > 0)
        {
            if (File.Exists(path)) throw new ArgumentException(Ui.T("该位置是文件，请选择文件夹。", "Select a folder, not a file."));
            Directory.CreateDirectory(path);
            // Confirm write access before replacing working preferences, even on a read-only share.
            using var probe = new FileStream(Path.Combine(path, Path.GetRandomFileName()), FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        settings = settings with { SchemeFolder = path };
        Directory.CreateDirectory(folder);
        string temp = Path.Combine(folder, Path.GetRandomFileName());
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(stream, settings, Options);
            File.Move(temp, SettingsPath, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        return settings;
    }

    // Track navigation separately so closing never saves an unfinished settings form.
    internal StartPage LastPage()//获取上次打开的页面，若获取失败则返回默认页面 Overview
    {
        try
        {
            if (File.Exists(PagePath) && Enum.TryParse<StartPage>(File.ReadAllText(PagePath), out var page) && Enum.IsDefined(page))
                return page;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return StartPage.Overview;
    }

    internal void Remember(StartPage page)//保存当前打开的页面，若保存失败则忽略异常
    {
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(PagePath, page.ToString());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning(ex.Message);
        }
    }
}
