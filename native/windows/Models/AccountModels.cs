using System.Text.Json.Serialization;

namespace NovaForge.Windows.Models;

/// <summary>绑定仓库（GitHub/Gitee 授权结果，对齐 RepoProvider/AuthResult 的字段名）。</summary>
public sealed class BoundRepo
{
    [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("fullName")] public string FullName { get; set; } = string.Empty;
    [JsonPropertyName("private")] public bool Private { get; set; }
    [JsonPropertyName("url")] public string Url { get; set; } = string.Empty;
}

/// <summary>
/// 云端账号视图。字段与 login 云函数 sessionPayload 一一对应（email/name/homeName/seed/
/// admin/roles/roleLabels/isRoot/actorHash/builtin/token/tokenTs），五端共用同一账号库。
/// </summary>
public sealed class Account
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("n");
    [JsonPropertyName("email")] public string Email { get; set; } = string.Empty;
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("homeName")] public string? HomeName { get; set; }
    [JsonPropertyName("seed")] public int Seed { get; set; } = 1;
    [JsonPropertyName("admin")] public bool Admin { get; set; }
    [JsonPropertyName("roles")] public List<string> Roles { get; set; } = new();
    [JsonPropertyName("roleLabels")] public List<string> RoleLabels { get; set; } = new();
    [JsonPropertyName("isRoot")] public bool IsRoot { get; set; }
    [JsonPropertyName("actorHash")] public string? ActorHash { get; set; }
    [JsonPropertyName("builtin")] public bool Builtin { get; set; }
    [JsonPropertyName("token")] public string? Token { get; set; }
    [JsonPropertyName("tokenTs")] public long TokenTs { get; set; }
    [JsonPropertyName("provider")] public string? Provider { get; set; }
    [JsonPropertyName("login")] public string? Login { get; set; }
    [JsonPropertyName("avatarUrl")] public string? AvatarUrl { get; set; }
    [JsonPropertyName("repos")] public List<BoundRepo> Repos { get; set; } = new();
    [JsonPropertyName("createdAt")] public long CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    [JsonPropertyName("lastLoginAt")] public long? LastLoginAt { get; set; }

    /// <summary>旧版本地账号遗留字段，仅为兼容历史 accounts.json 保留，云端模式下不再读写。</summary>
    [JsonPropertyName("salt")] public string? Salt { get; set; }
    [JsonPropertyName("hash")] public string? Hash { get; set; }

    /// <summary>会话是否可用：有 token 且在 30 天有效期内。</summary>
    [JsonIgnore]
    public bool HasValidToken =>
        !string.IsNullOrEmpty(Token) &&
        TokenTs > 0 &&
        DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - TokenTs < 30L * 24 * 60 * 60 * 1000;

    [JsonIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Email : Name!;

    [JsonIgnore]
    public string RoleLabel => RoleLabels.Count > 0 ? string.Join(" / ", RoleLabels) : (Admin ? "管理员" : "一般成员");

    [JsonIgnore]
    public string CreatedLabel => DateTimeOffset.FromUnixTimeMilliseconds(CreatedAt).LocalDateTime.ToString("yyyy-MM-dd");

    [JsonIgnore] public string Initial => string.IsNullOrEmpty(Email) ? "?" : Email[..1].ToUpperInvariant();
}

/// <summary>登录态快照，供界面绑定。</summary>
public sealed class AccountState
{
    public bool SignedIn { get; init; }
    public Account? Account { get; init; }
    public string Email => Account?.Email ?? string.Empty;

    public string CreatedLabel => Account?.CreatedLabel ?? "-";

    public string Initial => Account?.Initial ?? "?";

    public static AccountState SignedOut => new() { SignedIn = false };
}

/// <summary>登录 / 注册结果。</summary>
public sealed class AuthResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public Account? Account { get; init; }

    /// <summary>云端错误码，如 BAD_CREDENTIALS / EMAIL_TAKEN / ACCOUNT_DISABLED。</summary>
    public string Code { get; init; } = string.Empty;

    /// <summary>网络不可达。界面据此提示联网而不是密码错误。</summary>
    public bool NetworkError { get; init; }

    /// <summary>账号不存在，需要用户确认“创建并登录”。</summary>
    public bool NeedsAccountCreation { get; init; }

    public static AuthResult Ok(Account account) => new() { Success = true, Account = account };

    public static AuthResult Fail(string message, string code = "", bool networkError = false) =>
        new() { Message = message, Code = code, NetworkError = networkError };

    public static AuthResult UnknownAccount(string email) =>
        new() { NeedsAccountCreation = true, Message = $"尚未找到 {email} 的云端账号，可创建后使用。" };
}