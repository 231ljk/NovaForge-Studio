using System.Diagnostics;
using System.Text;
using NovaForge.Windows.Core;
using NovaForge.Windows.Models;

namespace NovaForge.Windows.Services;

/// <summary>
/// 工具链服务：探测 arduino-cli / esptool / PlatformIO，并调用 arduino-cli 完成真实编译与上传。
/// 只 spawn 系统进程，不下载任何东西；缺什么就如实报什么。
/// </summary>
public sealed class ToolchainService
{
    private readonly AppPaths _paths;
    private readonly SettingsService _settings;

    public ToolchainService(AppPaths paths, SettingsService settings)
    {
        _paths = paths;
        _settings = settings;
        ToolchainDir = paths.Toolchain;
        BuildDir = paths.Builds;
        Directory.CreateDirectory(ToolchainDir);
        Directory.CreateDirectory(BuildDir);
    }

    public string ToolchainDir { get; }
    public string BuildDir { get; }
    public ToolchainStatus Status { get; private set; } = new();

    public event EventHandler<ToolchainStatus>? StatusChanged;

    /// <summary>探测顺序：用户指定 → 本程序 toolchain 目录 → PATH，取第一个能跑出版本的。</summary>
    public async Task<ToolchainStatus> DetectAsync(CancellationToken ct = default)
    {
        var settings = _settings.Current;
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(settings.ArduinoCliPath)) candidates.Add(settings.ArduinoCliPath);
        candidates.Add(Path.Combine(ToolchainDir, "arduino-cli.exe"));
        candidates.AddRange(SearchPath("arduino-cli.exe", "arduino-cli.cmd", "arduino-cli"));

        string? cliPath = null;
        string? cliVersion = null;
        foreach (var candidate in candidates.Where(File.Exists))
        {
            var version = await SafeRunAsync(candidate, new[] { "version" }, ct).ConfigureAwait(false);
            if (version.ExitCode == 0)
            {
                cliPath = candidate;
                cliVersion = FirstNonEmptyLine(version.Output) ?? "arduino-cli";
                break;
            }
        }

        var cores = new List<string>();
        if (cliPath is not null)
        {
            var coreList = await SafeRunAsync(cliPath, new[] { "core", "list" }, ct).ConfigureAwait(false);
            if (coreList.ExitCode == 0)
            {
                foreach (var line in coreList.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var trimmed = line.Trim();
                    if (trimmed.Length == 0 || trimmed.StartsWith("ID", StringComparison.OrdinalIgnoreCase) ||
                        trimmed.StartsWith("Platform", StringComparison.OrdinalIgnoreCase)) continue;
                    var token = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                    if (token is not null && token.Contains(':') && !token.Contains("Installed", StringComparison.OrdinalIgnoreCase))
                        cores.Add(token);
                }
            }
        }

        Status = new ToolchainStatus
        {
            CliPath = cliPath,
            CliVersion = cliVersion,
            ToolchainDir = ToolchainDir,
            BuildDir = BuildDir,
            Cores = cores,
            EsptoolPath = settings.EsptoolPath is { Length: > 0 } && File.Exists(settings.EsptoolPath)
                ? settings.EsptoolPath
                : FindFirst(SearchPath("esptool.exe", "esptool.py", "esptool")),
            PlatformioPath = FindFirst(SearchPath("pio.exe", "platformio.exe", "pio")),
            CheckedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        };

