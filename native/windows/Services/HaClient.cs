using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using NovaForge.Windows.Models;

namespace NovaForge.Windows.Services;

/// <summary>
/// Home Assistant REST 客户端：GET /api/（版本）、GET /api/states（实体）。
/// 支持三种模式：
///   1. 直连（默认）：直接 fetch BaseUrl
///   2. 桌面网关代理：通过本机 NovaForge Studio Gateway /api/ha/proxy 转发
///   3. 云中转 Relay：POST RelayUrl/relay/proxy，Relay 找 Edge 节点代理到 HA
/// </summary>
public sealed class HaClient : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public HaConfig Config { get; set; } = new();

    private HttpClient Build(HttpClient? _ = null)
    {
        _http.DefaultRequestHeaders.Authorization = null;
        if (!string.IsNullOrWhiteSpace(Config.Token))
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Config.Token.Trim());
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("NovaForge-Studio-Native/1.0");
        return _http;
    }

    private string Url(string path)
    {
        var baseUrl = (Config.BaseUrl ?? string.Empty).Trim().TrimEnd('/');
        return string.IsNullOrWhiteSpace(baseUrl) ? string.Empty : baseUrl + path;
    }

    // —— 直连 ——

    public async Task<HaSummary> PingAsync(CancellationToken ct = default)
    {
        if (Config.UseRelay) return await PingViaRelayAsync(ct);

        var url = Url("/api/");
        if (string.IsNullOrWhiteSpace(url)) return HaSummary.Offline("尚未填写 Home Assistant 地址");

        try
        {
            using var response = await Build().GetAsync(url, ct).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return HaSummary.Offline($"HA 返回 {(int)response.StatusCode}：{Trim(body)}");

            using var doc = JsonDocument.Parse(body);
            var version = doc.RootElement.TryGetProperty("version", out var v) ? v.GetString() : null;
            var message = doc.RootElement.TryGetProperty("message", out var m) ? m.GetString() : null;
            return new HaSummary
            {
                Connected = true,
                Version = version,
                Message = string.IsNullOrWhiteSpace(message) ? "已连接 Home Assistant" : message
            };
        }
        catch (Exception ex)
        {
            Log.Error("连接 HA 失败", ex);
            return HaSummary.Offline($"连接失败：{ex.Message}");
        }
    }

    public async Task<(bool Ok, IReadOnlyList<HaEntity> Entities, string Message)> LoadStatesAsync(CancellationToken ct = default)
    {
        if (Config.UseRelay) return await LoadStatesViaRelayAsync(ct);

        var url = Url("/api/states");
        if (string.IsNullOrWhiteSpace(url)) return (false, Array.Empty<HaEntity>(), "尚未填写 Home Assistant 地址");
        if (string.IsNullOrWhiteSpace(Config.Token)) return (false, Array.Empty<HaEntity>(), "缺少长期访问令牌（Long-Lived Token）");

        try
        {
            using var response = await Build().GetAsync(url, ct).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return (false, Array.Empty<HaEntity>(), $"HA 返回 {(int)response.StatusCode}：{Trim(body)}");

            var list = JsonSerializer.Deserialize<List<HaEntity>>(body, JsonStore.Options) ?? new List<HaEntity>();
            return (true, list, $"读取到 {list.Count} 个实体");
        }
        catch (Exception ex)
        {
            Log.Error("读取 HA 实体失败", ex);
            return (false, Array.Empty<HaEntity>(), ex.Message);
        }
    }

    // —— 云中转 Relay ——

    /// <summary>通过云中转 Relay 代理任意 HA REST 调用。</summary>
    private async Task<RelayProxyResponse> CallViaRelayAsync(string path, string method = "GET", string? body = null, CancellationToken ct = default)
    {
        var relay = Config.Relay;
        if (relay?.RelayUrl == null) return new RelayProxyResponse { Ok = false, Error = "未配置 Relay" };

        var route = new Dictionary<string, string>();
        if (!string.IsNullOrWhiteSpace(relay.NodeId)) route["nodeId"] = relay.NodeId;
        else if (!string.IsNullOrWhiteSpace(relay.HaToken)) route["token"] = relay.HaToken;
        else return new RelayProxyResponse { Ok = false, Error = "Relay 配置缺少 nodeId 或 haToken" };

        // 构造请求头：HA Long-Lived Token 要么走 Config.Token，要么走 Relay.HaAccessToken
        var haHeaders = new Dictionary<string, string>();
        if (!string.IsNullOrWhiteSpace(Config.Token)) haHeaders["Authorization"] = "Bearer " + Config.Token.Trim();
        else if (!string.IsNullOrWhiteSpace(relay.HaAccessToken)) haHeaders["Authorization"] = "Bearer " + relay.HaAccessToken.Trim();

        var relayUrl = relay.RelayUrl.TrimEnd('/') + "/relay/proxy";
        var payload = new
        {
            route,
            path,
            method,
            headers = haHeaders,
            body,
            timeoutMs = 15000
        };

        try
        {
            var json = JsonSerializer.Serialize(payload, JsonStore.Options);
            using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
            using var response = await _http.PostAsync(relayUrl, content, ct).ConfigureAwait(false);
            var respBody = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
                return new RelayProxyResponse { Ok = false, Error = $"Relay 返回 {(int)response.StatusCode}: {Trim(respBody)}" };

            // Relay 返回 { ok, nodeId, status, body, headers, error? }
            using var doc = JsonDocument.Parse(respBody);
            var ok = doc.RootElement.TryGetProperty("ok", out var okEl) && okEl.GetBoolean();
            var status = doc.RootElement.TryGetProperty("status", out var sEl) ? sEl.GetInt32() : 0;
            var rBody = doc.RootElement.TryGetProperty("body", out var bEl) ? bEl.GetString() : string.Empty;
            var err = doc.RootElement.TryGetProperty("error", out var eEl) ? eEl.GetString() : null;
            return new RelayProxyResponse { Ok = ok, Status = status, Body = rBody, Error = err };
        }
        catch (Exception ex)
        {
            Log.Error("Relay 代理请求失败", ex);
            return new RelayProxyResponse { Ok = false, Error = ex.Message };
        }
    }

    private async Task<HaSummary> PingViaRelayAsync(CancellationToken ct)
    {
        var resp = await CallViaRelayAsync("/api/", "GET", null, ct);
        if (!resp.Ok) return HaSummary.Offline($"Relay: {resp.Error ?? "请求失败"}");
        if (resp.Status is 0 or >= 500) return HaSummary.Offline($"Relay 状态码 {resp.Status}");

        try
        {
            using var doc = JsonDocument.Parse(resp.Body ?? "{}");
            var version = doc.RootElement.TryGetProperty("version", out var v) ? v.GetString() : null;
            var message = doc.RootElement.TryGetProperty("message", out var m) ? m.GetString() : null;
            return new HaSummary
            {
                Connected = true,
                Version = version,
                Message = string.IsNullOrWhiteSpace(message) ? $"云中转已连接（nodeId={Config.Relay?.NodeId ?? "?"}）" : message
            };
        }
        catch
        {
            return new HaSummary { Connected = resp.Status < 400, Message = $"云中转 HTTP {resp.Status}" };
        }
    }

    private async Task<(bool Ok, IReadOnlyList<HaEntity> Entities, string Message)> LoadStatesViaRelayAsync(CancellationToken ct)
    {
        var resp = await CallViaRelayAsync("/api/states", "GET", null, ct);
        if (!resp.Ok) return (false, Array.Empty<HaEntity>(), $"Relay: {resp.Error ?? "请求失败"}");
        if (resp.Status >= 400) return (false, Array.Empty<HaEntity>(), $"HA 返回 HTTP {resp.Status}");

        try
        {
            var list = JsonSerializer.Deserialize<List<HaEntity>>(resp.Body ?? "[]", JsonStore.Options) ?? new List<HaEntity>();
            return (true, list, $"云中转读取到 {list.Count} 个实体");
        }
        catch (Exception ex)
        {
            return (false, Array.Empty<HaEntity>(), $"Relay 解析失败：{ex.Message}");
        }
    }

    public static string Trim(string text) => text.Length <= 140 ? text.Replace('\n', ' ') : text[..140].Replace('\n', ' ') + "…";

    public void Dispose() => _http.Dispose();

    // —— 内部模型 ——

    private sealed class RelayProxyResponse
    {
        public bool Ok { get; init; }
        public int Status { get; init; }
        public string Body { get; init; } = string.Empty;
        public string? Error { get; init; }
    }
}
