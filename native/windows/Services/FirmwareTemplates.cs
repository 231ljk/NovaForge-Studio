using System.Text;
using NovaForge.Windows.Models;

namespace NovaForge.Windows.Services;

/// <summary>一条固件模板：渲染函数按板卡把引脚号与 Wi-Fi 占位符替换成真实值。</summary>
public sealed record FirmwareTemplate(
    string Key,
    string Name,
    string Description,
    string FileName,
    Func<Board, string> Render)
{
    public string Display => Name;
    public string Hint => $"{Description} · {FileName}";
}

/// <summary>
/// 模板库：移植自 Electron 版 src\shared\firmware.ts 的点灯 / 串口 / 传感器上报 /
/// MQTT / WebServer / PWM 呼吸灯骨架，去掉积木胶水层（属于阶段 B2 的积木生成）。
/// 代码是给人改的骨架，不含任何“假装已烧录”的注释。
/// </summary>
public static class FirmwareTemplates
{
    public const string DefaultKey = "blink";

    public static IReadOnlyList<FirmwareTemplate> All { get; } = new List<FirmwareTemplate>
    {
        new("blink", "点灯 Blink", "最小可用骨架：板载 LED 每秒翻转，同时在串口打印心跳。", "blink.ino",
            board => Blink(PinOf(board))),
        new("serial", "串口命令台", "从串口读一行命令控制 LED，适合先验证线序与波特率。", "serial_cmd.ino",
            board => SerialCommand(PinOf(board))),
        new("sensor", "传感器上报", "DHT11 温湿度 + JSON 行协议，可被桌面端与 Home Assistant 解析。", "dht_report.ino",
            board => SensorReport(PinOf(board))),
        new("webserver", "WebServer 接口", "提供 /api/state 与 /api/set（带令牌校验），控制页就是打这套接口。", "webserver.ino",
            board => WebServer(PinOf(board), board)),
        new("mqtt", "MQTT 上报", "连接 MQTT 后定时发布 JSON，主题沿用 novaforge/<设备号>。", "mqtt_report.ino",
            board => Mqtt(PinOf(board))),
        new("pwm", "PWM 呼吸灯", "analogWrite 渐变，验证 PWM 能力与滑杆下发链路。", "pwm_breath.ino",
            board => Pwm(PinOf(board)))
    };