        StatusChanged?.Invoke(this, Status);
        Log.Info($"工具链探测：cli={(cliPath ?? "未找到")}，内核 {cores.Count} 个");
        return Status;
    }

    /// <summary>生成 sketch 目录并真实调用 arduino-cli compile；未安装内核会明确失败。</summary>
    public async Task<BuildResult> BuildAsync(Project project, Action<string>? progress = null, CancellationToken ct = default)
    {
        var started = Environment.TickCount;
        var status = Status.CliPath is null ? await DetectAsync(ct).ConfigureAwait(false) : Status;
        if (status.CliPath is null)
            return Fail(started, "未检测到 arduino-cli。请在「设置」中指定 arduino-cli.exe 路径，或把 arduino-cli.exe 放到 " + ToolchainDir);

        var board = BoardLibrary.Get(project.BoardId);
        if (board is null) return Fail(started, $"未知开发板 {project.BoardId}");
        if (string.IsNullOrWhiteSpace(board.Fqbn)) return Fail(started, $"{board.Name} 暂未配置 FQBN，无法编译");
        if (string.IsNullOrWhiteSpace(project.Code)) return Fail(started, "固件代码为空：Stage A 只打通工具链调用，代码编辑器在下一阶段接入");

        var safeName = SanitizeName(string.IsNullOrWhiteSpace(project.Name) ? "novaforge_sketch" : project.Name);
        var sketchDir = Path.Combine(BuildDir, project.Id, safeName);
        try
        {
            Directory.CreateDirectory(sketchDir);
            await File.WriteAllTextAsync(Path.Combine(sketchDir, safeName + ".ino"), project.Code, new UTF8Encoding(false), ct)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Error("写入 sketch 失败", ex);
            return Fail(started, $"写入 sketch 失败：{ex.Message}");
        }

        var args = new List<string>
        {
            "compile", "--fqbn", board.Fqbn, "--output-dir", Path.Combine(sketchDir, "build"), sketchDir
        };

        var result = await RunStreamingAsync(status.CliPath, args, progress, ct).ConfigureAwait(false);
        var elapsed = Environment.TickCount - started;
        var artifact = Directory.Exists(Path.Combine(sketchDir, "build"))
            ? Directory.EnumerateFiles(Path.Combine(sketchDir, "build"), "*.bin").FirstOrDefault()
            : null;

        progress?.Invoke(result.ExitCode == 0 ? "编译成功" : "编译失败，详见上方输出");
        return new BuildResult
        {
            Success = result.ExitCode == 0,
            Output = result.Output,
            ArtifactPath = artifact,
            DurationMs = elapsed
        };
    }

    /// <summary>上传已编译产物：arduino-cli upload -p COMx --fqbn ...</summary>
    public async Task<BuildResult> UploadAsync(Project project, string port, Action<string>? progress = null,
        CancellationToken ct = default)
    {
        var started = Environment.TickCount;
        var status = Status.CliPath is null ? await DetectAsync(ct).ConfigureAwait(false) : Status;
        if (status.CliPath is null) return Fail(started, "未检测到 arduino-cli，无法上传");
        if (string.IsNullOrWhiteSpace(port)) return Fail(started, "未选择串口");

        var board = BoardLibrary.Get(project.BoardId);
        if (board?.Fqbn is null) return Fail(started, "开发板缺少 FQBN 配置");

        var safeName = SanitizeName(string.IsNullOrWhiteSpace(project.Name) ? "novaforge_sketch" : project.Name);
        var sketchDir = Path.Combine(BuildDir, project.Id, safeName);
        if (!Directory.Exists(sketchDir)) return Fail(started, "尚未编译，请先执行编译");

        var args = new List<string> { "upload", "-p", port, "--fqbn", board.Fqbn, "--input-dir", Path.Combine(sketchDir, "build"), sketchDir };
        var result = await RunStreamingAsync(status.CliPath, args, progress, ct).ConfigureAwait(false);
        var elapsed = Environment.TickCount - started;
        return new BuildResult { Success = result.ExitCode == 0, Output = result.Output, DurationMs = elapsed };
    }

    private static BuildResult Fail(int started, string message) => new()
    {
        Success = false,
        Output = message,
        DurationMs = Environment.TickCount - started
    };

    private static string SanitizeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Where(c => !invalid.Contains(c) && c != '\\' && c != '/').ToArray()).Trim();
        if (cleaned.Length == 0) cleaned = "novaforge_sketch";
        return cleaned.Length > 40 ? cleaned[..40] : cleaned;
    }

    private static IEnumerable<string> SearchPath(params string[] fileNames)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var name in fileNames)
            {
                var full = Path.Combine(dir.Trim(), name);
                if (File.Exists(full)) yield return full;
            }
        }
    }

    private static string? FindFirst(IEnumerable<string> values) => values.FirstOrDefault();

    private static string? FirstNonEmptyLine(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);

    private static Task<(int ExitCode, string Output)> SafeRunAsync(string file, string[] args, CancellationToken ct) =>
        RunStreamingAsync(file, args, null, ct);

    private static Task<(int ExitCode, string Output)> RunStreamingAsync(string file, IEnumerable<string> args,
        Action<string>? onLine, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<(int, string)>();
        var sb = new StringBuilder();

        try
        {
            var psi = new ProcessStartInfo(file)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (var arg in args) psi.ArgumentList.Add(arg);

            var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            process.OutputDataReceived += (_, e) => Append(e.Data);
            process.ErrorDataReceived += (_, e) => Append(e.Data);
            process.Exited += (_, _) => tcs.TrySetResult((SafeExitCode(process), sb.ToString()));
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using var registration = ct.Register(() =>
            {
                try
                {
                    if (!process.HasExited) process.Kill(true);
                }
                catch
                {
                    // 进程可能已退出
                }
            });

            return tcs.Task;

            void Append(string? line)
            {
                if (line is null) return;
                sb.AppendLine(line);
                onLine?.Invoke(line);
            }
        }
        catch (Exception ex)
        {
            Log.Error($"启动进程失败：{file}", ex);
            sb.AppendLine(ex.Message);
            tcs.TrySetResult((-1, sb.ToString()));
            return tcs.Task;
        }
    }

    private static int SafeExitCode(Process process)
    {
        try
        {
            return process.ExitCode;
        }
        catch
        {
            return -1;
        }
    }
}