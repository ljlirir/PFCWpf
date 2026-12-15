using Microsoft.Win32;
using System.IO;

namespace PFCWpf;

internal static class SchemeFolderService
{
    private const string Filter = "PFC 设计方案 (*.json)|*.json";

    internal static string DirectoryFor(string? path)
    {
        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string folder = Path.GetDirectoryName(path) ?? Path.Combine(documents, "PFC Design");
        return Directory.Exists(folder) ? folder : documents;
    }

    internal static SaveFileDialog SaveDialog(string? path) => new()
    {
        Title = "保存方案", Filter = Filter, DefaultExt = ".json", AddExtension = true,
        FileName = Path.GetFileName(path) ?? "未命名方案.json", OverwritePrompt = true,
        InitialDirectory = DirectoryFor(path)
    };

    internal static OpenFileDialog OpenDialog(string? path) => new()
    {
        Title = "打开方案文件", Filter = Filter, DefaultExt = ".json", CheckFileExists = true,
        InitialDirectory = DirectoryFor(path)
    };
}