    public static FirmwareTemplate Get(string? key) =>
        All.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase)) ?? All[0];

    public static IReadOnlyList<FirmwareTemplate> ForLanguage(string language) =>
        string.Equals(language, "micropython", StringComparison.OrdinalIgnoreCase) ? Array.Empty<FirmwareTemplate>() : All;

    /// <summary>把模板渲染成可直接编译的代码；板卡为空时用 ESP32 DevKit 的引脚。</summary>
    public static string Render(string key, Board? board)
    {
        var template = Get(key);
        return template.Render(board ?? BoardLibrary.Boards.FirstOrDefault(b => b.Id == "esp32-devkit-v1")!);
    }

    /// <summary>MicroPython 只有一份骨架：阶段 A 的编译链路只覆盖 Arduino 内核。</summary>
    public static string MicroPythonSkeleton(Board? board)
    {
        var pin = PinOf(board);
        return $$"""
        # NovaForge Studio · MicroPython 骨架
        # 板卡：{{board?.Name ?? "未知板卡"}}
        # 注意：桌面端的编译/烧录链路目前只支持 Arduino 内核，这里保存的是待手动部署的源码。

        import machine
        import time

        led = machine.Pin({{pin}}, machine.Pin.OUT)
        while True:
            led.value(1)
            time.sleep(1)
            led.value(0)
            time.sleep(1)
        """;
    }

    private static int PinOf(Board? board) => (board?.Family) switch
    {
        "esp8266" => 2,
        "avr" => 13,
        _ => 2
    };

    private static string Header(Board board, string title)
    {
        var builder = new StringBuilder();
        builder.AppendLine($"// {title} · 由 NovaForge Studio 原生版模板生成");
        builder.AppendLine($"// 板卡：{board.Name}（{board.Chip}）FQBN：{board.Fqbn ?? "未配置"}");
        builder.AppendLine($"// 生成时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        builder.AppendLine();
        return builder.ToString();
    }

    private static string Blink(int pin) => $$"""
    // Blink · NovaForge Studio 原生版模板
    // 板载 LED：GPIO {{pin}}（板卡不同，按需调整）
    #define NF_LED {{pin}}

    const unsigned long NF_TICK = 1000;

    void setup() {
      pinMode(NF_LED, OUTPUT);
      digitalWrite(NF_LED, LOW);
      Serial.begin(115200);
      delay(200);
      Serial.println("NovaForge Blink 已启动");
    }

    void loop() {
      static bool on = false;
      on = !on;
      digitalWrite(NF_LED, on ? HIGH : LOW);
      Serial.println(on ? "LED 开启" : "LED 关闭");
      delay(NF_TICK);
    }
    """;

    private static string SerialCommand(int pin) => $$"""
    // 串口命令台 · 输入 1 / 0 / help
    #define NF_LED {{pin}}

    String nfLine = "";

    void setup() {
      pinMode(NF_LED, OUTPUT);
      digitalWrite(NF_LED, LOW);
      Serial.begin(115200);
      Serial.println("NovaForge 串口命令台：输入 1 开启，0 关闭，help 帮助");
    }

    void loop() {
      while (Serial.available() > 0) {
        char c = (char)Serial.read();
        if (c == '\n' || c == '\r') {
          nfLine.trim();
          if (nfLine.length() > 0) handle(nfLine);
          nfLine = "";
        } else {
          nfLine += c;
        }
      }
    }

    void handle(String cmd) {
      if (cmd == "1") {
        digitalWrite(NF_LED, HIGH);
        Serial.println("LED 开启");
      } else if (cmd == "0") {
        digitalWrite(NF_LED, LOW);
        Serial.println("LED 关闭");
      } else if (cmd == "help") {
        Serial.println("1=开启 0=关闭");
      } else {
        Serial.println("无法识别的命令：" + cmd);
      }
    }
    """;

    private static string SensorReport(int pin) => $$"""
    // 传感器上报：DHT11 数据引脚 GPIO {{pin}}
    // 依赖库：DHT sensor library（Arduino IDE 库管理器可装），未安装会编译失败并给出真实报错。
    #include <DHT.h>

    #define NF_DHT_PIN {{pin}}
    #define NF_DHT_TYPE DHT11

    DHT nfDht(NF_DHT_PIN, NF_DHT_TYPE);

    void setup() {
      Serial.begin(115200);
      nfDht.begin();
      delay(200);
    }

    void loop() {
      float t = nfDht.readTemperature();
      float h = nfDht.readHumidity();
      if (isnan(t) || isnan(h)) {
        Serial.println("{\"ok\":false,\"error\":\"读取 DHT 失败\"}");
      } else {
        Serial.print("{\"ok\":true,\"temp\":");
        Serial.print(t, 1);
        Serial.print(",\"humi\":");
        Serial.print(h, 1);
        Serial.println("}");
      }
      delay(2000);
    }
    """;

    private static string WebServer(int pin, Board board)
    {
        var esp8266 = string.Equals(board.Family, "esp8266", StringComparison.OrdinalIgnoreCase);
        var builder = new StringBuilder();
        builder.Append($"// WebServer 接口 · GPIO {pin} · SSID/PASSWORD 与令牌请先填写\n");
        builder.AppendLine("#include <WiFi.h>" + (esp8266 ? "\n#include <ESP8266WebServer.h>" : "\n#include <WebServer.h>"));
        builder.AppendLine();
        builder.AppendLine("const char *NF_SSID = \"你的 Wi-Fi\";");
        builder.AppendLine("const char *NF_PASSWORD = \"你的密码\";");
        builder.AppendLine("const char *NF_TOKEN = \"替换为固件令牌\";");
        builder.AppendLine($"const int NF_PIN = {pin};");
        builder.AppendLine();
        builder.AppendLine(esp8266
            ? "ESP8266WebServer nfServer(80);"
            : "WebServer nfServer(80);");
        builder.AppendLine();
        builder.AppendLine("int nfValue = 0;");
        builder.AppendLine();
        builder.AppendLine("void sendState() {");
        builder.AppendLine("  String json = \"{\\\"ok\\\":true,\\\"device\\\":\\\"novaforge\\\",\\\"pins\\\":[{\\\"key\\\":\\\"LED\\\",\\\"gpio\\\":\" + String(NF_PIN) + \",\\\"value\\\":\" + String(nfValue) + \"}]}\";");
        builder.AppendLine("  nfServer.send(200, \"application/json\", json);");
        builder.AppendLine("}");
        builder.AppendLine();
        builder.AppendLine("void setup() {");
        builder.AppendLine("  pinMode(NF_PIN, OUTPUT);");
        builder.AppendLine("  Serial.begin(115200);");
        builder.AppendLine("  WiFi.mode(WIFI_STA);");
        builder.AppendLine("  WiFi.begin(NF_SSID, NF_PASSWORD);");
        builder.AppendLine("  Serial.print(\"连接 Wi-Fi\");");
        builder.AppendLine("  for (int i = 0; i < 40 && WiFi.status() != WL_CONNECTED; i++) { delay(500); Serial.print(\".\"); }");
        builder.AppendLine("  if (WiFi.status() == WL_CONNECTED) { Serial.print(\"\\nIP：\"); Serial.println(WiFi.localIP()); }");
        builder.AppendLine("  else Serial.println(\"\\nWi-Fi 未连接，接口不可用\");");
        builder.AppendLine();
        builder.AppendLine("  nfServer.on(\"/api/state\", []() { sendState(); });");
        builder.AppendLine("  nfServer.on(\"/api/set\", []() {");
        builder.AppendLine("    if (nfServer.arg(\"token\") != NF_TOKEN) { nfServer.send(403, \"application/json\", \"{\\\"ok\\\":false,\\\"error\\\":\\\"token\\\"}\"); return; }");
        builder.AppendLine("    String key = nfServer.arg(\"key\");");
        builder.AppendLine("    int value = nfServer.arg(\"value\").toInt();");
        builder.AppendLine("    if (key != \"LED\") { nfServer.send(404, \"application/json\", \"{\\\"ok\\\":false,\\\"error\\\":\\\"key\\\"}\"); return; }");
        builder.AppendLine("    nfValue = value;");
        builder.AppendLine("    digitalWrite(NF_PIN, value ? HIGH : LOW);");
        builder.AppendLine("    sendState();");
        builder.AppendLine("  });");
        builder.AppendLine("  nfServer.begin();");
        builder.AppendLine("}");
        builder.AppendLine();
        builder.AppendLine("void loop() { nfServer.handleClient(); }");
        return builder.ToString();
    }

    private static string Mqtt(int pin) => $$"""
    // MQTT 上报 · 需要 PubSubClient 与 WiFi
    #include <WiFi.h>
    #include <PubSubClient.h>

    const char *NF_SSID = "你的 Wi-Fi";
    const char *NF_PASSWORD = "你的密码";
    const char *NF_HOST = "homeassistant.local";
    const int NF_PORT = 1883;
    const char *NF_TOPIC = "novaforge/unknown/state";
    const int NF_PIN = {{pin}};

    WiFiClient nfNet;
    PubSubClient nfMqtt(nfNet);

    void setup() {
      pinMode(NF_PIN, OUTPUT);
      Serial.begin(115200);
      WiFi.begin(NF_SSID, NF_PASSWORD);
      Serial.print("连接 Wi-Fi");
      for (int i = 0; i < 40 && WiFi.status() != WL_CONNECTED; i++) { delay(500); Serial.print("."); }
      Serial.println();
      nfMqtt.setServer(NF_HOST, NF_PORT);
    }

    void loop() {
      if (!nfMqtt.connected()) {
        String id = "novaforge-" + String((uint32_t)ESP.getEfuseMac(), HEX);
        if (!nfMqtt.connect(id.c_str())) { delay(2000); return; }
        Serial.println("MQTT 已连接");
      }
      nfMqtt.loop();
      static unsigned long last = 0;
      if (millis() - last > 5000) {
        last = millis();
        int v = digitalRead(NF_PIN);
        String payload = "{\"ok\":true,\"pins\":[{\"key\":\"LED\",\"gpio\":" + String(NF_PIN) + ",\"value\":" + String(v) + "}]}";
        nfMqtt.publish(NF_TOPIC, payload.c_str());
        Serial.println(payload);
      }
    }
    """;

    private static string Pwm(int pin) => $$"""
    // PWM 呼吸灯 · GPIO {{pin}}
    #define NF_LED {{pin}}

    void setup() {
      pinMode(NF_LED, OUTPUT);
      Serial.begin(115200);
    }

    void loop() {
      for (int duty = 0; duty <= 255; duty += 5) {
        analogWrite(NF_LED, duty);
        delay(20);
      }
      for (int duty = 255; duty >= 0; duty -= 5) {
        analogWrite(NF_LED, duty);
        delay(20);
      }
      Serial.println("PWM 一轮结束");
    }
    """;

    /// <summary>新建工程时的默认代码：能编译、能串口看到心跳。</summary>
    public static string DefaultCode(Board? board) => Blink(PinOf(board));

    /// <summary>板载 LED 的引脚号，供 UI 提示（不保证所有板卡都接了 LED）。</summary>
    public static int LedPin(Board? board) => PinOf(board);
}