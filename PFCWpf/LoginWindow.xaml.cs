using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PFCWpf;

public partial class LoginWindow : Window
{
    private readonly LocalAccountStore accounts;
    private bool creating;

    internal LoginWindow(LocalAccountStore accounts)
    {
        this.accounts = accounts;
        InitializeComponent();
        Version.Text = "V" + UpdateService.VersionText;
        double scale = Math.Min(1, Math.Min(SystemParameters.WorkArea.Width / Width, SystemParameters.WorkArea.Height / Height));
        Width *= scale;
        Height *= scale;
        LoadAccount();
        ContentRendered += (_, _) => FocusFirstField();
    }

    private void LoadAccount()
    {
        string? name;
        try { name = accounts.RememberedName(); }
        catch (Exception ex) when (IsAccountError(ex))
        {
            ConfigureForm(false);
            Form.IsEnabled = false;
            Message.Text = Ui.T("无法读取本机账号，请检查账号文件和访问权限后重新启动。",
                "Cannot read the local account. Check the file and its permissions, then restart.");
            return;
        }
        ConfigureForm(name == null);
        UserName.Text = name ?? "";
        Remember.IsChecked = !string.IsNullOrEmpty(name);
    }

    private void ConfigureForm(bool firstUse)
    {
        creating = firstUse;
        Heading.SetResourceReference(TextBlock.TextProperty, creating ? "Text.CreateTitle" : "Text.SignInTitle");
        Intro.SetResourceReference(TextBlock.TextProperty, creating ? "Text.CreateHint" : "Text.SignInHint");
        PasswordHint.SetResourceReference(TextBlock.TextProperty, creating ? "Text.NewPasswordHint" : "Text.PasswordHint");
        Submit.SetResourceReference(Button.ContentProperty, creating ? "Text.CreateAndSignIn" : "Text.SignIn");
        Confirmation.Visibility = creating ? Visibility.Visible : Visibility.Collapsed;
    }

    private void FocusFirstField()
    {
        if (UserName.Text.Length == 0) UserName.Focus();
        else Secret.Focus();
    }

    private void Edited(object sender, RoutedEventArgs e)
    {
        if (Message == null) return;
        Message.Text = "";
        NameHint.Visibility = UserName.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        using var masked = Secret.SecurePassword;
        using var confirmation = Confirm.SecurePassword;
        bool empty = Reveal.IsChecked == true ? VisibleSecret.Text.Length == 0 : masked.Length == 0;
        PasswordHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        ConfirmHint.Visibility = confirmation.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Reveal_Changed(object sender, RoutedEventArgs e)
    {
        bool show = Reveal.IsChecked == true;
        if (show) VisibleSecret.Text = Secret.Password;
        else
        {
            Secret.Password = VisibleSecret.Text;
            VisibleSecret.Clear();
        }
        Secret.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        VisibleSecret.Visibility = Slash.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        Reveal.SetResourceReference(ToolTipProperty, show ? "Text.HidePassword" : "Text.ShowPassword");
        if (!IsActive) return;
        if (show)
        {
            VisibleSecret.Focus();
            VisibleSecret.CaretIndex = VisibleSecret.Text.Length;
        }
        else Secret.Focus();
    }

    private void Window_Deactivated(object? sender, EventArgs e) => Reveal.IsChecked = false;

    private async void Submit_Click(object sender, RoutedEventArgs e)
    {
        if (!Form.IsEnabled) return;
        Reveal.IsChecked = false;
        string name = UserName.Text.Trim();
        string password = Secret.Password;
        if (name.Length == 0 || name.Any(char.IsControl))
        {
            Message.Text = Ui.T("请输入有效的用户名。", "Enter a valid username.");
            UserName.Focus();
            return;
        }
        if (string.IsNullOrWhiteSpace(password) || creating && password.Length < 8)
        {
            Message.Text = creating ? Ui.T("密码至少需要 8 个字符，不能全为空格。", "Use at least 8 characters, not just spaces.")
                                    : Ui.T("请输入密码。", "Enter your password.");
            Secret.Focus();
            return;
        }
        if (creating && password != Confirm.Password)
        {
            Message.Text = Ui.T("两次输入的密码不一致，请重新确认。", "Passwords do not match. Confirm your password again.");
            Confirm.Focus();
            Confirm.SelectAll();
            return;
        }

        bool remember = Remember.IsChecked == true;
        bool alreadyCreated = false;
        Form.IsEnabled = false;
        Submit.Content = Ui.T("正在验证…", "Verifying…");
        Message.Text = "";
        try
        {
            bool success = await Task.Run(() => accounts.SignIn(name, password, remember, creating));
            if (!IsVisible) return;
            Secret.Clear();
            Confirm.Clear();
            if (success)
            {
                DialogResult = true;
                return;
            }
            if (creating) alreadyCreated = true;
            else Message.Text = Ui.T("用户名或密码不正确，请重新输入。", "Incorrect username or password. Try again.");
        }
        catch (Exception ex) when (IsAccountError(ex))
        {
            Message.Text = Ui.T("账号读写失败，请检查本机文件访问权限后重试。", "Cannot access the account. Check file permissions and try again.");
        }
        finally
        {
            if (IsVisible)
            {
                Form.IsEnabled = true;
                if (alreadyCreated)
                {
                    LoadAccount();
                    if (Form.IsEnabled) Message.Text = Ui.T("本机账号已创建，请使用已有账号登录。", "An account already exists. Please sign in.");
                }
                else ConfigureForm(creating);
                FocusFirstField();
            }
        }
    }

    private static bool IsAccountError(Exception ex) => ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or CryptographicException;

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Dismiss_Click(object sender, RoutedEventArgs e) => Close();
}
