using NovaForge.Windows.Models;

namespace NovaForge.Windows.Services;

/// <summary>单个引脚的可用能力。控制页据此决定按钮、滑杆、输入监视是否可用。</summary>
public sealed class PinCapability
{
    public PinCapability(int gpio, bool digital, bool pwm, bool adc, string note = "")
    {
        Gpio = gpio;
        Digital = digital;
        Pwm = pwm;
        Adc = adc;
        Note = note;
    }

    public int Gpio { get; }
    public bool Digital { get; }
    public bool Pwm { get; }
    public bool Adc { get; }
    public string Note { get; }

    public string Label => $"GPIO {Gpio}";

    public string CapabilityLabel
    {
        get
        {
            var parts = new List<string>();
            if (Digital) parts.Add("数字");
            if (Pwm) parts.Add("PWM");
            if (Adc) parts.Add("ADC");
            if (parts.Count == 0) parts.Add(Note.Length > 0 ? Note : "不可用");
            return string.Join(" / ", parts);
        }
    }

    public string Hint => Note.Length > 0 ? Note : CapabilityLabel;
}

/// <summary>
/// 板卡引脚能力表。Electron 版由 BoardPinMap 维护，这里按 family 给一份保守清单：
/// 只列能安全上电的 IO，不含 flash 专用的 GPIO6~11，也不假装支持 DAC。
/// </summary>
public static class BoardPins
{
    private static readonly int[] Esp32Pins = { 2, 4, 5, 12, 13, 14, 15, 16, 17, 18, 19, 21, 22, 23, 25, 26, 27, 32, 33, 34, 35, 36, 39 };

    public static IReadOnlyList<PinCapability> Get(Board? board)
    {
        var family = board?.Family ?? "esp32";
        return family switch
        {
            "esp8266" => new[] { 2, 4, 5, 12, 13, 14, 15, 16 }.Select(g => new PinCapability(g,
                true, g != 16, g == 17, g == 16 ? "GPIO16 仅支持数字输入/输出" : "")).ToList(),
            "avr" => Enumerable.Range(0, 14).Select(g => new PinCapability(g, true, g is 3 or 5 or 6 or 9 or 10 or 11,
                g is 14 or 15 or 16 or 17 or 18 or 19, g >= 14 ? "模拟输入 A" + (g - 14) : "")).ToList(),
            "rp2040" => Enumerable.Range(0, 23).Select(g => new PinCapability(g, true, true, g <= 2,
                g <= 2 ? "ADC" + g : "")).ToList(),
            "linux-sbc" => new[] { 2, 3, 4, 5, 6, 12, 13, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27 }
                .Select(g => new PinCapability(g, true, g is not (2 or 3), false, "BCM 编号，无模拟输入")).ToList(),
            _ => Esp32Pins.Select(g => new PinCapability(g, true, true, g is >= 32 and <= 39,
                g is 34 or 35 or 36 or 39 ? "仅输入，无内部上拉" : "")).ToList()
        };
    }

    /// <summary>板载 LED 常见引脚：ESP32/ESP8266 是 2，AVR 是 13，RP2040 默认 25。</summary>
    public static int DefaultLedGpio(Board? board) => (board?.Family) switch
    {
        "avr" => 13,
        "rp2040" => 25,
        _ => 2
    };

    public static int ClampGpio(Board? board, int gpio)
    {
        var list = Get(board);
        return list.Any(p => p.Gpio == gpio) ? gpio : list[0].Gpio;
    }
}