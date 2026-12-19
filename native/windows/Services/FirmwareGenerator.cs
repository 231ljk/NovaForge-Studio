using System.Text;
using System.Text.Json;
using NovaForge.Windows.Models;

namespace NovaForge.Windows.Services;

/// <summary>
/// 固件骨架生成器：按工程里的引脚分配、控制令牌、Wi-Fi/MQTT 参数生成可编译的 .ino，
/// 把控制页要用的 /api/state、/api/set、/api/pwm、/api/adc 一起生成。
/// 只生成本机能编译的 Arduino 代码；ESP-IDF / MicroPython 明确不生成（避免输出不能用的代码）。
/// </summary>
public static class FirmwareGenerator
{
    public static string Generate(Project project, out string note)
    {
        var board = project.Board ?? BoardLibrary.Get(project.BoardId);
        var language = (project.Language ?? "arduino").ToLowerInvariant();
        if (language is "micropython" or "idf" or "esp-idf")
        {
            note = language == "micropython"
                ? "MicroPython 不做 C++ 骨架生成，请用模板里的 Python 骨架手动部署"
                : "ESP-IDF 工程结构复杂，本阶段只支持 Arduino 骨架";
            return project.Code;
        }

        if (board is null)
        {
            note = "工程没有绑定板卡，先选板卡再生成";
            return project.Code;
        }

        if (board.Family == "linux-sbc")
        {
            note = "Linux 单板没有 Arduino 引脚接口，骨架生成不适用";
            return project.Code;
        }

        var token = string.IsNullOrWhiteSpace(project.CtrlToken) ? NewToken() : project.CtrlToken;
        project.CtrlToken = token;
        var pins = project.Pins.Count > 0
            ? project.Pins
            : new List<PinAssignment> { new() { Label = "LED", Gpio = BoardPins.DefaultLedGpio(board), Mode = "output" } };

        var builder = new StringBuilder();
        builder.AppendLine($"// NovaForge 固件骨架 · {project.Name} · {board.Name}");
        builder.AppendLine($"// 生成时间 {DateTime.Now:yyyy-MM-dd HH:mm:ss}，工程 {project.Id}");
        builder.AppendLine("// 该文件可直接编译；Wi-Fi 口令请填到工程设置后再编译，避免把明文口令带到仓库。");
        builder.AppendLine("#include <WiFi.h>");
        builder.AppendLine("#include <WebServer.h>");
        builder.AppendLine();
        builder.AppendLine($"const char *NF_SSID = \"{Escape(project.Net.Ssid)}\";");
        builder.AppendLine($"const char *NF_PASSWORD = \"{Escape(project.Net.Password)}\";");
        builder.AppendLine($"const char *NF_TOKEN = \"{token}\";");
        builder.AppendLine($"const char *NF_DEVICE = \"{project.Id}\";");
        builder.AppendLine();
        foreach (var pin in pins)
        {
            builder.AppendLine($"// {pin.Label} · {(string.IsNullOrWhiteSpace(pin.Mode) ? "output" : pin.Mode)}");
            builder.AppendLine($"const int NF_{Variable(pin.Label)}_{pin.Gpio} = {pin.Gpio};");
        }

        builder.AppendLine();
        builder.AppendLine("WebServer nfServer(80);");
        builder.AppendLine();
        builder.AppendLine("void nfSetupPins() {");
        foreach (var pin in pins)
        {
            var name = $"NF_{Variable(pin.Label)}_{pin.Gpio}";
            builder.AppendLine($"  pinMode({name}, {(pin.Mode is "input" or "input_pullup" or "adc" ? "INPUT" + (pin.Mode == "input_pullup" ? "_PULLUP" : "") : "OUTPUT")});");
        }
        builder.AppendLine("}");
        builder.AppendLine();
        builder.AppendLine("String nfState() {");
        builder.AppendLine("  String json = \"{\\\"ok\\\":true,\\\"device\\\":\\\"\" + String(NF_DEVICE) + \"\\\",\\\"pins\\\":[\";");
        builder.AppendLine("  bool first = true;");
        foreach (var pin in pins)
        {
            var name = $"NF_{Variable(pin.Label)}_{pin.Gpio}";
            builder.AppendLine($"  if (!first) json += \",\"; first = false;");
            builder.AppendLine($"  json += \"{{\\\"key\\\":\\\"{EscapeJson(pin.Label)}\\\",\\\"gpio\\\":\" + String({name}) + \",\\\"value\\\":\" + String(digitalRead({name})) + \"}}\";");
        }
        builder.AppendLine("  json += \"]}\";");
        builder.AppendLine("  return json;");
        builder.AppendLine("}");
        builder.AppendLine();
        builder.AppendLine("void nfSetupRoutes() {");
        builder.AppendLine("  nfServer.on(\"/api/state\", []() { nfServer.send(200, \"application/json\", nfState()); });");
        builder.AppendLine("  nfServer.on(\"/api/set\", []() {");
        builder.AppendLine("    if (nfServer.arg(\"token\") != NF_TOKEN) { nfServer.send(403, \"application/json\", \"{\\\"ok\\\":false,\\\"error\\\":\\\"token 不匹配\\\"}\"); return; }");
        builder.AppendLine("    String key = nfServer.arg(\"key\");");
        builder.AppendLine("    int value = nfServer.arg(\"value\").toInt();");
        builder.AppendLine("    bool matched = false;");
        foreach (var pin in pins)
        {
            var name = $"NF_{Variable(pin.Label)}_{pin.Gpio}";
            builder.AppendLine($"    if (key == \"{EscapeJson(pin.Label)}\") {{ digitalWrite({name}, value ? HIGH : LOW); matched = true; }}");
        }
        builder.AppendLine("    if (!matched) { nfServer.send(404, \"{\\\"ok\\\":false}\"); } else { nfServer.send(200, \"application/json\", nfState()); }");
        builder.AppendLine("  });");
        builder.AppendLine("  nfServer.on(\"/api/pwm\", []() {");
        builder.AppendLine("    if (nfServer.arg(\"token\") != NF_TOKEN) { nfServer.send(403); return; }");
        builder.AppendLine("    String key = nfServer.arg(\"key\");");
        builder.AppendLine("    int duty = constrain(nfServer.arg(\"duty\").toInt(), 0, 255);");
        builder.AppendLine("    bool matched = false;");
        foreach (var pin in pins.Where(p => p.Mode is "pwm" or "output"))
        {
            var name = $"NF_{Variable(pin.Label)}_{pin.Gpio}";
            builder.AppendLine($"    if (key == \"{EscapeJson(pin.Label)}\") {{ analogWrite({name}, duty); matched = true; }}");
        }
        builder.AppendLine("    if (!matched) nfServer.send(404); else nfServer.send(200, \"text/plain\", \"ok\");");
        builder.AppendLine("  });");
        builder.AppendLine("  nfServer.on(\"/api/adc\", []() {");
        builder.AppendLine("    String key = nfServer.arg(\"key\"); int value = 0; bool matched = false;");
        foreach (var pin in pins.Where(p => p.Mode == "adc"))
        {
            var name = $"NF_{Variable(pin.Label)}_{pin.Gpio}";
            builder.AppendLine($"    if (key == \"{EscapeJson(pin.Label)}\") {{ value = analogRead({name}); matched = true; }}");
        }
        builder.AppendLine("    if (!matched) nfServer.send(404, \"application/json\", \"{\\\"ok\\\":false,\\\"error\\\":\\\"未配置 ADC 引脚\\\"}\");");
        builder.AppendLine("    else nfServer.send(200, \"application/json\", \"{\\\"ok\\\":true,\\\"value\\\":\" + String(value) + \"}\");");
        builder.AppendLine("  });");
        builder.AppendLine("}");
        builder.AppendLine();
        builder.AppendLine("void setup() {");
        builder.AppendLine("  Serial.begin(115200);");
        builder.AppendLine("  nfSetupPins();");
        builder.AppendLine("  WiFi.mode(WIFI_STA);");
        builder.AppendLine("  WiFi.begin(NF_SSID, NF_PASSWORD);");
        builder.AppendLine("  Serial.print(\"Wi-Fi 连接\");");
        builder.AppendLine("  for (int i = 0; i < 40 && WiFi.status() != WL_CONNECTED; i++) { delay(500); Serial.print('.'); }");
        builder.AppendLine("  if (WiFi.status() == WL_CONNECTED) { Serial.print(\"\\nIP：\"); Serial.println(WiFi.localIP()); }");
        builder.AppendLine("  else Serial.println(\"\\nWi-Fi 未连接，控制接口不可达\");");
        builder.AppendLine("  nfSetupRoutes();");
        builder.AppendLine("  nfServer.begin();");
        builder.AppendLine("  Serial.println(\"控制接口已启动：/api/state /api/set /api/pwm /api/adc\");");
        builder.AppendLine("}");
        builder.AppendLine();
        builder.AppendLine("void loop() { nfServer.handleClient(); }");

        note = $"已生成 {pins.Count} 个引脚的骨架，令牌 {token}";
        return builder.ToString();
    }

    private static string NewToken() => "nf-" + Guid.NewGuid().ToString("n")[..16];

    private static string Escape(string value) => (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static string EscapeJson(string value) => Escape(value).Replace("\r", string.Empty).Replace("\n", " ");

    private static string Variable(string label)
    {
        var clean = new string((label ?? string.Empty).Where(char.IsLetterOrDigit).ToArray());
        return clean.Length == 0 ? "PIN" : clean.ToUpperInvariant();
    }

    public static string ProjectJson(Project project) => JsonSerializer.Serialize(project, new JsonSerializerOptions
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    });
}