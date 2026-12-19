using System.Text.Json.Serialization;

namespace NovaForge.Windows.Models;

/// <summary>AI 渠道配置（与 Electron 版 ai 服务共用概念：内置 / 本地 / 云端 OpenAI 兼容）。</summary>
public sealed class AiConfig
{
    [JsonPropertyName("mode")] public string Mode { get; set; } = "cloud";

    [JsonPropertyName("baseUrl")] public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    [JsonPropertyName("apiKey")] public string ApiKey { get; set; } = string.Empty;
    [JsonPropertyName("model")] public string Model { get; set; } = "gpt-4o-mini";
    [JsonPropertyName("systemPrompt")] public string SystemPrompt { get; set; } = "你是 NovaForge Studio 的固件助手，回答要具体、可执行。";

    [JsonIgnore] public bool Configured => !string.IsNullOrWhiteSpace(ApiKey) || Mode == "local";

    [JsonIgnore] public string ModeLabel => Mode switch
    {
        "local" => "本地模型",
        "builtin" => "内置离线",
        _ => "云端 OpenAI 兼容"
    };
}

public sealed class AiMessage
{
    [JsonPropertyName("role")] public string Role { get; set; } = "user";
    [JsonPropertyName("content")] public string Content { get; set; } = string.Empty;
}

/// <summary>Home Assistant 连接参数。</summary>
public sealed class HaConfig
{
    [JsonPropertyName("baseUrl")] public string BaseUrl { get; set; } = "http://homeassistant.local:8123";
    [JsonPropertyName("token")] public string Token { get; set; } = string.Empty;
    /// <summary>可选：云中转配置。配置后 HaClient 会走 Relay 转发，不需要 baseUrl 公网可达。</summary>
    [JsonPropertyName("relay")] public HaRelayConfig? Relay { get; set; }

    [JsonIgnore] public bool Configured => !string.IsNullOrWhiteSpace(BaseUrl) || Relay?.RelayUrl != null;

    [JsonIgnore] public string BaseLabel => string.IsNullOrWhiteSpace(BaseUrl) ? "未配置" : BaseUrl;

    [JsonIgnore] public bool UseRelay => Relay is { RelayUrl: not null, NodeIdOrToken: not null };
}

/// <summary>云中转 Relay 配置。</summary>
public sealed class HaRelayConfig
{
    /// <summary>Relay 服务器地址，如 https://relay.novaforge.app。</summary>
    [JsonPropertyName("relayUrl")] public string? RelayUrl { get; set; }
    /// <summary>HA 的 JWT token（payload.iss = nodeId）。</summary>
    [JsonPropertyName("haToken")] public string? HaToken { get; set; }
    /// <summary>可选：直接指定 nodeId（与 HaToken 二选一）。</summary>
    [JsonPropertyName("nodeId")] public string? NodeId { get; set; }
    /// <summary>可选：HA 的 Long-Lived Access Token，Edge 会自动注入 Authorization 头。</summary>
    [JsonPropertyName("haAccessToken")] public string? HaAccessToken { get; set; }
    /// <summary>Edge 名称，可选。</summary>
    [JsonPropertyName("name")] public string? Name { get; set; }

    [JsonIgnore] public string NodeIdOrToken =>
        !string.IsNullOrWhiteSpace(NodeId) ? NodeId :
        !string.IsNullOrWhiteSpace(HaToken) ? HaToken :
        string.Empty;
}

/// <summary>HA 实体摘要（只读展示用）。</summary>
public sealed partial class HaEntity
{
    [JsonPropertyName("entity_id")] public string EntityId { get; set; } = string.Empty;
    [JsonPropertyName("state")] public string State { get; set; } = string.Empty;
    [JsonPropertyName("last_changed")] public string? LastChanged { get; set; }

    [JsonIgnore] public string Domain => EntityId.Contains('.') ? EntityId.Split('.')[0] : string.Empty;

    [JsonIgnore] public string ShortState => State.Length > 24 ? State[..24] : State;
}

public sealed class HaSummary
{
    public bool Connected { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? Version { get; init; }
    public int EntityCount { get; init; }

    public static HaSummary Offline(string message) => new() { Message = message };
}

/// <summary>局域网网关快照（Electron 版 /api/* 服务）：只做读取展示。</summary>
public sealed class GatewayInfo
{
    public string BaseUrl { get; init; } = string.Empty;
    public bool Reachable { get; init; }
    public string? App { get; init; }
    public string? Version { get; init; }
    public string? Platform { get; init; }
    public string Message { get; init; } = string.Empty;

    [JsonIgnore] public string Headline => Reachable ? $"{App} {Version}" : "未发现本机网关";
}