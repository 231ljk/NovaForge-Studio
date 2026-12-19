using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using NovaForge.Windows.Core;
using NovaForge.Windows.Models;
using NovaForge.Windows.Services;

namespace NovaForge.Windows.ViewModels;

/// <summary>
/// 首页：串口、工具链、局域网网关、Home Assistant、AI 五项真实状态的聚合面板。
/// 任何一项没就绪都如实展示原因，不画虚假的“已连接”绿点。
/// </summary>
public sealed class HomeViewModel : ObservableObject
{
    private const int MaxLines = 300;

    private readonly AppServices _services;
    private readonly Dispatcher _dispatcher = Application.Current.Dispatcher;
    private readonly Action<string>? _navigate;

    private SerialPortInfo? _selectedPort;
    private int _baudRate;
    private bool _serialOpen;
    private string _serialState = "未打开";
    private string _serialHint = "选择端口后点“打开”";
    private string _input = "help";
    private ToolchainStatus _toolchain;
    private string _gatewayText = "点“探测网关”检查本机 18700 端口";
    private string _haText;
    private string _aiText;
    private string _deviceText;
    private bool _busy;

    public HomeViewModel(AppServices services, Action<string>? navigate = null)
    {
        _services = services;
        _navigate = navigate;

        // 设备与项目都是 Electron 版同一份 JSON，加载后直接给首页用，不再另建副本。
        Devices = new ObservableCollection<Device>(services.Store.Devices);
        Projects = new ObservableCollection<Project>(services.Store.Projects);
        OpenPageCommand = new RelayCommand<string>(key => _navigate?.Invoke(key));

        _toolchain = services.Toolchain.Status;
        _baudRate = services.Settings.Current.BaudRate <= 0 ? 115200 : services.Settings.Current.BaudRate;
        _aiText = $"{services.Ai.Config.ModeLabel} · 模型 {services.Ai.Config.Model} · {(services.Ai.Config.Configured ? "已配置" : "未填写 Key")}";
        _haText = services.HomeAssistant.Config.BaseLabel;
        _deviceText = $"{services.Store.Devices.Count} 台设备 · {services.Store.Projects.Count} 个工程 · {services.Store.Scenes.Count} 个场景 · {BoardLibrary.Boards.Count} 块板卡";

        Ports = new ObservableCollection<SerialPortInfo>();
        Lines = new ObservableCollection<string>();
        BaudRates = new[] { 9600, 57600, 115200, 230400, 460800, 921600 };

        RefreshPortsCommand = new RelayCommand(RefreshPorts);
        OpenSerialCommand = new AsyncRelayCommand(OpenSerialAsync, () => !SerialOpen && SelectedPort is not null);
        CloseSerialCommand = new AsyncRelayCommand(CloseSerialAsync, () => SerialOpen);
        SendCommand = new AsyncRelayCommand(SendAsync, () => SerialOpen);
        ClearLinesCommand = new RelayCommand(() => Lines.Clear());
        DetectToolchainCommand = new AsyncRelayCommand(DetectToolchainAsync, () => !Busy);
        ProbeGatewayCommand = new AsyncRelayCommand(ProbeGatewayAsync, () => !Busy);
        TestHaCommand = new AsyncRelayCommand(TestHaAsync, () => !Busy);
        RefreshAllCommand = new AsyncRelayCommand(RefreshAllAsync, () => !Busy);

        services.Serial.LineReceived += OnLine;
        services.Serial.PortStateChanged += (_, open) => _dispatcher.Invoke(() => SerialOpen = open);

        AppendLine($"[{DateTime.Now:HH:mm:ss}] 原生客户端启动 · {Environment.OSVersion.VersionString}");
        AppendLine($"[数据] {services.Paths.UserData}");
        RefreshPorts();
    }

    public ObservableCollection<SerialPortInfo> Ports { get; }

    /// <summary>首页设备列表：与设备页共用同一批对象，在线状态会在探测后回写到卡片。</summary>
    public ObservableCollection<Device> Devices { get; }

    public ObservableCollection<Project> Projects { get; }

    /// <summary>快捷入口：参数是导航 key（devices / firmware / blocks / control / ha / ai / settings）。</summary>
    public ICommand OpenPageCommand { get; }

    public bool HasDevices => Devices.Count > 0;

