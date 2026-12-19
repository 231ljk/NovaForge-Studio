using System.Text.Json.Serialization;
using NovaForge.Windows.Core;

namespace NovaForge.Windows.Models;

/// <summary>引脚分配（对应 src\shared\types.ts 的 PinAssignment）。</summary>
public sealed class PinAssignment
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("n");
    [JsonPropertyName("label")] public string Label { get; set; } = "板载LED";
    [JsonPropertyName("gpio")] public int Gpio { get; set; } = 2;

    /// <summary>input / output / input_pullup / pwm / adc</summary>
    [JsonPropertyName("mode")] public string Mode { get; set; } = "output";

    /// <summary>Home Assistant 实体类型：switch / binary_sensor / sensor</summary>
    [JsonPropertyName("haType")] public string HaType { get; set; } = "switch";
}

/// <summary>设备联网参数（对齐 Project.net）。</summary>
public sealed class NetworkConfig
{
    [JsonPropertyName("ssid")] public string Ssid { get; set; } = string.Empty;
    [JsonPropertyName("password")] public string Password { get; set; } = string.Empty;
    [JsonPropertyName("mqttHost")] public string MqttHost { get; set; } = "homeassistant.local";
    [JsonPropertyName("mqttPort")] public int MqttPort { get; set; } = 1883;
    [JsonPropertyName("mqttUser")] public string MqttUser { get; set; } = string.Empty;
    [JsonPropertyName("mqttPass")] public string MqttPass { get; set; } = string.Empty;
    [JsonPropertyName("mdns")] public string Mdns { get; set; } = string.Empty;
}

/// <summary>工程（对齐 Project）。Stage A 只做数据层持久化，编辑/编译页下一阶段实现。</summary>
public sealed class Project
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("n");
    [JsonPropertyName("name")] public string Name { get; set; } = "我的第一个设备";
    [JsonPropertyName("boardId")] public string BoardId { get; set; } = "esp32-devkit-v1";

    /// <summary>code / blocks</summary>
    [JsonPropertyName("mode")] public string Mode { get; set; } = "code";
    [JsonPropertyName("language")] public string Language { get; set; } = "arduino";
    [JsonPropertyName("code")] public string Code { get; set; } = string.Empty;
    [JsonPropertyName("blockXml")] public string BlockXml { get; set; } = string.Empty;
    [JsonPropertyName("generatedCode")] public string GeneratedCode { get; set; } = string.Empty;
    [JsonPropertyName("ctrlToken")] public string CtrlToken { get; set; } = string.Empty;
    [JsonPropertyName("pins")] public List<PinAssignment> Pins { get; set; } = new();
    [JsonPropertyName("net")] public NetworkConfig Net { get; set; } = new();
    [JsonPropertyName("createdAt")] public long CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    [JsonPropertyName("updatedAt")] public long UpdatedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    [JsonIgnore] public Board? Board => BoardLibrary.Get(BoardId);

    [JsonIgnore] public string ModeLabel => Mode == "blocks" ? "积木编程" : "代码编程";

    [JsonIgnore] public string UpdatedLabel =>
        DateTimeOffset.FromUnixTimeMilliseconds(UpdatedAt).LocalDateTime.ToString("MM-dd HH:mm");

    [JsonIgnore] public string BoardLabel => Board?.Name ?? BoardId;
}

/// <summary>设备：一台真实硬件（或本地烧录板）在桌面端的登记信息。</summary>
public sealed class Device : ObservableObject
{
    private bool _online;
    private string? _lastError;
    private int _timeoutSeconds = 3;
    private DateTimeOffset? _lastSeenAt;

    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("n");
    [JsonPropertyName("name")] public string Name { get; set; } = "新设备";
    [JsonPropertyName("boardId")] public string BoardId { get; set; } = "esp32-devkit-v1";

    /// <summary>serial：USB 直连；wifi：局域网 IP</summary>
    [JsonPropertyName("transport")] public string Transport { get; set; } = "serial";

    [JsonPropertyName("port")] public string Port { get; set; } = string.Empty;
    [JsonPropertyName("address")] public string Address { get; set; } = string.Empty;
    [JsonPropertyName("projectId")] public string? ProjectId { get; set; }
    [JsonPropertyName("note")] public string Note { get; set; } = string.Empty;
    [JsonPropertyName("createdAt")] public long CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    [JsonIgnore]
    public bool Online
    {
        get => _online;
        set
        {
            if (SetProperty(ref _online, value)) OnPropertyChanged(nameof(StatusLabel));
        }
    }

    [JsonIgnore]
    public string? LastError
    {
        get => _lastError;
        set
        {
            if (SetProperty(ref _lastError, value)) OnPropertyChanged(nameof(StatusLabel));
        }
    }

    [JsonIgnore] public Board? Board => BoardLibrary.Get(BoardId);
    [JsonIgnore] public string BoardLabel => Board?.Name ?? BoardId;
    [JsonIgnore] public string TransportLabel => Transport == "wifi" ? "Wi-Fi 局域网" : "USB 串口";

    [JsonIgnore]
    public string Endpoint => Transport == "wifi" ? (string.IsNullOrWhiteSpace(Address) ? "未填写 IP" : Address) :
        (string.IsNullOrWhiteSpace(Port) ? "未选择 COM 口" : Port);

    [JsonIgnore]
    public string StatusLabel => Online ? "在线" : (_lastError is null ? "离线" : $"离线 · {_lastError}");

    [JsonIgnore] public string LastSeenLabel => _lastSeenAt is DateTimeOffset seen
        ? seen.ToLocalTime().ToString("HH:mm:ss") + " 收到"
        : "尚无心跳";

    /// <summary>协议超时（秒），用于 HTTP 探测；串口探测忽略。</summary>
    [JsonPropertyName("timeoutSeconds")]
    public int TimeoutSeconds
    {
        get => _timeoutSeconds;
        set
        {
            if (!SetProperty(ref _timeoutSeconds, Math.Clamp(value, 1, 30))) return;
            OnPropertyChanged(nameof(TimeoutLabel));
        }
    }

    [JsonIgnore] public string TimeoutLabel => TimeoutSeconds + " 秒";

    [JsonIgnore]
    public DateTimeOffset? LastSeenAt
    {
        get => _lastSeenAt;
        set
        {
            if (!SetProperty(ref _lastSeenAt, value)) return;
            OnPropertyChanged(nameof(LastSeenLabel));
        }
    }

    [JsonIgnore] public string CreatedLabel => DateTimeOffset.FromUnixTimeMilliseconds(CreatedAt).LocalDateTime.ToString("yyyy-MM-dd");
}