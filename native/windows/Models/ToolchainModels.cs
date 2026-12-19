using System.Text.Json.Serialization;

namespace NovaForge.Windows.Models;

/// <summary>本机串口信息（对齐 src\shared\types.ts 的 SerialPortInfo）。</summary>
public sealed class SerialPortInfo
{
    [JsonPropertyName("path")] public string Path { get; set; } = string.Empty;
    [JsonPropertyName("manufacturer")] public string? Manufacturer { get; set; }
    [JsonPropertyName("friendlyName")] public string? FriendlyName { get; set; }
    [JsonPropertyName("vendorId")] public int? VendorId { get; set; }
    [JsonPropertyName("productId")] public int? ProductId { get; set; }
    [JsonPropertyName("usbMatch")] public string? UsbMatch { get; set; }

    /// <summary>常见 USB 转串口芯片识别结果，用于界面提示（不参与烧录决策）。</summary>
    [JsonIgnore]
    public string ChipHint
    {
        get
        {
            var name = (FriendlyName ?? string.Empty) + " " + (Manufacturer ?? string.Empty);
            if (VendorId == 0x10C4 || name.Contains("CP210", StringComparison.OrdinalIgnoreCase)) return "CP210x";
            if (VendorId == 0x1A86 || name.Contains("CH34", StringComparison.OrdinalIgnoreCase)) return "CH34x";
            if (name.Contains("FTDI", StringComparison.OrdinalIgnoreCase) || VendorId == 0x0403) return "FTDI";
            if (VendorId == 0x303A) return "ESP32 原生 USB";
            if (VendorId == 0x2E8A) return "RP2040 原生 USB";
            return "USB 串口";
        }
    }

    [JsonIgnore] public string Display => string.IsNullOrWhiteSpace(FriendlyName) ? Path : $"{Path} — {FriendlyName}";

    [JsonIgnore] public string Detail => ChipHint + (string.IsNullOrWhiteSpace(Manufacturer) ? "" : $"（{Manufacturer}）");
}

/// <summary>工具链状态（对齐 ToolchainStatus）。</summary>
public sealed class ToolchainStatus
{
    [JsonPropertyName("cliPath")] public string? CliPath { get; set; }
    [JsonPropertyName("cliVersion")] public string? CliVersion { get; set; }
    [JsonPropertyName("toolchainDir")] public string ToolchainDir { get; set; } = string.Empty;
    [JsonPropertyName("buildDir")] public string BuildDir { get; set; } = string.Empty;
    [JsonPropertyName("cores")] public List<string> Cores { get; set; } = new();
    [JsonPropertyName("esptoolPath")] public string? EsptoolPath { get; set; }
    [JsonPropertyName("platformioPath")] public string? PlatformioPath { get; set; }
    [JsonPropertyName("checkedAt")] public long CheckedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    [JsonIgnore] public bool Ready => !string.IsNullOrWhiteSpace(CliPath);

    [JsonIgnore]
    public string ReadyLabel => Ready ? "arduino-cli 就绪" : "未检测到 arduino-cli";

    [JsonIgnore]
    public string VersionLabel => string.IsNullOrWhiteSpace(CliVersion) ? "版本未知" : CliVersion;

    [JsonIgnore]
    public string CoresLabel => Cores.Count == 0 ? "未安装内核" : $"{Cores.Count} 个内核：{string.Join("、", Cores.Take(6))}";

    [JsonIgnore]
    public string CheckedLabel => DateTimeOffset.FromUnixTimeMilliseconds(CheckedAt).LocalDateTime.ToString("HH:mm:ss");

    [JsonIgnore] public string EsptoolLabel => string.IsNullOrWhiteSpace(EsptoolPath) ? "未检测到 esptool" : EsptoolPath;
}

/// <summary>编译/上传结果（对齐 BuildResult 的核心字段）。</summary>
public sealed class BuildResult
{
    public bool Success { get; init; }
    public string Output { get; init; } = string.Empty;
    public string? ArtifactPath { get; init; }
    public int DurationMs { get; init; }
    public string Summary => Success ? "编译成功" : "编译失败";
}