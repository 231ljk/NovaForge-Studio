using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using NovaForge.Windows.Models;

namespace NovaForge.Windows.Services;

/// <summary>
/// 本机网关客户端（Electron 版 gateway 服务端口 18700 起）。
/// Electron 桌面端与原生 WPF 端可以同时跑：只要网关还活着，原生版就能读到它的项目/端口信息。
/// </summary>
public sealed class GatewayClient : IDisposable
{
    private const int PortBase = 18700;
    private const int PortScan = 10;

    private readonly HttpClient _http;

    public GatewayClient()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(1200) };
    }

    public string? BaseUrl { get; private set; }

    public async Task<GatewayInfo> ProbeAsync(CancellationToken ct = default)
    {
        if (BaseUrl is not null)
        {
            var again = await TryInfoAsync(BaseUrl, ct).ConfigureAwait(false);
            if (again.Reachable) return again;
            BaseUrl = null;
        }

        for (var port = PortBase; port < PortBase + PortScan; port++)
        {
            var candidate = $"http://127.0.0.1:{port}";
            var info = await TryInfoAsync(candidate, ct).ConfigureAwait(false);
            if (!info.Reachable) continue;
            BaseUrl = candidate;
            return info;
        }

        return new GatewayInfo { Reachable = false, Message = $"本机 {PortBase}-{PortBase + PortScan - 1} 端口未发现 NovaForge 网关" };
    }

    public async Task<IReadOnlyList<Project>> GetProjectsAsync(CancellationToken ct = default)
    {
        if (BaseUrl is null) return Array.Empty<Project>();
        try
        {
            using var doc = JsonDocument.Parse(await _http.GetStringAsync(BaseUrl + "/api/projects", ct).ConfigureAwait(false));
            if (!doc.RootElement.TryGetProperty("projects", out var arr) || arr.ValueKind != JsonValueKind.Array)
                return Array.Empty<Project>();
            return JsonSerializer.Deserialize<List<Project>>(arr.GetRawText(), JsonStore.Options) ?? new List<Project>();
        }
        catch (Exception ex)
        {
            Log.Error("读取网关项目失败", ex);
            return Array.Empty<Project>();
        }
    }

    private async Task<GatewayInfo> TryInfoAsync(string baseUrl, CancellationToken ct)
    {
        try
        {
            using var response = await _http.GetAsync(baseUrl + "/api/info", ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return new GatewayInfo { Reachable = false, Message = $"{baseUrl} 返回 {(int)response.StatusCode}" };

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            var root = json.RootElement;
            return new GatewayInfo
            {
                BaseUrl = baseUrl,
                Reachable = true,
                App = GetString(root, "app") ?? GetString(root, "name") ?? "NovaForge Studio",
                Version = GetString(root, "version"),
                Platform = GetString(root, "platform"),
                Message = "已连接本机桌面端网关"
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            return new GatewayInfo { Reachable = false, Message = $"{baseUrl} 无响应" };
        }
        catch (Exception ex)
        {
            Log.Error($"探测网关 {baseUrl} 失败", ex);
            return new GatewayInfo { Reachable = false, Message = ex.Message };
        }
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public void Dispose() => _http.Dispose();
}