    public string DeviceSummary => $"{Devices.Count} 台设备 · {Devices.Count(d => d.Online)} 台在线 · {Projects.Count} 个工程";

    public string BoardSummary => $"{BoardLibrary.Boards.Count} 块板卡 · {BoardLibrary.Boards.Select(b => b.Vendor).Distinct().Count()} 个厂商";

    public int BoardCount => BoardLibrary.Boards.Count;

    public string AccountLabel => AccountEmail;
    public IReadOnlyList<int> BaudRates { get; }
    public ObservableCollection<string> Lines { get; }

    public ICommand RefreshPortsCommand { get; }
    public ICommand OpenSerialCommand { get; }
    public ICommand CloseSerialCommand { get; }
    public ICommand SendCommand { get; }
    public ICommand ClearLinesCommand { get; }
    public ICommand DetectToolchainCommand { get; }
    public ICommand ProbeGatewayCommand { get; }
    public ICommand TestHaCommand { get; }
    public ICommand RefreshAllCommand { get; }

    public string AccountEmail => _services.Accounts.Current?.Email ?? "-";
    public string Version => "1.0.0 · 原生 WPF";
    public string DataDir => _services.Paths.UserData;
    public string SerialButtonLabel => SerialOpen ? "已打开" : "未打开";
    public string PortCountLabel => Ports.Count == 0 ? "未发现 COM 口" : $"发现 {Ports.Count} 个串口";

    public string SerialState
    {
        get => _serialState;
        private set => SetProperty(ref _serialState, value);
    }

    public SerialPortInfo? SelectedPort
    {
        get => _selectedPort;
        set
        {
            if (!SetProperty(ref _selectedPort, value)) return;
            SerialHint = value is null ? "未选择端口" : $"{value.Path} · {value.ChipHint}";
            RaiseCommands();
        }
    }

    public int BaudRate
    {
        get => _baudRate;
        set => SetProperty(ref _baudRate, value);
    }

    public bool SerialOpen
    {
        get => _serialOpen;
        private set
        {
            if (!SetProperty(ref _serialOpen, value)) return;
            OnPropertyChanged(nameof(SerialButtonLabel));
            RaiseCommands();
        }
    }

    public string SerialHint
    {
        get => _serialHint;
        private set => SetProperty(ref _serialHint, value);
    }

    public string Input
    {
        get => _input;
        set => SetProperty(ref _input, value);
    }

    public bool Busy
    {
        get => _busy;
        private set
        {
            if (!SetProperty(ref _busy, value)) return;
            RaiseCommands();
        }
    }

    public ToolchainStatus Toolchain
    {
        get => _toolchain;
        private set
        {
            if (!SetProperty(ref _toolchain, value)) return;
            OnPropertyChanged(nameof(ToolchainReadyLabel));
            OnPropertyChanged(nameof(ToolchainDetail));
            OnPropertyChanged(nameof(ToolchainCliPath));
            OnPropertyChanged(nameof(ToolchainEsptoolPath));
            OnPropertyChanged(nameof(ToolchainBuildDir));
            OnPropertyChanged(nameof(ToolchainChecked));
        }
    }

    public string ToolchainReadyLabel => _toolchain.Ready ? "arduino-cli 就绪" : "未检测到 arduino-cli";
    public string ToolchainDetail => _toolchain.Ready
        ? $"{_toolchain.VersionLabel} · {_toolchain.CoresLabel}"
        : "把 arduino-cli.exe 放进应用数据的 toolchain 目录，或在「设置」中指定路径后重新探测";
    public string ToolchainCliPath => _toolchain.CliPath ?? "未找到";
    public string ToolchainEsptoolPath => _toolchain.EsptoolPath ?? "未找到";
    public string ToolchainBuildDir => _toolchain.BuildDir;
    public string ToolchainChecked => $"探测于 {_toolchain.CheckedLabel}";

    public string GatewayText
    {
        get => _gatewayText;
        private set => SetProperty(ref _gatewayText, value);
    }

    public string HaText
    {
        get => _haText;
        private set => SetProperty(ref _haText, value);
    }

    public string AiText
    {
        get => _aiText;
        private set => SetProperty(ref _aiText, value);
    }

    public string DeviceText
    {
        get => _deviceText;
        private set => SetProperty(ref _deviceText, value);
    }

