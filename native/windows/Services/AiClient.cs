using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using NovaForge.Windows.Models;

namespace NovaForge.Windows.Services;

/// <summary>
/// AI 客户端：OpenAI 兼容的 /chat/completions。云端与本地模型走同一协议，
/// Mode=local 时把 BaseUrl 指向本地推理服务即可，无需为本地模型另写分支。
/// 未配置 Key 时明确返回“未配置”，不编造回答。
/// </summary>
public sealed class AiClient : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(90) };

    public AiConfig Config { get; set; } = new();

    public async Task<(bool Ok, string Text)> ChatAsync(IReadOnlyList<AiMessage> messages, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(Config.BaseUrl))
            return (false, "未填写 API 地址（设置 → AI）");
        if (string.IsNullOrWhiteSpace(Config.ApiKey) && !Config.BaseUrl.StartsWith("http://127.0.0.1", StringComparison.OrdinalIgnoreCase) &&
            !Config.BaseUrl.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase))
            return (false, "未填写 API Key（设置 → AI）");

        var url = Config.BaseUrl.TrimEnd('/') + "/chat/completions";
        var body = new
        {
            model = string.IsNullOrWhiteSpace(Config.Model) ? "gpt-4o-mini" : Config.Model,
            messages = messages.Select(m => new { role = m.Role, content = m.Content }).ToArray(),
            temperature = 0.3
        };

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
            if (!string.IsNullOrWhiteSpace(Config.ApiKey))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Config.ApiKey.Trim());

            using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
            var raw = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return (false, $"AI 接口返回 {(int)response.StatusCode}：{Trim(raw)}");

            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array &&
                choices.GetArrayLength() > 0)
            {
                var first = choices[0];
                if (first.TryGetProperty("message", out var message) &&
                    message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
                    return (true, content.GetString() ?? string.Empty);
            }

            return (false, "AI 接口未返回 choices 内容：" + Trim(raw));
        }
        catch (Exception ex)
        {
            Log.Error("AI 请求失败", ex);
            return (false, $"请求失败：{ex.Message}");
        }
    }

    private static string Trim(string text) => text.Length <= 200 ? text : text[..200] + "…";

    public void Dispose() => _http.Dispose();
}