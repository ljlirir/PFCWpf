using System.Diagnostics;
using System.IO;

namespace PFCWpf
{
    internal static class SchemeFolderService
    {
        public static void OpenSchemeFolder()
        {
            var documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            var schemeFolderPath = Path.Combine(documentsPath, "PFC Design");

            Directory.CreateDirectory(schemeFolderPath);
            Process.Start(new ProcessStartInfo(schemeFolderPath)
            {
                UseShellExecute = true
            });
        }
    }
}