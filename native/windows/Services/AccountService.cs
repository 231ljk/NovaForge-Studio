using System.Text.RegularExpressions;
using NovaForge.Windows.Core;
using NovaForge.Windows.Models;

namespace NovaForge.Windows.Services;

/// <summary>
/// 账号服务：认证走云端（CloudBase 云函数 login 的 HTTP 入口，与微信小程序共用
/// nf_email_accounts 账号库），本机只缓存最近一次会话（账号视图 + token，30 天有效），
/// 不保存密码、不做本地密码派生。
/// </summary>
public sealed class AccountService
{
    private static readonly Regex EmailPattern = new(
        @"^[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}$",
        RegexOptions.Compiled);

    private readonly CloudAccountClient _cloud;
    private readonly string _accountsFile;
    private readonly string _sessionFile;
    private Account? _cachedAccount;

    public AccountService(CloudAccountClient cloud, string accountsFile, string sessionFile)
    {
        _cloud = cloud;
        _accountsFile = accountsFile;
        _sessionFile = sessionFile;
        LoadCachedAccount();
    }

    public AccountState State { get; private set; } = AccountState.SignedOut;

    public Account? Current => State.Account;

    public string? LastEmail { get; private set; }

    public string Endpoint => _cloud.Endpoint;

    public static bool IsValidEmail(string email) =>
        !string.IsNullOrWhiteSpace(email) && EmailPattern.IsMatch(email.Trim());

    /// <summary>
    /// 启动时恢复会话：先按本地 token 直接进入（断网也能用），再请求云端校验刷新。
    /// token 过期、账号被禁用或删除时退回登录页。
    /// </summary>
    public AccountState TryRestoreSession()
    {
        if (_cachedAccount is null || !_cachedAccount.HasValidToken) return AccountState.SignedOut;

        State = new AccountState { SignedIn = true, Account = _cachedAccount };
        LastEmail = _cachedAccount.Email;

        try
        {
            var verify = _cloud.VerifySession(_cachedAccount.Email, _cachedAccount.Token!, _cachedAccount.TokenTs);
            if (verify.Success && verify.Account is not null)
            {
                _cachedAccount = verify.Account;
                PersistSession(verify.Account);
                State = new AccountState { SignedIn = true, Account = verify.Account };
                return State;
            }

            // 网络问题：保留离线会话；凭据类错误：清除会话
            if (!verify.NetworkError)
            {
                Log.Info($"云端会话失效（{verify.Code}），需要重新登录");
                ClearSession();
                State = AccountState.SignedOut;
            }
        }
        catch (Exception ex)
        {
            Log.Error("校验云端会话失败，按离线会话继续", ex);
        }

        return State;
    }

    /// <summary>云端登录。凭据错误返回 BAD_CREDENTIALS，账号不存在时提示创建。</summary>
    public AuthResult Login(string email, string password)
    {
        var normalized = (email ?? string.Empty).Trim().ToLowerInvariant();
        LastEmail = normalized;

        if (!IsValidEmail(normalized)) return AuthResult.Fail("请输入有效的邮箱地址");
        if (string.IsNullOrEmpty(password)) return AuthResult.Fail("请输入密码");
        if (password.Length < 6) return AuthResult.Fail("密码至少 6 位");

        var result = _cloud.Login(normalized, password);
        if (result.Success && result.Account is not null)
        {
            SignIn(result.Account);
            return result;
        }

        return result;
    }

    /// <summary>云端注册并登录。密保词与小程序端一致，用于后续找回密码。</summary>
    public AuthResult Create(string email, string password, string name, string securityWord)
    {
        var normalized = (email ?? string.Empty).Trim().ToLowerInvariant();
        if (!IsValidEmail(normalized)) return AuthResult.Fail("请输入有效的邮箱地址");
        if (string.IsNullOrEmpty(password) || password.Length < 6) return AuthResult.Fail("密码至少 6 位");
        if (string.IsNullOrWhiteSpace(securityWord) || securityWord.Trim().Length < 2)
            return AuthResult.Fail("请填写至少 2 个字的密保词，用于找回密码");

        var result = _cloud.Register(normalized, password, (name ?? string.Empty).Trim(), securityWord.Trim());
        if (result.Success && result.Account is not null)
        {
            LastEmail = normalized;
            SignIn(result.Account);
        }

        return result;
    }

    public void SignOut()
    {
        State = AccountState.SignedOut;
        ClearSession();
    }

    private void SignIn(Account account)
    {
        account.LastLoginAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _cachedAccount = account;
        State = new AccountState { SignedIn = true, Account = account };
        PersistSession(account);
        Log.Info($"云端登录成功：{account.Email}（{account.RoleLabel}）");
    }

    private void PersistSession(Account account)
    {
        try
        {
            JsonStore.Save(_sessionFile, account);
        }
        catch (Exception ex)
        {
            Log.Error("写入会话失败", ex);
        }
    }

    private void ClearSession()
    {
        _cachedAccount = null;
        try
        {
            if (File.Exists(_sessionFile)) File.Delete(_sessionFile);
        }
        catch (Exception ex)
        {
            Log.Error("清除会话失败", ex);
        }
    }

    private void LoadCachedAccount()
    {
        try
        {
            if (!File.Exists(_sessionFile)) return;
            var raw = File.ReadAllText(_sessionFile);
            if (string.IsNullOrWhiteSpace(raw)) return;
            _cachedAccount = System.Text.Json.JsonSerializer.Deserialize<Account>(raw);
        }
        catch (Exception ex)
        {
            Log.Error("读取会话缓存失败，按未登录继续", ex);
            _cachedAccount = null;
        }
    }

    /// <summary>历史本地账号文件不再使用，仅为兼容旧版本保留路径引用。</summary>
    public string LegacyAccountsFile => _accountsFile;
}