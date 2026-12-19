using NovaForge.Windows.Models;
using NovaForge.Windows.Services;

namespace NovaForge.Windows.Core;

/// <summary>
/// 组合根：一次构造，全程注入。窗口/视图模型只从这里取服务，不各自 new 客户端。
/// </summary>
public sealed class AppServices : IDisposable
{
    public AppServices()
    {
        Paths = new AppPaths();
        Log.Configure(Paths.LogFile);
        Log.Info($"NovaForge Studio 原生客户端启动，用户数据 {Paths.UserData}");

        Settings = new SettingsService(Paths.SettingsFile);
        Cloud = new CloudAccountClient();
        Accounts = new AccountService(Cloud, Paths.AccountsFile, Paths.SessionFile);
        Store = new WorkspaceStore(Paths);
        Serial = new SerialService();
        Toolchain = new ToolchainService(Paths, Settings);
        Gateway = new GatewayClient();
        HomeAssistant = new HaClient();
        Ai = new AiClient();
    }

    public AppPaths Paths { get; }
    public SettingsService Settings { get; }
    public CloudAccountClient Cloud { get; }
    public AccountService Accounts { get; }
    public WorkspaceStore Store { get; }
    public SerialService Serial { get; }
    public ToolchainService Toolchain { get; }
    public GatewayClient Gateway { get; }
    public HaClient HomeAssistant { get; }
    public AiClient Ai { get; }

    public AppSettings AppSettings => Settings.Current;

    /// <summary>应用启动：先按已保存设置定主题，再恢复到设置与账号。</summary>
    public AccountState RestoreSession()
    {
        ThemeManager.Apply(AppSettings.Theme);
        var state = Accounts.TryRestoreSession();
        Log.Info(state.SignedIn ? $"已恢复会话：{state.Email}" : "无有效会话，进入登录页");
        return state;
    }

    public void ApplyTheme(string theme)
    {
        AppSettings.Theme = ThemeManager.Normalize(theme);
        Settings.Save();
        ThemeManager.Apply(AppSettings.Theme);
    }

    public ToolchainStatus ToolchainStatus => Toolchain.Status;

    public void Dispose()
    {
        Serial.Dispose();
        Gateway.Dispose();
        HomeAssistant.Dispose();
        Ai.Dispose();
        Cloud.Dispose();
    }
}