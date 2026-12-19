using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NovaForge.Windows.ViewModels;

namespace NovaForge.Windows.Windows;

/// <summary>
/// 登录窗。PasswordBox 出于安全不支持绑定密码，这里用事件把值写进视图模型，
/// 视图模型只保存字符串用于本机 PBKDF2 校验，不写日志、不落盘。
/// </summary>
public partial class LoginWindow : Window
{
    public LoginWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(EmailBox.Text)) PasswordInputValue.Focus();
        else EmailBox.Focus();
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is LoginViewModel viewModel && sender is PasswordBox box)
        {
            viewModel.Password = box.Password;
        }
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not LoginViewModel viewModel) return;
        if (viewModel.LoginCommand.CanExecute(null))
        {
            viewModel.LoginCommand.Execute(null);
            e.Handled = true;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is LoginViewModel viewModel && PasswordInputValue is not null)
        {
            PasswordInputValue.Password = string.Empty;
            viewModel.Password = string.Empty;
        }

        base.OnClosed(e);
    }
}