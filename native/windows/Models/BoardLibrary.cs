namespace NovaForge.Windows.Models;

/// <summary>
/// 板卡库。数据与 src\shared\boards.ts 的 BOARDS 逐条对齐（只读参考，不修改 src），
/// 保证桌面原生版与 Electron 版给出完全一致的型号清单。
/// </summary>
public static class BoardLibrary
{
    public const string Esp32Core = "esp32:esp32";
    public const string Rp2040Core = "rp2040:rp2040";
    public const string AvrCore = "arduino:avr";
    public const string Esp8266Core = "esp8266:esp8266";

    public static readonly Dictionary<string, string> IndexUrls = new()
    {
        [Esp32Core] = "https://espressif.github.io/arduino-esp32/package_esp32_index.json",
        [Esp8266Core] = "https://arduino.esp8266.com/stable/package_esp8266com_index.json",
        [Rp2040Core] =
            "https://github.com/earlephilhower/arduino-pico/releases/download/global/package_rp2040_index.json"
    };

    public static readonly IReadOnlyList<Board> Boards = new List<Board>
    {
        new()
        {
            Id = "esp32-devkit-v1", Name = "ESP32 DevKit V1 (DOIT)", Vendor = "Espressif",
            Family = "esp32", Chip = "ESP32-D0WDQ6", Arch = "Xtensa LX6", Cores = 2, ClockMhz = 240, FlashMB = 4,
            Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:esp32doit-devkit-v1", CoreId = Esp32Core, BootloaderOffset = 0x1000,
            Usb = "micro-USB（CP2102）", Note = "最普及的 ESP32 入门板，双核 240MHz，板载 LED 通常接 GPIO2。"
        },
        new()
        {
            Id = "esp32-dev-module", Name = "ESP32 Dev Module (WROOM-32)", Vendor = "Espressif",
            Family = "esp32", Chip = "ESP32-WROOM-32", Arch = "Xtensa LX6", Cores = 2, ClockMhz = 240, FlashMB = 4,
            Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:esp32dev", CoreId = Esp32Core, BootloaderOffset = 0x1000,
            Usb = "micro-USB（CH340/CP2102）", Note = "通用 ESP32 开发板配置，适合大部分 WROOM-32 模组。"
        },
        new()
        {
            Id = "nodemcu-32s", Name = "NodeMCU-32S", Vendor = "Espressif",
            Family = "esp32", Chip = "ESP32-WROOM-32", Arch = "Xtensa LX6", Cores = 2, ClockMhz = 240, FlashMB = 4,
            Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:nodemcu-32s", CoreId = Esp32Core, BootloaderOffset = 0x1000,
            Usb = "micro-USB（CP2102）", Note = "经典 NodeMCU 外形，引脚与 DevKit 基本一致。"
        },
        new()
        {
            Id = "esp32-s3-devkitc-1", Name = "ESP32-S3-DevKitC-1", Vendor = "Espressif",
            Family = "esp32", Chip = "ESP32-S3", Arch = "Xtensa LX7", Cores = 2, ClockMhz = 240, FlashMB = 8,
            Psram = "8MB Octal PSRAM（N8R8 版本）",
            Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:esp32s3", CoreId = Esp32Core, BootloaderOffset = 0x1000,
            Usb = "USB-C（原生 USB / UART 双口）", Note = "支持原生 USB-CDC 与 USB-JTAG，AI 与摄像头项目首选。"
        },
        new()
        {
            Id = "esp32-c3-devkitm-1", Name = "ESP32-C3-DevKitM-1", Vendor = "Espressif",
            Family = "esp32", Chip = "ESP32-C3", Arch = "RISC-V", Cores = 1, ClockMhz = 160, FlashMB = 4,
            Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:esp32c3", CoreId = Esp32Core, BootloaderOffset = 0x0,
            Usb = "USB-C（原生 USB-Serial-JTAG）", Note = "RISC-V 单核低成本方案，原生 USB 无需串口芯片。"
        },
        new()
        {
            Id = "esp32-c6-devkitc-1", Name = "ESP32-C6-DevKitC-1", Vendor = "Espressif",
            Family = "esp32", Chip = "ESP32-C6", Arch = "RISC-V", Cores = 2, ClockMhz = 160, FlashMB = 8,
            Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:esp32c6", CoreId = Esp32Core, BootloaderOffset = 0x0,
            Usb = "USB-C（原生 USB）", Note = "支持 Wi-Fi 6、Thread/Zigbee 与 BLE 5，适合智能家居中枢。"
        },
        new()
        {
            Id = "esp32-s2-saola-1", Name = "ESP32-S2-Saola-1", Vendor = "Espressif",
            Family = "esp32", Chip = "ESP32-S2", Arch = "Xtensa LX7", Cores = 1, ClockMhz = 240, FlashMB = 4,
            Connectivity = new() { "serial", "wifi" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:esp32s2", CoreId = Esp32Core, BootloaderOffset = 0x0,
            Usb = "USB-C / micro-USB", Note = "单核带原生 USB，无蓝牙。"
        },
        new()
        {
            Id = "esp32-h2-devkitm-1", Name = "ESP32-H2-DevKitM-1", Vendor = "Espressif",
            Family = "esp32", Chip = "ESP32-H2", Arch = "RISC-V", Cores = 1, ClockMhz = 96, FlashMB = 4,
            Connectivity = new() { "serial", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:esp32h2", CoreId = Esp32Core, BootloaderOffset = 0x0,
            Usb = "USB-C（原生 USB）", Note = "无 Wi-Fi，定位 Thread/Zigbee 与 BLE 网关。"
        },
        new()
        {
            Id = "esp32-cam", Name = "ESP32-CAM (AI Thinker)", Vendor = "Espressif",
            Family = "esp32", Chip = "ESP32-S 摄像头模组", Arch = "Xtensa LX6", Cores = 2, ClockMhz = 240,
            FlashMB = 4, Psram = "4MB PSRAM",
            Connectivity = new() { "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:esp32cam", CoreId = Esp32Core, BootloaderOffset = 0x1000,
            Usb = "无板载 USB，需 USB-TTL 转接（GPIO0 拉低烧录）",
            Note = "摄像头项目专用，烧录需外接 USB-TTL 并使用 5V 供电。"
        },
        new()
        {
            Id = "pico", Name = "Raspberry Pi Pico", Vendor = "Raspberry Pi",
            Family = "rp2040", Chip = "RP2040", Arch = "ARM Cortex-M0+ x2", Cores = 2, ClockMhz = 133, FlashMB = 2,
            Connectivity = new() { "serial" }, FlashMethod = "uf2",
            Fqbn = "rp2040:rp2040:rpipico", CoreId = Rp2040Core, BootloaderOffset = 0,
            Usb = "micro-USB", Note = "双核 133MHz，按住 BOOTSEL 上电进入 UF2 拖放烧录模式。"
        },
        new()
        {
            Id = "pico-w", Name = "Raspberry Pi Pico W", Vendor = "Raspberry Pi",
            Family = "rp2040", Chip = "RP2040 + CYW43439", Arch = "ARM Cortex-M0+ x2", Cores = 2, ClockMhz = 133,
            FlashMB = 2, Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "uf2",
            Fqbn = "rp2040:rp2040:rpipicow", CoreId = Rp2040Core, BootloaderOffset = 0,
            Usb = "micro-USB", Note = "带 2.4GHz Wi-Fi 与 BLE 的 Pico，Wi-Fi 代码需使用 Arduino-Pico 核心。"
        },
        new()
        {
            Id = "pico-2", Name = "Raspberry Pi Pico 2", Vendor = "Raspberry Pi",
            Family = "rp2040", Chip = "RP2350", Arch = "ARM Cortex-M33 / Hazard3 RISC-V", Cores = 2, ClockMhz = 150,
            FlashMB = 4, Connectivity = new() { "serial" }, FlashMethod = "uf2",
            Fqbn = "rp2040:rp2040:rpipico2", CoreId = Rp2040Core, BootloaderOffset = 0,
            Usb = "micro-USB", Note = "RP2350 双架构，需使用支持 Pico 2 的 Arduino-Pico 核心版本。"
        },
        new()
        {
            Id = "pico-2-w", Name = "Raspberry Pi Pico 2 W", Vendor = "Raspberry Pi",
            Family = "rp2040", Chip = "RP2350 + CYW43439", Arch = "ARM Cortex-M33", Cores = 2, ClockMhz = 150,
            FlashMB = 4, Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "uf2",
            Fqbn = "rp2040:rp2040:rpipico2w", CoreId = Rp2040Core, BootloaderOffset = 0,
            Usb = "micro-USB", Note = "Pico 2 无线版。"
        },
        new()
        {
            Id = "pico-h", Name = "Raspberry Pi Pico H", Vendor = "Raspberry Pi",
            Family = "rp2040", Chip = "RP2040", Arch = "ARM Cortex-M0+ x2", Cores = 2, ClockMhz = 133, FlashMB = 2,
            Connectivity = new() { "serial" }, FlashMethod = "uf2",
            Fqbn = "rp2040:rp2040:rpipicoh", CoreId = Rp2040Core, BootloaderOffset = 0,
            Usb = "micro-USB（预焊排针）", Note = "Pico H：出厂预焊排针并带调试探针接口。"
        },
        new()
        {
            Id = "pico-wh", Name = "Raspberry Pi Pico WH", Vendor = "Raspberry Pi",
            Family = "rp2040", Chip = "RP2040 + CYW43439", Arch = "ARM Cortex-M0+ x2", Cores = 2, ClockMhz = 133,
            FlashMB = 2, Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "uf2",
            Fqbn = "rp2040:rp2040:rpipicowh", CoreId = Rp2040Core, BootloaderOffset = 0,
            Usb = "micro-USB（预焊排针）", Note = "Pico WH：预焊排针 + 无线。"
        },
        new()
        {
            Id = "feather-rp2040", Name = "Adafruit Feather RP2040", Vendor = "Adafruit",
            Family = "rp2040", Chip = "RP2040", Arch = "ARM Cortex-M0+ x2", Cores = 2, ClockMhz = 133, FlashMB = 8,
            Connectivity = new() { "serial" }, FlashMethod = "uf2",
            Fqbn = "rp2040:rp2040:adafruit_feather", CoreId = Rp2040Core, BootloaderOffset = 0,
            Usb = "USB-C", Note = "Feather 生态 RP2040 板，8MB Flash，支持 STEMMA 外设。"
        },
        new()
        {
            Id = "kb2040", Name = "Adafruit KB2040", Vendor = "Adafruit",
            Family = "rp2040", Chip = "RP2040", Arch = "ARM Cortex-M0+ x2", Cores = 2, ClockMhz = 133, FlashMB = 8,
            Connectivity = new() { "serial" }, FlashMethod = "uf2",
            Fqbn = "rp2040:rp2040:kb2040", CoreId = Rp2040Core, BootloaderOffset = 0,
            Usb = "USB-C（Kailh 热插拔键盘轴座）", Note = "键盘专用板：Kailh 轴座 + NeoPixel，做客制化键盘首选。"
        },
        new()
        {
            Id = "xiao-rp2040", Name = "Seeed XIAO RP2040", Vendor = "Seeed",
            Family = "rp2040", Chip = "RP2040", Arch = "ARM Cortex-M0+ x2", Cores = 2, ClockMhz = 133, FlashMB = 2,
            Connectivity = new() { "serial" }, FlashMethod = "uf2",
            Fqbn = "rp2040:rp2040:seeed_xiao_rp2040", CoreId = Rp2040Core, BootloaderOffset = 0,
            Usb = "USB-C", Note = "拇指大小的 XIAO 系列，带焊盘可直插面包板。"
        },
        new()
        {
            Id = "d1-mini32", Name = "WEMOS D1 Mini ESP32", Vendor = "WEMOS",
            Family = "esp32", Chip = "ESP32-WROOM-32", Arch = "Xtensa LX6", Cores = 2, ClockMhz = 240, FlashMB = 4,
            Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:d1_mini32", CoreId = Esp32Core, BootloaderOffset = 0x1000,
            Usb = "micro-USB（CH340）", Note = "迷你外形的经典 ESP32 板，适合空间受限的 DIY 项目。"
        },
        new()
        {
            Id = "lolin32", Name = "LOLIN32 (WEMOS)", Vendor = "WEMOS",
            Family = "esp32", Chip = "ESP32-WROOM-32", Arch = "Xtensa LX6", Cores = 2, ClockMhz = 240, FlashMB = 4,
            Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:lolin32", CoreId = Esp32Core, BootloaderOffset = 0x1000,
            Usb = "micro-USB（CP2102）", Note = "带电池接口的 LOLIN 系列开发板。"
        },
        new()
        {
            Id = "ttgo-t-display", Name = "TTGO T-Display", Vendor = "LILYGO",
            Family = "esp32", Chip = "ESP32-PICO-D4", Arch = "Xtensa LX6", Cores = 2, ClockMhz = 240, FlashMB = 4,
            Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:ttgo-t-display", CoreId = Esp32Core, BootloaderOffset = 0x1000,
            Usb = "USB-C", Note = "板载 1.14 寸 TFT 彩屏，屏幕与按键已接好，适合直接显示项目。"
        },
        new()
        {
            Id = "m5stack-core", Name = "M5Stack Core ESP32", Vendor = "M5Stack",
            Family = "esp32", Chip = "ESP32-WROOM-32", Arch = "Xtensa LX6", Cores = 2, ClockMhz = 240, FlashMB = 4,
            Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:m5stack-core-esp32", CoreId = Esp32Core, BootloaderOffset = 0x1000,
            Usb = "USB-C", Note = "积木式模块化主机，自带 1.14 寸 TFT 与三个按键。"
        },
        new()
        {
            Id = "m5stick-c-plus", Name = "M5StickC Plus", Vendor = "M5Stack",
            Family = "esp32", Chip = "ESP32-PICO", Arch = "Xtensa LX6", Cores = 2, ClockMhz = 240, FlashMB = 4,
            Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:m5stick-c-plus", CoreId = Esp32Core, BootloaderOffset = 0x1000,
            Usb = "USB-C", Note = "口袋主机：彩屏 + IMU + 红外 + 电池，穿戴与遥控实验利器。"
        },
        new()
        {
            Id = "esp32-s3-box", Name = "ESP32-S3-BOX", Vendor = "Espressif",
            Family = "esp32", Chip = "ESP32-S3", Arch = "Xtensa LX7", Cores = 2, ClockMhz = 240, FlashMB = 16,
            Psram = "8MB Octal PSRAM", Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:esp32s3box", CoreId = Esp32Core, BootloaderOffset = 0x1000,
            Usb = "USB-C", Note = "官方 AI 语音/屏幕开发套件：触屏 + 麦克风阵列 + 扬声器。"
        },
        new()
        {
            Id = "feather-esp32", Name = "Adafruit Feather ESP32", Vendor = "Adafruit",
            Family = "esp32", Chip = "ESP32-WROOM-32", Arch = "Xtensa LX6", Cores = 2, ClockMhz = 240, FlashMB = 4,
            Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:featheresp32", CoreId = Esp32Core, BootloaderOffset = 0x1000,
            Usb = "micro-USB", Note = "Feather 生态标准板，可叠插大量扩展板。"
        },
        new()
        {
            Id = "esp32-thing", Name = "SparkFun ESP32 Thing", Vendor = "SparkFun",
            Family = "esp32", Chip = "ESP32-WROOM-32", Arch = "Xtensa LX6", Cores = 2, ClockMhz = 240, FlashMB = 4,
            Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:esp32thing", CoreId = Esp32Core, BootloaderOffset = 0x1000,
            Usb = "micro-USB（FTDI）", Note = "SparkFun 经典 ESP32 板，板载电池充电电路。"
        },
        new()
        {
            Id = "esp32-wrover-kit", Name = "ESP32-WROVER-KIT", Vendor = "Espressif",
            Family = "esp32", Chip = "ESP32-WROVER", Arch = "Xtensa LX6", Cores = 2, ClockMhz = 240, FlashMB = 4,
            Psram = "8MB PSRAM", Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "esptool",
            Fqbn = "esp32:esp32:wrover-kit", CoreId = Esp32Core, BootloaderOffset = 0x1000,
            Usb = "micro-USB（FTDI）", Note = "官方套件：板载 3.2 寸 TFT 彩屏 + 摄像头接口 + PSRAM。"
        },
        new()
        {
            Id = "pi-zero-2-w", Name = "树莓派 Zero 2 W", Vendor = "Raspberry Pi",
            Family = "linux-sbc", Chip = "BCM2710A1", Arch = "ARM Cortex-A53 x4", Cores = 4, ClockMhz = 1000,
            FlashMB = 0, Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "ssh",
            Usb = "micro-USB OTG", Note = "运行 Linux 的单板电脑，通过 SSH 部署脚本/服务，不走 Arduino 烧录。"
        },
        new()
        {
            Id = "pi-4b", Name = "树莓派 4B", Vendor = "Raspberry Pi",
            Family = "linux-sbc", Chip = "BCM2711", Arch = "ARM Cortex-A72 x4", Cores = 4, ClockMhz = 1500,
            FlashMB = 0, Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "ssh",
            Usb = "USB-C 供电 / USB-A 扩展", Note = "完整 Linux 环境，适合作为设备网关与 Home Assistant 宿主。"
        },
        new()
        {
            Id = "pi-5", Name = "树莓派 5", Vendor = "Raspberry Pi",
            Family = "linux-sbc", Chip = "BCM2712", Arch = "ARM Cortex-A76 x4", Cores = 4, ClockMhz = 2400,
            FlashMB = 0, Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "ssh",
            Usb = "USB-C 供电", Note = "性能最强的树莓派，支持 PCIe 扩展，适合边缘计算与中枢。"
        },
        new()
        {
            Id = "pi-3b-plus", Name = "树莓派 3B+", Vendor = "Raspberry Pi",
            Family = "linux-sbc", Chip = "BCM2710A1", Arch = "ARM Cortex-A53 x4", Cores = 4, ClockMhz = 1400,
            FlashMB = 0, Connectivity = new() { "serial", "wifi", "ble" }, FlashMethod = "ssh",
            Usb = "USB-A x4", Note = "上一代主力板，千兆（受限）以太网 + 双频 Wi-Fi，跑 HA 绰绰有余。"
        },
        new()
        {
            Id = "pi-zero-w", Name = "树莓派 Zero W", Vendor = "Raspberry Pi",
            Family = "linux-sbc", Chip = "BCM2835", Arch = "ARM1176", Cores = 1, ClockMhz = 1000,
            FlashMB = 0, Connectivity = new() { "serial", "wifi" }, FlashMethod = "ssh",
            Usb = "micro-USB OTG", Note = "超小超省电，适合做轻量传感网关。"
        },
        new()
        {
            Id = "arduino-yun", Name = "Arduino Yún", Vendor = "Arduino",
            Family = "avr", Chip = "ATmega32U4 + AR9331", Arch = "AVR", Cores = 1, ClockMhz = 16, FlashMB = 0.032,
            Connectivity = new() { "serial", "wifi" }, FlashMethod = "avrdude",
            Fqbn = "arduino:avr:yun", CoreId = AvrCore, BootloaderOffset = 0, Usb = "micro-USB",
            Note = "板载 Linux 路由器芯片 AR9331，可运行 OpenWrt，兼具 Arduino 控制能力。"
        },
        new()
        {
            Id = "arduino-uno", Name = "Arduino Uno", Vendor = "Arduino",
            Family = "avr", Chip = "ATmega328P", Arch = "AVR", Cores = 1, ClockMhz = 16, FlashMB = 0.032,
            Connectivity = new() { "serial" }, FlashMethod = "avrdude",
            Fqbn = "arduino:avr:uno", CoreId = AvrCore, BootloaderOffset = 0, Usb = "USB-B（ATmega16U2）",
            Note = "最经典的 Arduino 入门板，全球教学和创客项目首选。"
        },
        new()
        {
            Id = "arduino-duemilanove-328", Name = "Arduino Duemilanove (ATmega328)", Vendor = "Arduino",
            Family = "avr", Chip = "ATmega328P", Arch = "AVR", Cores = 1, ClockMhz = 16, FlashMB = 0.032,
            Connectivity = new() { "serial" }, FlashMethod = "avrdude",
            Fqbn = "arduino:avr:duemilanove:cpu=atmega328", CoreId = AvrCore, BootloaderOffset = 0,
            Usb = "USB-B（FTDI）", Note = "Uno 的前代产品，使用 FTDI USB 转串口芯片。"
        },
        new()
        {
            Id = "arduino-duemilanove-168", Name = "Arduino Duemilanove (ATmega168)", Vendor = "Arduino",
            Family = "avr", Chip = "ATmega168", Arch = "AVR", Cores = 1, ClockMhz = 16, FlashMB = 0.016,
            Connectivity = new() { "serial" }, FlashMethod = "avrdude",
            Fqbn = "arduino:avr:duemilanove:cpu=atmega168", CoreId = AvrCore, BootloaderOffset = 0,
            Usb = "USB-B（FTDI）", Note = "早期 Duemilanove 版本，Flash 较小（16KB）。"
        },
        new()
        {
            Id = "arduino-nano-328", Name = "Arduino Nano (ATmega328)", Vendor = "Arduino",
            Family = "avr", Chip = "ATmega328P", Arch = "AVR", Cores = 1, ClockMhz = 16, FlashMB = 0.032,
            Connectivity = new() { "serial" }, FlashMethod = "avrdude",
            Fqbn = "arduino:avr:nano:cpu=atmega328", CoreId = AvrCore, BootloaderOffset = 0,
            Usb = "mini-USB / micro-USB（CH340 兼容板）", Note = "Nano 尺寸直接插面包板，官方与兼容板均使用 ATmega328P。"
        },
        new()
        {
            Id = "arduino-nano-168", Name = "Arduino Nano (ATmega168)", Vendor = "Arduino",
            Family = "avr", Chip = "ATmega168", Arch = "AVR", Cores = 1, ClockMhz = 16, FlashMB = 0.016,
            Connectivity = new() { "serial" }, FlashMethod = "avrdude",
            Fqbn = "arduino:avr:nano:cpu=atmega168", CoreId = AvrCore, BootloaderOffset = 0,
            Usb = "mini-USB（FTDI）", Note = "早期 Nano 版本，Flash 较小（16KB）。"
        },
        new()
        {
            Id = "arduino-mega-2560", Name = "Arduino Mega 2560 (ATmega2560)", Vendor = "Arduino",
            Family = "avr", Chip = "ATmega2560", Arch = "AVR", Cores = 1, ClockMhz = 16, FlashMB = 0.256,
            Connectivity = new() { "serial" }, FlashMethod = "avrdude",
            Fqbn = "arduino:avr:mega:cpu=atmega2560", CoreId = AvrCore, BootloaderOffset = 0,
            Usb = "USB-B（ATmega16U2）", Note = "54 个数字引脚 + 16 个模拟输入，大型项目与 3D 打印机首选。"
        },
        new()
        {
            Id = "arduino-mega-1280", Name = "Arduino Mega 1280 (ATmega1280)", Vendor = "Arduino",
            Family = "avr", Chip = "ATmega1280", Arch = "AVR", Cores = 1, ClockMhz = 16, FlashMB = 0.128,
            Connectivity = new() { "serial" }, FlashMethod = "avrdude",
            Fqbn = "arduino:avr:mega:cpu=atmega1280", CoreId = AvrCore, BootloaderOffset = 0,
            Usb = "USB-B（ATmega8U2）", Note = "早期 Mega 版本，Flash 128KB，引脚布局与 2560 相同。"
        },
        new()
        {
            Id = "arduino-mega-adk", Name = "Arduino Mega ADK", Vendor = "Arduino",
            Family = "avr", Chip = "ATmega2560 + MAX3421e", Arch = "AVR", Cores = 1, ClockMhz = 16, FlashMB = 0.256,
            Connectivity = new() { "serial" }, FlashMethod = "avrdude",
            Fqbn = "arduino:avr:megaADK", CoreId = AvrCore, BootloaderOffset = 0,
            Usb = "USB-B + USB-A Host", Note = "内置 USB Host 接口（MAX3421e），可直连 Android 设备。"
        },
        new()
        {
            Id = "arduino-leonardo", Name = "Arduino Leonardo", Vendor = "Arduino",
            Family = "avr", Chip = "ATmega32U4", Arch = "AVR", Cores = 1, ClockMhz = 16, FlashMB = 0.032,
            Connectivity = new() { "serial" }, FlashMethod = "avrdude",
            Fqbn = "arduino:avr:leonardo", CoreId = AvrCore, BootloaderOffset = 0,
            Usb = "micro-USB（原生 USB）", Note = "原生 USB 可模拟键盘鼠标，适合 HID 与交互项目。"
        },
        new()
        {
            Id = "esp8266-nodemcu-v2", Vendor = "NodeMCU", Family = "esp8266",
            Name = "NodeMCU 1.0（ESP-12E）", Chip = "ESP8266", Arch = "ESP8266", Cores = 1, ClockMhz = 80, FlashMB = 4,
            Connectivity = new() { "serial", "wifi" }, FlashMethod = "esptool",
            Fqbn = "esp8266:esp8266:nodemcuv2", CoreId = Esp8266Core, BootloaderOffset = 0,
            Usb = "Micro-USB（CP2102/CH340）", Note = "最普及的 ESP8266 开发板，板载 USB 转串口与可复位键。"
        },
        new()
        {
            Id = "esp8266-nodemcu-09", Vendor = "NodeMCU", Family = "esp8266",
            Name = "NodeMCU 0.9（ESP-12）", Chip = "ESP8266", Arch = "ESP8266", Cores = 1, ClockMhz = 80, FlashMB = 4,
            Connectivity = new() { "serial", "wifi" }, FlashMethod = "esptool",
            Fqbn = "esp8266:esp8266:nodemcu", CoreId = Esp8266Core, BootloaderOffset = 0,
            Usb = "Micro-USB（CH340）", Note = "第一代 NodeMCU，常见于早期教学与批量物联网项目。"
        },
        new()
        {
            Id = "esp8266-d1-mini", Vendor = "WeMos", Family = "esp8266",
            Name = "WeMos D1 mini", Chip = "ESP8266", Arch = "ESP8266", Cores = 1, ClockMhz = 80, FlashMB = 4,
            Connectivity = new() { "serial", "wifi" }, FlashMethod = "esptool",
            Fqbn = "esp8266:esp8266:d1_mini", CoreId = Esp8266Core, BootloaderOffset = 0,
            Usb = "Micro-USB（CH340）", Note = "迷你尺寸，配合堆叠扩展板（传感器/舵机/显示）非常方便。"
        },
        new()
        {
            Id = "esp8266-d1-mini-pro", Vendor = "WeMos", Family = "esp8266",
            Name = "WeMos D1 mini Pro", Chip = "ESP8266", Arch = "ESP8266", Cores = 1, ClockMhz = 80, FlashMB = 16,
            Connectivity = new() { "serial", "wifi" }, FlashMethod = "esptool",
            Fqbn = "esp8266:esp8266:d1_mini_pro", CoreId = Esp8266Core, BootloaderOffset = 0,
            Usb = "Micro-USB（CH340）", Note = "16MB 大容量闪存版，可放大量网页资源与数据日志。"
        },
        new()
        {
            Id = "esp8266-feather-huzzah", Vendor = "Adafruit", Family = "esp8266",
            Name = "Adafruit Feather HUZZAH", Chip = "ESP8266", Arch = "ESP8266", Cores = 1, ClockMhz = 80,
            FlashMB = 4, Connectivity = new() { "serial", "wifi" }, FlashMethod = "esptool",
            Fqbn = "esp8266:esp8266:feather", CoreId = Esp8266Core, BootloaderOffset = 0,
            Usb = "Micro-USB", Note = "Feather 标准接口，锂电充电电路，适合便携电池项目。"
        },
        new()
        {
            Id = "esp8266-thing", Vendor = "SparkFun", Family = "esp8266",
            Name = "SparkFun ESP8266 Thing", Chip = "ESP8266", Arch = "ESP8266", Cores = 1, ClockMhz = 80,
            FlashMB = 4, Connectivity = new() { "serial", "wifi" }, FlashMethod = "esptool",
            Fqbn = "esp8266:esp8266:thing", CoreId = Esp8266Core, BootloaderOffset = 0,
            Usb = "Micro-USB", Note = "SparkFun 官方板型，引出全部 GPIO 并带电平转换。"
        },
        new()
        {
            Id = "esp8266-generic", Vendor = "Espressif", Family = "esp8266",
            Name = "ESP8266 通用模块（ESP-01/07/12）", Chip = "ESP8266", Arch = "ESP8266", Cores = 1, ClockMhz = 80,
            FlashMB = 1, Connectivity = new() { "serial", "wifi" }, FlashMethod = "esptool",
            Fqbn = "esp8266:esp8266:generic", CoreId = Esp8266Core, BootloaderOffset = 0,
            Usb = "外接 USB-TTL（3.3V）", Note = "裸模块通用板型；ESP-01 仅 2 个可用 GPIO，需外接 USB 转串口烧录。"
        }
    };

    public static readonly IReadOnlyList<Board> Esp32Boards = Filter("esp32");
    public static readonly IReadOnlyList<Board> PiBoards = Filter("linux-sbc");

    public static IReadOnlyList<Board> Filter(string family) =>
        Boards.Where(b => string.Equals(b.Family, family, StringComparison.OrdinalIgnoreCase)).ToList();

    public static Board? Get(string id) =>
        Boards.FirstOrDefault(b => string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase));

    public static Board Default => Get("esp32-devkit-v1") ?? Boards[0];

    public static IReadOnlyList<string> Families { get; } = new[] { "esp32", "esp8266", "rp2040", "avr", "linux-sbc" };
}