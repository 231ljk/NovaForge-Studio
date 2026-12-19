using System.Text.Json.Serialization;

namespace NovaForge.Windows.Models;

/// <summary>本机设置。落盘 %APPDATA%\NovaForge Studio\settings.json。</summary>
public sealed class AppSettings
{
    /// <summary>light / dark</summary>
    [JsonPropertyName("theme")] public string Theme { get; set; } = "light";

    [JsonPropertyName("arduinoCliPath")] public string? ArduinoCliPath { get; set; }
    [JsonPropertyName("esptoolPath")] public string? EsptoolPath { get; set; }
    [JsonPropertyName("platformioPath")] public string? PlatformioPath { get; set; }

    /// <summary>最近一次登录邮箱，仅用于回填输入框。</summary>
    [JsonPropertyName("lastEmail")] public string? LastEmail { get; set; }

    /// <summary>启动时自动恢复上次会话（账号仍有效才恢复）。</summary>
    [JsonPropertyName("rememberSession")] public bool RememberSession { get; set; } = true;

    [JsonPropertyName("baudRate")] public int BaudRate { get; set; } = 115200;
    [JsonPropertyName("serialAutoRefresh")] public bool SerialAutoRefresh { get; set; } = true;
}