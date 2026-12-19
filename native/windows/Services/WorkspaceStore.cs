using System.Net.Http;
using NovaForge.Windows.Core;
using NovaForge.Windows.Models;

namespace NovaForge.Windows.Services;

/// <summary>
/// 数据层：设备 / 工程 / 场景三份 JSON 的读写与内存缓存，界面只跟它打交道。
/// 串口在线 = 该 COM 号当前存在；网络在线 = 设备 /api/state 可访问（1.2s 超时）。
/// </summary>
public sealed class WorkspaceStore
{
    private readonly AppPaths _paths;
    private readonly HttpClient _probe = new() { Timeout = TimeSpan.FromMilliseconds(1200) };

    public WorkspaceStore(AppPaths paths)
    {
        _paths = paths;
        Devices = new List<Device>();
        Projects = new List<Project>();
        Scenes = new List<Scene>();
    }

    public List<Device> Devices { get; private set; }
    public List<Project> Projects { get; private set; }
    public List<Scene> Scenes { get; private set; }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        Devices = await JsonStore.LoadAsync(_paths.DevicesFile, () => new List<Device>(), ct).ConfigureAwait(false);
        Projects = await JsonStore.LoadAsync(_paths.ProjectsFile, () => new List<Project>(), ct).ConfigureAwait(false);
        Scenes = await JsonStore.LoadAsync(_paths.ScenesFile, () => new List<Scene>(), ct).ConfigureAwait(false);

        Migrate();
        Log.Info($"数据层载入：{Devices.Count} 台设备、{Projects.Count} 个工程、{Scenes.Count} 个场景");
    }

    /// <summary>补齐历史数据缺失的字段（与 Electron 版“旧项目补 ctrlToken”同样的思路）。</summary>
    private void Migrate()
    {
        foreach (var project in Projects)
        {
            if (string.IsNullOrWhiteSpace(project.CtrlToken))
                project.CtrlToken = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(project.BoardId)) project.BoardId = "esp32-devkit-v1";
            project.Pins ??= new List<PinAssignment>();
            project.Net ??= new NetworkConfig();
        }

        foreach (var device in Devices)
        {
            if (string.IsNullOrWhiteSpace(device.BoardId)) device.BoardId = "esp32-devkit-v1";
            if (string.IsNullOrWhiteSpace(device.Transport)) device.Transport = "serial";
        }
    }

    public Task SaveDevicesAsync(CancellationToken ct = default) => JsonStore.SaveAsync(_paths.DevicesFile, Devices, ct);

    public Task SaveProjectsAsync(CancellationToken ct = default) => JsonStore.SaveAsync(_paths.ProjectsFile, Projects, ct);

    public Task SaveScenesAsync(CancellationToken ct = default) => JsonStore.SaveAsync(_paths.ScenesFile, Scenes, ct);

    /// <summary>逐台探测在线状态；不抛异常，只把结果与原因写回 Device。</summary>
    public async Task ProbeDevicesAsync(IEnumerable<Device> devices, CancellationToken ct = default)
    {
        var ports = SerialPorts();
        foreach (var device in devices)
        {
            if (device.Transport is "serial")
            {
                var present = !string.IsNullOrWhiteSpace(device.Port) &&
                              ports.Contains(device.Port, StringComparer.OrdinalIgnoreCase);
                device.Online = present;
                device.LastError = present ? null : (string.IsNullOrWhiteSpace(device.Port) ? "未选择串口" : $"{device.Port} 未连接");
                if (present) device.LastSeenAt = DateTimeOffset.Now;
                continue;
            }

            // MQTT 需要常驻客户端与 broker，本阶段只登记，不假装连上。
            if (device.Transport is "mqtt")
            {
                device.Online = false;
                device.LastError = "MQTT 通道开发中（本阶段可登记，不参与探测）";
                continue;
            }

            if (string.IsNullOrWhiteSpace(device.Address))
            {
                device.Online = false;
                device.LastError = "未填写 IP";
                continue;
            }

            try
            {
                var url = device.Address.StartsWith("http", StringComparison.OrdinalIgnoreCase) && device.Address.Contains("://")
                    ? device.Address.TrimEnd('/')
                    : "http://" + device.Address.Trim().TrimEnd('/');
                _probe.Timeout = TimeSpan.FromSeconds(Math.Clamp(device.TimeoutSeconds, 1, 30));
                using var response = await _probe.GetAsync(url + "/api/state", ct).ConfigureAwait(false);
                device.Online = response.IsSuccessStatusCode;
                device.LastError = response.IsSuccessStatusCode ? null : $"HTTP {(int)response.StatusCode}";
                if (response.IsSuccessStatusCode) device.LastSeenAt = DateTimeOffset.Now;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
            {
                device.Online = false;
                device.LastError = "连接超时";
            }
            catch (Exception ex)
            {
                device.Online = false;
                device.LastError = ex.Message;
                Log.Error($"探测设备 {device.Name} 失败", ex);
            }
        }
    }

    private static string[] SerialPorts()
    {
        try
        {
            return System.IO.Ports.SerialPort.GetPortNames();
        }
        catch (Exception ex)
        {
            Log.Error("读取 COM 口失败", ex);
            return Array.Empty<string>();
        }
    }

    public Device CreateDevice(string name, string boardId, string transport) => new()
    {
        Name = name,
        BoardId = boardId,
        Transport = transport
    };

    public Scene CreateScene(string name) => new() { Name = name };
}