using System.Text;
using NovaForge.Windows.Models;

namespace NovaForge.Windows.Services;

/// <summary>烧录参数：芯片、波特率、flash 模式/频率/容量、端口。界面允许覆盖，默认按板卡推导。</summary>
public sealed class FlashOptions
{
    public string Port { get; set; } = string.Empty;
    public int Baud { get; set; } = 921600;
    public string? ChipOverride { get; set; }
    public string? FlashSizeOverride { get; set; }
    public string FlashMode { get; set; } = "dio";
    public string FlashFreq { get; set; } = "40m";
}

/// <summary>一次烧录计划：参数、可复制的 esptool 命令行、以及本阶段能否真正自动执行。</summary>
public sealed class FlashPlan
{
    public string Chip { get; set; } = "esp32";
    public string FlashSize { get; set; } = "4MB";
    public string FlashMode { get; set; } = "dio";
    public string FlashFreq { get; set; } = "40m";
    public int Baud { get; set; } = 921600;
    public string Port { get; set; } = "COMx";
    public int BootloaderOffset { get; set; }
    public string Artifact { get; set; } = "firmware.bin";
    public string Command { get; set; } = string.Empty;
    public string Notes { get; set; } = string.Empty;
}

/// <summary>
/// 烧录参数生成器：与 Electron 版 shared/flash.ts 对齐（chip / baud / flash mode / size /
/// bootloader offset），但**不伪造成功**——真实执行仍走 arduino-cli upload；
/// 没有 arduino-cli 时把 esptool 命令行给用户，界面上标注“需手动执行”。
/// </summary>
public static class FlashPlanner
{
    public static FlashPlan Build(Project project, FlashOptions options)
    {
        var board = project.Board ?? BoardLibrary.Get(project.BoardId);
        var chip = string.IsNullOrWhiteSpace(options.ChipOverride)
            ? MapChip(board?.Chip)
            : options.ChipOverride!.Trim();

        var plan = new FlashPlan
        {
            Chip = chip,
            FlashSize = string.IsNullOrWhiteSpace(options.FlashSizeOverride)
                ? MapFlashSize(board?.FlashMB)
                : options.FlashSizeOverride!.Trim(),
            FlashMode = string.IsNullOrWhiteSpace(options.FlashMode) ? "dio" : options.FlashMode,
            FlashFreq = string.IsNullOrWhiteSpace(options.FlashFreq) ? "40m" : options.FlashFreq,
            Baud = options.Baud > 0 ? options.Baud : 921600,
            Port = string.IsNullOrWhiteSpace(options.Port) ? "COMx" : options.Port,
            BootloaderOffset = (int)(board?.BootloaderOffset ?? 0L),
            Artifact = "firmware.bin"
        };

        var builder = new StringBuilder();
        builder.Append("esptool.py --chip ").Append(plan.Chip)
            .Append(" --port ").Append(plan.Port)
            .Append(" --baud ").Append(plan.Baud)
            .Append(" --before default_reset --after hard_reset write_flash")
            .Append(" --flash_mode ").Append(plan.FlashMode)
            .Append(" --flash_freq ").Append(plan.FlashFreq)
            .Append(" --flash_size ").Append(plan.FlashSize)
            .Append(" 0x").Append(plan.BootloaderOffset.ToString("x")).Append(" ").Append(plan.Artifact);
        plan.Command = builder.ToString();

        plan.Notes = board?.FlashMethod switch
        {
            "uf2" => "该板支持 UF2 拖放烧录：arduino-cli 上传后可直接复制 .uf2 到 RPI-RP2 磁盘。",
            "avrdude" => "AVR 板卡使用 avrdude，本阶段仍由 arduino-cli upload 调起；上面的 esptool 命令行仅供参考。",
            "ssh" => "Linux 单板没有 flash 流程，请用 SSH 部署；上面的命令无意义。",
            _ => "端口请先关闭串口监视器，否则 esptool 打不开端口。"
        };
        return plan;
    }

    public static string MapChip(string? chip)
    {
        var text = (chip ?? string.Empty).ToLowerInvariant();
        if (text.Contains("esp32-s3") || text.Contains("s3")) return "esp32s3";
        if (text.Contains("esp32-s2") || text.Contains("s2")) return "esp32s2";
        if (text.Contains("esp32-c3") || text.Contains("c3")) return "esp32c3";
        if (text.Contains("esp32-c6") || text.Contains("c6")) return "esp32c6";
        if (text.Contains("esp32-h2") || text.Contains("h2")) return "esp32h2";
        if (text.Contains("esp32-p4") || text.Contains("p4")) return "esp32p4";
        if (text.Contains("8266")) return "esp8266";
        if (text.Contains("rp2040") || text.Contains("pico")) return "rp2040";
        if (text.Contains("avr") || text.Contains("atmega") || text.Contains("328")) return "avr";
        return "esp32";
    }

    public static string MapFlashSize(double? flashMB) => (flashMB ?? 0) switch
    {
        >= 16 => "16MB",
        >= 8 => "8MB",
        >= 4 => "4MB",
        >= 2 => "2MB",
        >= 1 => "1MB",
        > 0 => "512KB",
        _ => "detect"
    };

    public static string ChipFamily(string chip) =>
        chip == "esp8266" ? "ESP8266" : chip == "avr" ? "AVR" : chip == "rp2040" ? "RP2040" : "ESP32 系列";
}