using System.Windows;
using System.Windows.Threading;
using NovaForge.Windows.Core;
using NovaForge.Windows.Models;
using NovaForge.Windows.Services;
using NovaForge.Windows.ViewModels;
using NovaForge.Windows.Windows;

namespace NovaForge.Windows;

/// <summary>
/// 应用入口。启动顺序固定：
/// 1) 组合根（路径、日志、设置、账号、数据、串口、工具链、网关、HA、AI）；
/// 2) 按设置应用主题；
/// 3) 加载本地工作区数据（失败不阻断，只记日志）；
/// 4) 会话有效进主框架，否则进登录页。
/// </summary>
public partial class App : Application
{
    private ShellWindow? _shell;
    private LoginWindow? _login;

    public static AppServices Services { get; private set; } = null!;

    public static new App Current => (App)Application.Current;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;

        try
        {
            Services = new AppServices();
            ThemeManager.Apply(Services.Settings.Current.Theme);
            LoadWorkspace();
        }
        catch (Exception ex)
        {
            MessageBox.Show("启动失败：" + ex.Message, "NovaForge Studio", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
            return;
        }

        var settings = Services.Settings.Current;
        var remembered = settings.RememberSession && !string.IsNullOrWhiteSpace(settings.LastEmail);
        var state = remembered ? Services.Accounts.TryRestoreSession() : AccountState.SignedOut;

        if (state.SignedIn && state.Account is not null) ShowShell(state.Account);
        else ShowLogin();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            Services?.Settings.Save();
            Services?.Dispose();
        }
        catch (Exception ex)
        {
            Log.Error("退出清理失败", ex);
        }

        base.OnExit(e);
    }

    private void LoadWorkspace()
    {
        try
        {
            Services.Store.LoadAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Log.Error("加载本地工作区失败，按空数据处理", ex);
        }
    }

    public void ShowLogin()
    {
        var viewModel = new LoginViewModel(Services);
        viewModel.SignedIn += (_, account) => ShowShell(account);

        _login = new LoginWindow { DataContext = viewModel };
        _login.Closed += (_, _) =>
        {
            _login = null;
            if (_shell is null) Shutdown();
        };

        MainWindow = _login;
        _login.Show();
    }

    public void ShowShell(Account account)
    {
        try
        {
            var viewModel = new ShellViewModel(Services, account, SignOut);
            _shell = new ShellWindow { DataContext = viewModel };
            _shell.Closed += (_, _) =>
            {
                _shell = null;
                if (_login is null) Shutdown();
            };

            MainWindow = _shell;
            _shell.Show();
            _login?.Close();
        }
        catch (Exception ex)
        {
            Log.Error("打开主框架失败", ex);
            MessageBox.Show("打开主界面失败：" + ex.Message, "NovaForge Studio", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    private void SignOut()
    {
        Services.Accounts.SignOut();
        var shell = _shell;
        _shell = null;
        shell?.Close();
        if (_login is null) ShowLogin();
    }

    private void OnUnhandled(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("界面线程未处理异常", e.Exception);
        MessageBox.Show("发生未处理的错误：" + e.Exception.Message, "NovaForge Studio", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}