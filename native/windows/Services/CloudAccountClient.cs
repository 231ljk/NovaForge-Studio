using System.Net.Http;
using System.Text;
using System.Text.Json;
using NovaForge.Windows.Models;

namespace NovaForge.Windows.Services;

/// <summary>
/// 统一云账号客户端：调用 CloudBase 云函数 login 的 HTTP 访问入口。
/// 与微信小程序共用同一套邮箱账号库（集合 nf_email_accounts），密码校验在云端完成，
/// 本机只缓存会话 token（30 天有效），不再落盘密码派生值。
/// </summary>
public sealed class CloudAccountClient : IDisposable
{
    public const string DefaultEndpoint =
        "https://very-squid-d5gwcdki10d56d962-1454056908.ap-shanghai.app.tcloudbase.com/login";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;
    private readonly string _endpoint;

    public CloudAccountClient(string? endpoint = null)
    {
        _endpoint = string.IsNullOrWhiteSpace(endpoint) ? DefaultEndpoint : endpoint!;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
    }

    public string Endpoint => _endpoint;

    /// <summary>云端登录。成功返回会话；账号不存在返回 NeedsAccountCreation。</summary>
    public AuthResult Login(string email, string password) =>
        Send("email-login", new Dictionary<string, object?>
        {
            ["email"] = email,
            ["password"] = password
        }, treatBadCredentialsAsUnknown: true);

    /// <summary>云端注册并直接登录。密保词用于后续找回密码，与小程序端一致。</summary>
    public AuthResult Register(string email, string password, string name, string securityWord) =>
        Send("email-register", new Dictionary<string, object?>
        {
            ["email"] = email,
            ["password"] = password,
            ["name"] = name,
            ["securityWord"] = securityWord
        });

    /// <summary>用上次登录的 token 续期，避免在本机保存密码。</summary>
    public AuthResult VerifySession(string email, string token, long tokenTs) =>
        Send("session-verify", new Dictionary<string, object?>
        {
            ["email"] = email,
            ["token"] = token,
            ["tokenTs"] = tokenTs
        });

    public CloudServerInfo? ServerInfo()
    {
        var reply = Post("server-info", null);
        if (!reply.Ok) return null;
        try
        {
            return reply.Data.Deserialize<CloudServerInfo>(Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private AuthResult Send(string action, Dictionary<string, object?> payload, bool treatBadCredentialsAsUnknown = false)
    {
        CloudReply reply;
        try
        {
            reply = Post(action, payload);
        }
        catch (Exception ex)
        {
            Log.Error($"云端 {action} 请求失败", ex);
            return new AuthResult { Message = "无法连接账号服务，请检查网络后重试。", NetworkError = true };
        }

        if (reply.Ok)
        {
            var account = ParseAccount(reply.Data);
            if (account is null) return new AuthResult { Message = "账号服务返回数据异常，请稍后重试。" };
            return AuthResult.Ok(account);
        }

        var code = reply.Code ?? string.Empty;
        if (code == "BAD_CREDENTIALS" && treatBadCredentialsAsUnknown)
        {
            return new AuthResult
            {
                NeedsAccountCreation = true,
                Message = "该邮箱尚未注册账号，或密码不正确。确认无误后可创建云端账号。"
            };
        }

        return new AuthResult
        {
            Message = string.IsNullOrWhiteSpace(reply.Message) ? $"云端返回错误 {code}" : reply.Message,
            Code = code
        };
    }

    private static Account? ParseAccount(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object) return null;
        if (!data.TryGetProperty("account", out var node) || node.ValueKind != JsonValueKind.Object) return null;
        try
        {
            return node.Deserialize<Account>(Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private CloudReply Post(string action, Dictionary<string, object?>? payload)
    {
        var body = payload ?? new Dictionary<string, object?>();
        body["action"] = action;
        var json = JsonSerializer.Serialize(body, Options);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = _http.PostAsync(_endpoint, content).GetAwaiter().GetResult();
        var raw = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new CloudReply { Ok = false, Code = "EMPTY_RESPONSE", Message = "账号服务无响应" };
        }

        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            var reply = new CloudReply
            {
                Ok = root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True,
                Code = root.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String
                    ? code.GetString() ?? string.Empty
                    : string.Empty,
                Message = root.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.String
                    ? msg.GetString() ?? string.Empty
                    : string.Empty
            };
            if (root.TryGetProperty("data", out var data)) reply.Data = data.Clone();
            return reply;
        }
        catch (JsonException ex)
        {
            Log.Error("解析账号服务响应失败", ex);
            return new CloudReply { Ok = false, Code = "BAD_RESPONSE", Message = "账号服务返回格式异常" };
        }
    }

    public void Dispose() => _http.Dispose();

    private sealed class CloudReply
    {
        public bool Ok { get; init; }
        public string Code { get; init; } = string.Empty;
        public string Message { get; init; } = string.Empty;
        public JsonElement Data { get; set; }
    }
}

/// <summary>server-info 的健康检查结果。</summary>
public sealed class CloudServerInfo
{
    public string? Version { get; set; }
    public string? Purpose { get; set; }
}