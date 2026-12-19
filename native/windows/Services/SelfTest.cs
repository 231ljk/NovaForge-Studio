using System.Text;
using NovaForge.Windows.Core;
using NovaForge.Windows.Models;

namespace NovaForge.Windows.Services;

/// <summary>
/// 命令行自检（--selftest）：无界面地验证存储、板卡库、串口枚举、工具链探测、烧录参数生成。
/// 没有串口/工具链时不算失败，只如实打印“未检测到”，退出码仍为 0（真异常才 1）。
/// </summary>
public static class SelfTest
{
    public static int Run(AppServices services, string[] args)
    {
        var report = new StringBuilder();
        var failed = 0;

        void Line(string text)
        {
            report.AppendLine(text);
            try { Console.WriteLine(text); } catch { /* WinExe 无控制台时忽略 */ }
        }

        void Check(string name, bool ok, string detail)
        {
            if (!ok) failed++;
            Line($"[{(ok ? "OK" : "FAIL")}] {name}：{detail}");
        }

        Line("NovaForge Studio 原生客户端自检 · " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        Line("参数：" + string.Join(' ', args));
        Line("数据目录：" + services.Paths.UserData);

        try
        {
            Directory.CreateDirectory(services.Paths.UserData);
            var probe = Path.Combine(services.Paths.UserData, ".selftest");
            File.WriteAllText(probe, DateTime.Now.ToString("O"));
            File.Delete(probe);
            Check("数据目录可写", true, services.Paths.UserData);
        }
        catch (Exception ex)
        {
            Check("数据目录可写", false, ex.Message);
        }

        Check("板卡库", BoardLibrary.Boards.Count >= 10, $"{BoardLibrary.Boards.Count} 块；家族 {string.Join('/', BoardLibrary.Boards.Select(b => b.Family).Distinct())}");

        foreach (var family in new[] { "esp32", "esp8266", "rp2040", "avr", "linux-sbc" })
        {
            var board = BoardLibrary.Boards.FirstOrDefault(b => b.Family == family);
            var pins = BoardPins.Get(board);
            Check($"引脚表 {family}", pins.Count > 0, $"{pins.Count} 个引脚，支持 ADC {pins.Count(p => p.Adc)} 个");
        }

        var ports = Array.Empty<string>();
        try
        {
            var list = services.Serial.GetPorts();
            ports = list.Select(p => p.Path).ToArray();
            Line($"[信息] 串口枚举：{(list.Count == 0 ? "未检测到串口设备" : string.Join(", ", list.Select(p => p.Path + " " + p.ChipHint)))}");
        }
        catch (Exception ex)
        {
            failed++;
            Line("[FAIL] 串口枚举：" + ex.Message);
        }

        try
        {
            var status = services.Toolchain.DetectAsync().GetAwaiter().GetResult();
            Line($"[信息] 工具链：{(status.Ready ? status.VersionLabel : "未检测到 arduino-cli")}");
            Line($"       cli={status.CliPath ?? "未找到"}");
            Line($"       esptool={status.EsptoolPath ?? "未找到"}");
        }
        catch (Exception ex)
        {
            failed++;
            Line("[FAIL] 工具链探测：" + ex.Message);
        }

        var project = services.Store.Projects.FirstOrDefault() ?? new Project
        {
            Name = "自检工程",
            BoardId = "esp32-devkit-v1",
            Pins = new List<PinAssignment> { new() { Label = "LED", Gpio = 2, Mode = "output" } }
        };

        var plan = FlashPlanner.Build(project, new FlashOptions { Port = ports.FirstOrDefault() ?? "COMx" });
        Check("烧录参数", plan.Command.Contains("--chip") && plan.Command.Contains("--flash_size"),
            $"{plan.Chip}/{plan.FlashSize} · {plan.Command}");
        Line("       提示：" + plan.Notes);

        var code = FirmwareGenerator.Generate(project, out var note);
        Check("固件骨架生成", code.Contains("/api/state") && code.Contains("void setup"), note);

        var template = FirmwareTemplates.Render("webserver", project.Board);
        Check("模板库", FirmwareTemplates.All.Count >= 5 && template.Contains("/api/set"),
            $"{FirmwareTemplates.All.Count} 个模板");

        if (services.Store.Projects.Count == 0)
            Line("[信息] 没有已保存工程，固件页以空列表启动（自检不写用户数据）");
        else
            Line($"[信息] 已加载 {services.Store.Projects.Count} 个工程 / {services.Store.Devices.Count} 台设备 / {services.Store.Scenes.Count} 个场景");

        try
        {
            var json = System.Text.Json.JsonSerializer.Serialize(project);
            var back = System.Text.Json.JsonSerializer.Deserialize<Project>(json);
            Check("工程 JSON 往返", back is not null && back.Id == project.Id, $"{json.Length} 字节");
        }
        catch (Exception ex)
        {
            Check("工程 JSON 往返", false, ex.Message);
        }

        Line(failed == 0 ? "自检结束：全部通过（无硬件项不算失败）" : $"自检结束：{failed} 项失败");

        try
        {
            var logPath = Path.Combine(services.Paths.UserData, "selftest-report.txt");
            File.WriteAllText(logPath, report.ToString(), new UTF8Encoding(false));
            Line("报告：" + logPath);
        }
        catch
        {
            // 报告写不出来不影响退出码
        }

        return failed == 0 ? 0 : 1;
    }
}