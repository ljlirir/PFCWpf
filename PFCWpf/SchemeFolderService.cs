using Microsoft.Win32;
using System.IO;

namespace PFCWpf;

internal static class SchemeFolderService
{
    private static string Filter => Ui.T("PFC 设计方案 (*.json)|*.json", "PFC designs (*.json)|*.json");
    internal static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PFC Design");

    internal static string DirectoryFor(string? path, string preferred = "")//获取方案文件夹路径，若 path 不为空则返回其所在目录，否则返回 preferred 所在目录，若都不存在则创建默认文件夹
    {
        if (Path.GetDirectoryName(path) is string current && Directory.Exists(current)) return current;
        if (Path.IsPathFullyQualified(preferred) && Directory.Exists(preferred)) return preferred;
        try { return Directory.CreateDirectory(DefaultFolder).FullName; }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }
    }

    internal static SaveFileDialog SaveDialog(string? path, string preferred = "") => new()//保存方案文件对话框，若 path 不为空则默认文件名为其文件名，否则为“未命名方案.json”，若 preferred 不为空则默认目录为其所在目录
    {
        Title = Ui.T("保存方案", "Save design"), Filter = Filter, DefaultExt = ".json", AddExtension = true,
        FileName = Path.GetFileName(path) ?? Ui.T("未命名方案.json", "Untitled.json"), OverwritePrompt = true,
        InitialDirectory = DirectoryFor(path, preferred)
    };

    internal static OpenFileDialog OpenDialog(string? path, string preferred = "") => new()//打开方案文件对话框，若 path 不为空则默认目录为其所在目录，否则为 preferred 所在目录
    {
        Title = Ui.T("打开方案文件", "Open design"), Filter = Filter, DefaultExt = ".json", CheckFileExists = true,
        InitialDirectory = DirectoryFor(path, preferred)
    };
}
