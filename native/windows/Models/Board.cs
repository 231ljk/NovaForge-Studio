using System.Text.Json.Serialization;

namespace NovaForge.Windows.Models;

/// <summary>开发板。字段与 src\shared\types.ts 的 Board 一一对应。</summary>
public sealed class Board
{
    [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("vendor")] public string Vendor { get; set; } = string.Empty;

    /// <summary>esp32 / esp8266 / rp2040 / avr / linux-sbc</summary>
    [JsonPropertyName("family")] public string Family { get; set; } = "esp32";

    [JsonPropertyName("chip")] public string Chip { get; set; } = string.Empty;
    [JsonPropertyName("arch")] public string Arch { get; set; } = string.Empty;
    [JsonPropertyName("cores")] public int Cores { get; set; }
    [JsonPropertyName("clockMhz")] public int ClockMhz { get; set; }
    [JsonPropertyName("flashMB")] public double FlashMB { get; set; }
    [JsonPropertyName("psram")] public string? Psram { get; set; }

    /// <summary>serial / wifi / ble</summary>
    [JsonPropertyName("connectivity")] public List<string> Connectivity { get; set; } = new();

    /// <summary>esptool / uf2 / avrdude / ssh</summary>
    [JsonPropertyName("flashMethod")] public string FlashMethod { get; set; } = "esptool";

    [JsonPropertyName("fqbn")] public string? Fqbn { get; set; }
    [JsonPropertyName("coreId")] public string? CoreId { get; set; }
    [JsonPropertyName("bootloaderOffset")] public long? BootloaderOffset { get; set; }
    [JsonPropertyName("usb")] public string Usb { get; set; } = string.Empty;
    [JsonPropertyName("note")] public string Note { get; set; } = string.Empty;

    [JsonIgnore] public string FamilyLabel => Family switch
    {
        "esp32" => "ESP32 系列",
        "esp8266" => "ESP8266 系列",
        "rp2040" => "RP2040 / Pico",
        "avr" => "Arduino AVR",
        "linux-sbc" => "树莓派单板电脑",
        _ => Family
    };

    [JsonIgnore] public string ConnectivityLabel => string.Join(" · ", Connectivity.Select(c => c switch
    {
        "serial" => "串口",
        "wifi" => "Wi-Fi",
        "ble" => "蓝牙 BLE",
        _ => c
    }));

    [JsonIgnore] public string ClockLabel => ClockMhz >= 1000 ? $"{ClockMhz / 1000.0:0.#} GHz" : $"{ClockMhz} MHz";

    [JsonIgnore] public string FlashLabel => FlashMB <= 0 ? "无板载 Flash（Linux）" : $"{FlashMB:0.###} MB";

    [JsonIgnore] public string CoreLabel => FlashMethod switch
    {
        "esptool" => "esptool 烧录",
        "uf2" => "UF2 拖放烧录",
        "avrdude" => "avrdude 烧录",
        "ssh" => "SSH 部署",
        _ => FlashMethod
    };
}