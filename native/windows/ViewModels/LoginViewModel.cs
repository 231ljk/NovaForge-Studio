using System.Windows.Input;
using NovaForge.Windows.Core;
using NovaForge.Windows.Models;
using NovaForge.Windows.Services;

namespace NovaForge.Windows.ViewModels;

/// <summary>
/// 登录页视图模型：账号由云端统一认证（CloudBase login 云函数 HTTP 入口，与小程序共用
/// nf_email_accounts），本机只缓存会话 token。邮箱不存在时先让用户确认“创建并登录”，
/// 注册需要密保词用于找回密码。
/// </summary>
public sealed class LoginViewModel : ObservableObject
{
    private readonly AppServices _services;

    private string _email;
    private string _password = string.Empty;
    private string _name = string.Empty;
    private string _securityWord = string.Empty;
    private bool _busy;
    private string _message = string.Empty;
    private bool _needsCreate;
    private bool _rememberSession;

    public LoginViewModel(AppServices services)
    {
        _services = services;
        var settings = services.Settings.Current;
        _email = settings.LastEmail ?? string.Empty;
        _rememberSession = settings.RememberSession;

        LoginCommand = new AsyncRelayCommand(LoginAsync, () => !Busy);
        CreateCommand = new AsyncRelayCommand(CreateAsync, () => !Busy);
        CancelCreateCommand = new RelayCommand(() =>
        {
            NeedsCreate = false;
            Message = "已取消创建，可换个已有邮箱登录。";
        });
    }

    public event EventHandler<Account>? SignedIn;

    public ICommand LoginCommand { get; }
    public ICommand CreateCommand { get; }
    public ICommand CancelCreateCommand { get; }

    public string Title => "NovaForge Studio";
    public string Subtitle => "Windows 原生客户端 · 与手机端共用同一云端账号";
    public string BuildTag => "v1.1.0 原生 WPF";
    public string Endpoint => _services.Accounts.Endpoint;
    public string DataDir => _services.Paths.UserData;

    public string Email
    {
        get => _email;
        set
        {
            if (!SetProperty(ref _email, value)) return;
            NeedsCreate = false;
        }
    }

    /// <summary>PasswordBox 不支持绑定，由后面的 Code-behind 主动写入。</summary>
    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    /// <summary>注册时的昵称，可留空（云端按邮箱前缀补）。</summary>
    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    /// <summary>注册时的密保词，至少 2 个字，用于找回密码。</summary>
    public string SecurityWord
    {
        get => _securityWord;
        set => SetProperty(ref _securityWord, value);
    }

    public bool Busy
    {
        get => _busy;
        private set
        {
            if (!SetProperty(ref _busy, value)) return;
            (LoginCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
            (CreateCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    public string Message
    {
        get => _message;
        private set
        {
            if (!SetProperty(ref _message, value)) return;
            OnPropertyChanged(nameof(HasMessage));
        }
    }

    public bool HasMessage => !string.IsNullOrWhiteSpace(_message);

    public bool NeedsCreate
    {
        get => _needsCreate;
        private set => SetProperty(ref _needsCreate, value);
    }

    public bool RememberSession
    {
        get => _rememberSession;
        set => SetProperty(ref _rememberSession, value);
    }

    private async Task LoginAsync()
    {
        NeedsCreate = false;
        Busy = true;
        Message = "正在连接云端账号服务…";
        try
        {
            var email = Email;
            var password = Password;
            var result = await Task.Run(() => _services.Accounts.Login(email, password));
            if (result.Success && result.Account is not null)
            {
                PersistRemember(result.Account);
                Message = string.Empty;
                SignedIn?.Invoke(this, result.Account);
                return;
            }

            NeedsCreate = result.NeedsAccountCreation;
            Message = result.Message;
        }
        catch (Exception ex)
        {
            Log.Error("登录异常", ex);
            Message = "登录失败：" + ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task CreateAsync()
    {
        Busy = true;
        try
        {
            var email = Email;
            var password = Password;
            var name = Name;
            var securityWord = SecurityWord;
            var result = await Task.Run(() => _services.Accounts.Create(email, password, name, securityWord));
            if (result.Success && result.Account is not null)
            {
                NeedsCreate = false;
                PersistRemember(result.Account);
                Message = string.Empty;
                SignedIn?.Invoke(this, result.Account);
                return;
            }

            Message = result.Message;
        }
        catch (Exception ex)
        {
            Log.Error("创建云端账号异常", ex);
            Message = "创建失败：" + ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }

    private void PersistRemember(Account account)
    {
        var current = _services.Settings.Current;
        current.LastEmail = account.Email;
        current.RememberSession = RememberSession;
        _services.Settings.Save();
    }
}
