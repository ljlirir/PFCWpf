using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace PFCWpf;

// One offline account per Windows profile. Never include it in a design or exported report.
internal sealed class LocalAccountStore(string path)
{
    private const int Iterations = 600_000;
    private sealed record Account(string Name, byte[] Salt, byte[] Hash, bool RememberName, int Version);

    private Account? Read()//读取本地账户信息
    {
        try
        {
            using var file = File.OpenRead(path);
            var account = JsonSerializer.Deserialize<Account>(file);
            if (account is not { Version: 1, Salt.Length: 16, Hash.Length: 32, Name.Length: >= 1 and <= 40 }
                || string.IsNullOrWhiteSpace(account.Name))
                throw new InvalidDataException();
            return account;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    // null means first use. An existing account with no autofill returns an empty string.
    internal string? RememberedName()
    {
        var account = Read();
        return account == null ? null : account.RememberName ? account.Name : "";
    }

    private static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);

    internal bool SignIn(string name, string password, bool remember, bool create)//验证本地账户信息，若create为true则创建新账户
    {
        var account = Read();
        if (create)
        {
            if (account != null || name.Length is < 1 or > 40 || string.IsNullOrWhiteSpace(name)
                || password.Length < 8 || string.IsNullOrWhiteSpace(password)) return false;
            var salt = RandomNumberGenerator.GetBytes(16);
            Write(new Account(name, salt, Derive(password, salt), remember, 1), overwrite: false);
            return true;
        }

        if (account == null) return false;
        var candidate = Derive(password, account.Salt);
        bool matches = CryptographicOperations.FixedTimeEquals(candidate, account.Hash);
        CryptographicOperations.ZeroMemory(candidate);
        if (!matches || !string.Equals(account.Name, name, StringComparison.OrdinalIgnoreCase)) return false;
        if (remember != account.RememberName) Write(account with { RememberName = remember }, overwrite: true);
        return true;
    }

    private void Write(Account account, bool overwrite)//写入本地账户信息，overwrite为true时覆盖已有文件
    {
        string folder = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(folder);
        string temp = Path.Combine(folder, Path.GetRandomFileName());
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(file, account);
            // Another instance may have completed setup while this window was open.
            File.Move(temp, path, overwrite);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