    private void RaiseCommands()
    {
        foreach (var command in new ICommand?[]
                 {
                     OpenSerialCommand, CloseSerialCommand, SendCommand,
                     DetectToolchainCommand, ProbeGatewayCommand, TestHaCommand, RefreshAllCommand
                 })
            (command as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }

    private void RefreshPorts()
    {
        try
        {
            var previous = SelectedPort?.Path;
            var list = _services.Serial.GetPorts();
            Ports.Clear();
            foreach (var port in list) Ports.Add(port);

            SelectedPort = Ports.FirstOrDefault(p => string.Equals(p.Path, previous, StringComparison.OrdinalIgnoreCase))
                           ?? Ports.FirstOrDefault();
            OnPropertyChanged(nameof(PortCountLabel));
        }
        catch (Exception ex)
        {
            Log.Error("刷新串口列表失败", ex);
            SerialHint = "刷新失败：" + ex.Message;
            AppendLine("[串口] 刷新失败：" + ex.Message);
        }
    }

    private async Task OpenSerialAsync()
    {
        if (SelectedPort is null) return;
        var portName = SelectedPort.Path;
        var baud = BaudRate;
        Busy = true;
        try
        {
            var message = string.Empty;
            var opened = await Task.Run(() => _services.Serial.Open(portName, baud, out message));
            SerialOpen = _services.Serial.IsOpen;
            SerialState = opened ? $"已打开 {portName} @ {baud}" : "打开失败";
            AppendLine(opened ? $"[串口] 已打开 {portName} @ {baud}" : $"[串口] {portName} 打开失败：{message}");
        }
        finally
        {
            Busy = false;
        }
    }

    private Task CloseSerialAsync()
    {
        _services.Serial.Close();
        SerialOpen = false;
        SerialState = "已关闭";
        AppendLine("[串口] 已关闭");
        return Task.CompletedTask;
    }

    private Task SendAsync()
    {
        var text = Input;
        if (string.IsNullOrEmpty(text)) return Task.CompletedTask;
        if (!_services.Serial.Write(text, out var message))
        {
            AppendLine("[串口] " + message);
            return Task.CompletedTask;
        }

        AppendLine("> " + text);
        Input = string.Empty;
        return Task.CompletedTask;
    }

    private async Task DetectToolchainAsync()
    {
        Busy = true;
        try
        {
            Toolchain = await _services.Toolchain.DetectAsync();
            AppendLine($"[工具链] {Toolchain.ReadyLabel}：{Toolchain.CliPath ?? "未找到 arduino-cli.exe"}");
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task ProbeGatewayAsync()
    {
        Busy = true;
        try
        {
            var info = await _services.Gateway.ProbeAsync();
            GatewayText = info.Reachable ? $"已连接 {info.BaseUrl} · {info.App} {info.Version}".Trim() : info.Message;
            AppendLine("[网关] " + GatewayText);
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task TestHaAsync()
    {
        Busy = true;
        try
        {
            var summary = await _services.HomeAssistant.PingAsync();
            if (!summary.Connected)
            {
                HaText = summary.Message;
            }
            else
            {
                var (ok, entities, message) = await _services.HomeAssistant.LoadStatesAsync();
                HaText = ok ? $"HA {summary.Version} 已连接 · {entities.Count} 个实体" : $"HA 已连接，读取实体失败：{message}";
            }

            AppendLine("[Home Assistant] " + HaText);
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task RefreshAllAsync()
    {
        Busy = true;
        try
        {
            RefreshPorts();
            Toolchain = await _services.Toolchain.DetectAsync();
            DeviceText = $"{_services.Store.Devices.Count} 台设备 · {_services.Store.Projects.Count} 个工程 · {_services.Store.Scenes.Count} 个场景 · {BoardLibrary.Boards.Count} 块板卡";
            AiText = $"{_services.Ai.Config.ModeLabel} · 模型 {_services.Ai.Config.Model}";
            HaText = _services.HomeAssistant.Config.BaseLabel;
            AppendLine("[刷新] 串口 / 工具链 / 本地数据已重新读取");
        }
        finally
        {
            Busy = false;
        }
    }

    private void OnLine(object? sender, string line) => _dispatcher.BeginInvoke(new Action(() => AppendLine(line)));

    private void AppendLine(string text)
    {
        Lines.Add(text);
        while (Lines.Count > MaxLines) Lines.RemoveAt(0);
    }
}