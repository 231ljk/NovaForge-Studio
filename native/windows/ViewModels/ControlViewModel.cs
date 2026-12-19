using System.Collections.ObjectModel;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows.Input;
using NovaForge.Windows.Core;
using NovaForge.Windows.Models;
using NovaForge.Windows.Services;

namespace NovaForge.Windows.ViewModels;

/// <summary>控制页日志行。Kind：log / rx / tx / err。</summary>
public sealed class ControlLine
{
    public ControlLine(string kind, string text)
    {
        Kind = kind;
        Text = text;
        Time = DateTime.Now.ToString("HH:mm:ss");
    }

    public string Kind { get; }
    public string Time { get; }
    public string Text { get; }

    public string Badge => Kind switch
    {
        "rx" => "收",
        "tx" => "发",
        "err" => "错",
        _ => "记"
    };
}

/// <summary>
/// 控制页（阶段 B1）：引脚映射、串口文本命令、HTTP /api/state 轮询、Home Assistant 状态推送。
/// 不实现 WebSocket 实时流与自动发现；能力边界如实写在界面提示里。
/// </summary>
public sealed class ControlViewModel : ObservableObject, IDisposable
{
    private readonly AppServices _services;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(5) };
    private readonly System.Windows.Threading.DispatcherTimer _pollTimer;
    private readonly string _settingsPath;

    private Choice? _boardChoice;
    private Choice? _projectChoice;
    private Choice? _deviceChoice;
    private PinAssignment? _pin;
    private SerialPortInfo? _portOption;
    private Choice? _modeChoice;
    private Choice? _haTypeChoice;

    private string _label = "板载 LED";
    private int _gpio = 2;
    private string _mode = "output";
    private string _haType = "switch";
    private bool _ledOn;
    private bool _busy;
    private bool _autoPoll;
    private int _pollSeconds = 5;
    private string _status = "选择板卡与引脚，配置端点后即可开关本机 LED";
    private string _lastPoll = "尚未读取";
    private string _stateText = "{}";
    private string _haUrl = "http://homeassistant.local:8123";
    private string _haToken = string.Empty;
    private string _haEntity = "switch.novaforge_led";
    private string _haName = "NovaForge 本地 LED";
    private string _haStatus = "填 HA 地址与长期令牌后，可把 LED 状态写进 Home Assistant";
    private string _haPayload = string.Empty;
    private string _customCommand = "SET 2 1";
    private string _customResponse = "（无返回）";
    private int _pwmValue = 50;

    public ControlViewModel(AppServices services)
    {
        _services = services;
        var paths = services.Paths;
        _settingsPath = Path.Combine(paths.UserData, "control-settings.json");

        Boards = new ObservableCollection<Choice>(BoardLibrary.Boards
            .OrderBy(b => b.Vendor).ThenBy(b => b.Name)
            .Select(b => new Choice(b.Id, b.Name, $"{b.Chip} · {b.FamilyLabel}")));

        Modes = new ObservableCollection<Choice>
        {
            new("output", "输出", "高/低电平，驱动 LED 或继电器"),
            new("input", "输入", "读取电平，不主动驱动"),
            new("input_pullup", "输入上拉", "内部上拉，按键对地"),
            new("pwm", "PWM", "0-255 占空比，" + "需要固件支持"),
            new("adc", "ADC", "模拟采样，仅部分引脚")
        };

        HaTypes = new ObservableCollection<Choice>
        {
            new("switch", "switch", "可写开关实体"),
            new("binary_sensor", "binary_sensor", "只读通断实体"),
            new("sensor", "sensor", "数值实体（PWM/ADC）")
        };

        _pollTimer = new System.Windows.Threading.DispatcherTimer();
        _pollTimer.Tick += async (_, _) =>
        {
            if (!AutoPoll) return;
            await PollAsync().ConfigureAwait(true);
        };

        ToggleCommand = new AsyncRelayCommand(ToggleAsync, () => !Busy && _pin is not null);
        QueryCommand = new AsyncRelayCommand(PollAsync, () => !Busy && _pin is not null);
        SendCommand = new AsyncRelayCommand(SendCustomAsync, () => !Busy);
        ProbeCommand = new AsyncRelayCommand(ProbeAsync, () => !Busy && _pin is not null);
        ApplyPinCommand = new AsyncRelayCommand(ApplyPinAsync, () => !Busy);
        AddPinCommand = new RelayCommand(AddPin);
        RemovePinCommand = new RelayCommand(RemovePin);
        SaveCommand = new RelayCommand(SaveSettings);
        PushHaCommand = new AsyncRelayCommand(PushHaAsync, () => !Busy && _pin is not null);
        CopyCommand = new RelayCommand(CopyPayload);
        ClearCommand = new RelayCommand(() => Lines.Clear());
        RefreshCommand = new RelayCommand(RefreshEverything);

        LoadSettings();
        RefreshChoices();
        LoadSettings();
    }

    // 选择器与集合

    public ObservableCollection<Choice> Boards { get; }
    public ObservableCollection<Choice> Projects { get; } = new();
    public ObservableCollection<Choice> Devices { get; } = new();
    public ObservableCollection<Choice> Modes { get; }
    public ObservableCollection<Choice> HaTypes { get; }
    public ObservableCollection<SerialPortInfo> Ports { get; } = new();
    public ObservableCollection<PinAssignment> Pins { get; } = new();
    public ObservableCollection<PinCapability> Capabilities { get; } = new();
    public ObservableCollection<ControlLine> Lines { get; } = new();

    public Choice? SelectedBoard
    {
        get => _boardChoice;
        set
        {
            if (!SetProperty(ref _boardChoice, value)) return;
            var board = BoardLibrary.Get(value?.Key);
            if (board is not null && Pins.Count == 0 && _projectChoice is null)
            {
                Label = "板载 LED";
                Gpio = BoardPins.DefaultLedGpio(board);
                Pins.Add(new PinAssignment { Label = Label, Gpio = Gpio, Mode = _mode });
            }
            SelectedPin = Pins.FirstOrDefault(p => p.Gpio == BoardPins.DefaultLedGpio(board)) ?? Pins.FirstOrDefault();
            RebuildCapabilities();
        }
    }

    public Choice? SelectedProject
    {
        get => _projectChoice;
        set
        {
            if (!SetProperty(ref _projectChoice, value)) return;
            var project = _services.Store.Projects.FirstOrDefault(p => p.Id == value?.Key);
            if (project is null) return;
            var board = project.Board ?? BoardLibrary.Get(project.BoardId);
            if (board is not null) _boardChoice = Boards.FirstOrDefault(c => c.Key == board.Id) ?? _boardChoice;
            Pins.Clear();
            foreach (var pin in project.Pins) Pins.Add(pin);
            if (Pins.Count == 0) Pins.Add(new PinAssignment());
            SelectedPin = Pins.FirstOrDefault();
            OnPropertyChanged(nameof(SelectedBoard));
            RebuildCapabilities();
            Status = "已载入工程：" + project.Name;
        }
    }

    public Choice? SelectedDevice
    {
        get => _deviceChoice;
        set
        {
            if (!SetProperty(ref _deviceChoice, value)) return;
            var device = _services.Store.Devices.FirstOrDefault(d => d.Id == value?.Key);
            if (device is null) return;
            _portOption = Ports.FirstOrDefault(p => p.Path == device.Port);
            OnPropertyChanged(nameof(SelectedPort));
            OnPropertyChanged(nameof(EndpointLabel));
            OnPropertyChanged(nameof(IsWifi));
            OnPropertyChanged(nameof(IsSerial));
            Status = $"设备 {device.Name} · {device.TransportLabel}";
        }
    }

    /// <summary>设备编辑态端口（用于从端口下拉切换）。</summary>
    public SerialPortInfo? SelectedPort
    {
        get => _portOption;
        set
        {
            if (!SetProperty(ref _portOption, value) || value is null) return;
            var device = SelectedDevice;
            if (device is null) return;
            OnPropertyChanged(nameof(IsWifi));
            OnPropertyChanged(nameof(IsSerial));
            OnPropertyChanged(nameof(EndpointLabel));
        }
    }

    private Device? SelectedDeviceEntity => _services.Store.Devices.FirstOrDefault(d => d.Id == _deviceChoice?.Key);

    public bool IsWifi => SelectedDeviceEntity is { Transport: "wifi" };
    public bool IsSerial => !IsWifi;
    public string TransportLabel => IsWifi ? "Wi-Fi HTTP" : "USB 串口";

    public void RefreshChoices()
    {
        Projects.Clear();
        Devices.Clear();
        foreach (var project in _services.Store.Projects)
        {
            Projects.Add(new Choice(project.Id, project.Name, project.ModeLabel + " · " + project.BoardLabel));
        }
        foreach (var device in _services.Store.Devices)
        {
            Devices.Add(new Choice(device.Id, device.Name, device.TransportLabel + " · " + device.Endpoint));
        }
        if (_projectChoice is not null) _projectChoice = Projects.FirstOrDefault(c => c.Key == _projectChoice.Key) ?? Projects.FirstOrDefault();
        if (_deviceChoice is not null) _deviceChoice = Devices.FirstOrDefault(c => c.Key == _deviceChoice.Key) ?? Devices.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedProject));
        OnPropertyChanged(nameof(SelectedDevice));
        OnPropertyChanged(nameof(PinsHint));
        RefreshPorts();
        if (_projectChoice is null) _projectChoice = null;
        if (_projectChoice is null && Projects.Count == 0) Status = "还没有工程：可在固件/新建工程页创建";
        base.OnPropertyChanged(nameof(HasProject));
    }

    public bool HasProject => Projects.Count > 0;
    public string PinsHint => Pins.Count == 0 ? "还没有引脚：点「新增引脚」" : $"{Pins.Count} 个引脚";

    private void RefreshPorts()
    {
        var list = _services.Serial.GetPorts();
        Ports.Clear();
        foreach (var port in list) Ports.Add(port);
        if (_portOption is null) _portOption = Ports.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedPort));
        OnPropertyChanged(nameof(PortsLabel));
        var device = SelectedDeviceEntity;
        if (device is not null && string.IsNullOrWhiteSpace(device.Port) && Ports.Count == 0)
            Status = "未发现 COM 口，插线后点「刷新」";
    }

    public string PortsLabel => Ports.Count == 0 ? "未发现串口" : Ports.Count + " 个串口";
    public string ProjectLabel => SelectedProject?.Label ?? "未选工程";
    public string DeviceLabel => SelectedDevice?.Label ?? "未选设备";
    public string BoardLabel => SelectedBoard?.Label ?? "未选择板卡";

    // 引脚

    public PinAssignment? SelectedPin
    {
        get => _pin;
        set
        {
            if (!SetProperty(ref _pin, value) || value is null) return;
            Label = value.Label;
            Gpio = value.Gpio;
            Mode = value.Mode;
            _modeChoice = Modes.FirstOrDefault(m => m.Key == value.Mode);
            OnPropertyChanged(nameof(SelectedMode));
            OnPropertyChanged(nameof(HintText));
        }
    }

    public string GpioText
    {
        get => _gpio.ToString();
        set
        {
            if (int.TryParse(value, out var gpio) && gpio is >= 0 and <= 48)
            {
                _gpio = gpio;
                OnPropertyChanged();
            }
        }
    }

    public int Gpio
    {
        get => _gpio;
        set
        {
            if (!SetProperty(ref _gpio, value)) return;
            OnPropertyChanged(nameof(GpioText));
            OnPropertyChanged(nameof(GpioLabel));
        }
    }

    public string Label
    {
        get => _label;
        set => SetProperty(ref _label, value);
    }

    public string Mode
    {
        get => _mode;
        set
        {
            if (!SetProperty(ref _mode, value)) return;
            _modeChoice = Modes.FirstOrDefault(m => m.Key == value);
            OnPropertyChanged(nameof(SelectedMode));
            OnPropertyChanged(nameof(ModeLabel));
        }
    }

    public Choice? SelectedMode
    {
        get => _modeChoice;
        set
        {
            if (!SetProperty(ref _modeChoice, value)) return;
            _mode = value?.Key ?? "output";
            OnPropertyChanged(nameof(ModeLabel));
            RaiseCommands();
        }
    }

    public string ModeLabel => Modes.FirstOrDefault(m => m.Key == _mode)?.Label ?? "输出";

    public string HintText => _pin is null
        ? "选择工程后载入引脚；板卡能力写在下方"
        : $"{_pin.Label} · GPIO {_pin.Gpio} · {ModeLabel}";

    public string GpioLabel => "GPIO " + _gpio;

    private void AddPin()
    {
        var board = BoardLibrary.Get(SelectedBoard?.Key);
        var pin = new PinAssignment
        {
            Label = "新引脚 " + (Pins.Count + 1),
            Gpio = BoardPins.DefaultLedGpio(board),
            Mode = "output"
        };
        Pins.Add(pin);
        SelectedPin = pin;
        OnPropertyChanged(nameof(PinsHint));
        Status = "已新增引脚（未保存到工程，点「应用到工程」落盘）";
    }

    private void RemovePin()
    {
        if (_pin is null) return;
        var index = Pins.IndexOf(_pin);
        Pins.Remove(_pin);
        SelectedPin = Pins.ElementAtOrDefault(Math.Max(0, index - 1));
        OnPropertyChanged(nameof(PinsHint));
        Status = "已移除引脚（点「应用到工程」落盘生效）";
    }

    private void RebuildCapabilities()
    {
        Capabilities.Clear();
        var board = BoardLibrary.Get(SelectedBoard?.Key) ?? _services.Store.Projects.FirstOrDefault()?.Board;
        foreach (var capability in BoardPins.Get(board)) Capabilities.Add(capability);
        OnPropertyChanged(nameof(BoardLabel));
        OnPropertyChanged(nameof(CapabilitiesHint));
    }

    public string CapabilitiesHint => Capabilities.Count == 0
        ? "该板卡暂无能力表"
        : Capabilities.Count + " 个可用 IO · 不含 flash 专用口";

    // 端点与状态

    private string BaseAddress
    {
        get
        {
            var device = SelectedDeviceEntity;
            var address = device?.Address ?? string.Empty;
            if (address.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return address.TrimEnd('/');
            return address.Trim().Length > 0 ? "http://" + address.Trim().TrimEnd('/') : string.Empty;
        }
    }

    public string EndpointLabel => BaseAddress.Length > 0 ? BaseAddress : "未填设备 IP（仅串口）";

    public bool LedOn
    {
        get => _ledOn;
        private set
        {
            if (SetProperty(ref _ledOn, value)) OnPropertyChanged(nameof(LedLabel));
        }
    }

    public string LedLabel => _ledOn ? "LED：已点亮" : "LED：已熄灭";

    public string LastPoll
    {
        get => _lastPoll;
        private set => SetProperty(ref _lastPoll, value);
    }

    public string StateText
    {
        get => _stateText;
        private set => SetProperty(ref _stateText, value);
    }

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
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

    public bool AutoPoll
    {
        get => _autoPoll;
        set
        {
            if (!SetProperty(ref _autoPoll, value)) return;
            if (value) _pollTimer.Start();
            else _pollTimer.Stop();
            OnPropertyChanged(nameof(AutoLabel));
        }
    }

    public string AutoLabel => _autoPoll ? "自动刷新 · 每 " + _pollSeconds + "s" : "手动刷新";

    public int PollSeconds
    {
        get => _pollSeconds;
        set
        {
            var seconds = Math.Clamp(value, 2, 60);
            if (!SetProperty(ref _pollSeconds, seconds)) return;
            _pollTimer.Interval = TimeSpan.FromSeconds(seconds);
            OnPropertyChanged(nameof(PollLabel));
            OnPropertyChanged(nameof(AutoLabel));
        }
    }

    public string PollLabel => _pollSeconds + " 秒";

    public int PwmValue
    {
        get => _pwmValue;
        set => SetProperty(ref _pwmValue, Math.Clamp(value, 0, 255));
    }

    // 自定义命令

    public string CustomCommand
    {
        get => _customCommand;
        set => SetProperty(ref _customCommand, value);
    }

    public string CustomResponse
    {
        get => _customResponse;
        private set => SetProperty(ref _customResponse, value);
    }

    // Home Assistant

    public string HaUrl
    {
        get => _haUrl;
        set => SetProperty(ref _haUrl, value);
    }

    public string HaToken
    {
        get => _haToken;
        set
        {
            if (!SetProperty(ref _haToken, value)) return;
            OnPropertyChanged(nameof(HaTokenLabel));
        }
    }

    public string HaTokenLabel => string.IsNullOrWhiteSpace(_haToken) ? "未填写" : "已填写（仅存本机）";

    public string HaEntity
    {
        get => _haEntity;
        set
        {
            if (!SetProperty(ref _haEntity, value)) return;
            OnPropertyChanged(nameof(HaEntityLabel));
        }
    }

    public string HaEntityLabel => string.IsNullOrWhiteSpace(_haEntity) ? "实体 ID 必填" : _haEntity;

    public string HaName
    {
        get => _haName;
        set => SetProperty(ref _haName, value);
    }

    public Choice? SelectedHaType
    {
        get => _haTypeChoice;
        set
        {
            if (!SetProperty(ref _haTypeChoice, value)) return;
            _haType = value?.Key ?? "switch";
        }
    }

    public string HaStatus
    {
        get => _haStatus;
        private set => SetProperty(ref _haStatus, value);
    }

    public string HaPayload
    {
        get => _haPayload;
        private set => SetProperty(ref _haPayload, value);
    }

    public string TraceSummary => Lines.Count == 0 ? "暂无记录" : Lines.Count + " 条记录";

    // Commands

    public ICommand ToggleCommand { get; }
    public ICommand QueryCommand { get; }
    public ICommand SendCommand { get; }
    public ICommand ProbeCommand { get; }
    public ICommand ApplyPinCommand { get; }
    public ICommand AddPinCommand { get; }
    public ICommand RemovePinCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand PushHaCommand { get; }
    public ICommand CopyCommand { get; }
    public ICommand ClearCommand { get; }
    public ICommand RefreshCommand { get; }

    private void RaiseCommands()
    {
        foreach (var command in new ICommand[]
                 {
                     ToggleCommand, QueryCommand, SendCommand, ProbeCommand, ApplyPinCommand, PushHaCommand
                 })
        {
            switch (command)
            {
                case AsyncRelayCommand asyncCommand: asyncCommand.RaiseCanExecuteChanged(); break;
                case RelayCommand relay: relay.RaiseCanExecuteChanged(); break;
            }
        }
    }

    private void RefreshEverything()
    {
        RefreshChoices();
        RebuildCapabilities();
        Status = "已刷新：" + Projects.Count + " 个工程 / " + Devices.Count + " 台设备 / " + Ports.Count + " 个串口";
        Append("log", Status);
    }

    // 动作

    private async Task ToggleAsync()
    {
        var next = !_ledOn;
        LedOn = next;
        var applied = await SetPinAsync(next ? 1 : 0).ConfigureAwait(true);
        if (!applied) LedOn = !next;
        OnPropertyChanged(nameof(HaPayload));
    }

    private async Task<bool> SetPinAsync(int value)
    {
        if (_pin is null) return false;
        var payload = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["pin"] = _pin.Gpio,
            ["mode"] = _mode == "output" ? "output" : _mode,
            ["value"] = value
        });
        var device = SelectedDeviceEntity;
        if (device is { Transport: "wifi" } && BaseAddress.Length > 0)
        {
            try
            {
                using var response = await _http.PostAsync(BaseAddress + "/api/set",
                    new StringContent(payload, Encoding.UTF8, "application/json")).ConfigureAwait(true);
                var body = await response.Content.ReadAsStringAsync().ConfigureAwait(true);
                Append(response.IsSuccessStatusCode ? "tx" : "err",
                    $"POST /api/set pin={_pin.Gpio} value={value} → {(int)response.StatusCode} {Truncate(body, 160)}");
                Status = response.IsSuccessStatusCode ? "写入成功" : $"写入失败 HTTP {(int)response.StatusCode}";
                if (response.IsSuccessStatusCode) StateText = body.Length > 2 ? body : StateText;
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex)
            {
                Append("err", "HTTP 写入失败：" + ex.Message);
                Status = "HTTP 不可达：" + ex.Message;
                return false;
            }
        }

        var command = $"SET {_pin.Gpio} {value}\n";
        var ok = _services.Serial.Write(command, out var message);
        Append(ok ? "tx" : "err", ok ? "串口 " + Truncate(command, 40) : "串口写入失败：" + message);
        Status = ok ? "已写入串口" : "写入失败：" + message;
        return ok;
    }

    private async Task PollAsync()
    {
        if (Busy) return;
        Busy = true;
        try
        {
            if (BaseAddress.Length > 0)
            {
                try
                {
                    var raw = await _http.GetStringAsync(BaseAddress + "/api/state").ConfigureAwait(true);
                    StateText = Pretty(raw);
                    LedOn = raw.Contains("\"led\":true") || raw.Contains("\"value\":1");
                    LastPoll = "刚刚 · " + DateTime.Now.ToString("HH:mm:ss");
                    Status = "已读 /api/state";
                    Append("rx", "GET /api/state → " + Truncate(raw, 200));
                }
                catch (Exception ex)
                {
                    LastPoll = "读取失败";
                    Status = "读取失败：" + ex.Message;
                    Append("err", ex.Message);
                }
            }
            else
            {
                Status = "未填设备 IP：串口无法主动读状态，请打开固件页串口监视器";
                Append("err", Status);
            }
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task SendCustomAsync()
    {
        Busy = true;
        try
        {
            var command = (_customCommand ?? string.Empty).Trim();
            if (command.Length == 0) return;
            if (command.StartsWith("GET ", StringComparison.OrdinalIgnoreCase))
            {
                var path = command[4..].Trim();
                if (BaseAddress.Length == 0)
                {
                    CustomResponse = "没有可用的设备 IP";
                    return;
                }
                try
                {
                    var raw = await _http.GetStringAsync(BaseAddress + (path.StartsWith('/') ? path : "/" + path)).ConfigureAwait(true);
                    CustomResponse = Pretty(raw);
                    LastPoll = "刚刚";
                }
                catch (Exception ex)
                {
                    CustomResponse = "GET 失败：" + ex.Message;
                }
                return;
            }

            var serial = command.Replace("SET ", string.Empty, StringComparison.OrdinalIgnoreCase);
            var parts = serial.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var built = parts.Length >= 2 ? $"SET {parts[0]} {parts[1]}\n" : command + "\n";
            var ok = _services.Serial.Write(built, out var message);
            CustomResponse = ok ? "已发送：" + built.Trim() : "发送失败：" + message;
            Append(ok ? "tx" : "err", "自定义 " + CustomResponse);
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task ProbeAsync()
    {
        if (_pin is null) return;
        Busy = true;
        try
        {
            if (BaseAddress.Length == 0) return;
            try
            {
                var raw = await _http.GetStringAsync(BaseAddress + "/api/state").ConfigureAwait(true);
                Append("rx", "探测 OK · " + Truncate(raw, 120));
                Status = "探测 OK：端点可用";
            }
            catch (Exception ex)
            {
                Append("err", "探测失败：" + ex.Message);
                Status = "探测失败，检查 IP 与固件";
            }
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task ApplyPinAsync()
    {
        if (_pin is null)
        {
            Status = "先选一个引脚";
            return;
        }

        if (_projectChoice is null)
        {
            Status = "选固件工程后才能保存引脚（只改内存不落盘）";
            _pin.Gpio = _gpio;
            _pin.Label = _label;
            _pin.Mode = _mode;
            return;
        }

        var project = _services.Store.Projects.FirstOrDefault(p => p.Id == _projectChoice.Key);
        if (project is null) return;
        _pin.Gpio = _gpio;
        _pin.Mode = _mode;
        _pin.Label = _label;
        _pin.HaType = _haType;
        project.Pins = Pins.ToList();
        var modeWas = _pin.Mode;
        await _services.Store.SaveProjectsAsync().ConfigureAwait(true);
        Status = $"已保存 {_pin.Label} · GPIO {_pin.Gpio} · {ModeLabel}（工程 {project.Name}）";
        Append("log", "引脚落盘：" + Truncate(JsonSerializer.Serialize(Pins), 200));
        if (modeWas.Length > 0)
        {
            OnPropertyChanged(nameof(SelectedPin));
        }
    }

    private void CopyPayload()
    {
        try
        {
            var payload = BuildPayload(null);
            System.Windows.Clipboard.SetText(payload);
            HaStatus = "已复制 HA 状态 JSON，可直接 POST 到 /api/states/" + _haEntity;
        }
        catch (Exception ex)
        {
            HaStatus = "复制失败：" + ex.Message;
        }
    }

    private string BuildPayload(Device? device)
    {
        var payload = new Dictionary<string, object?>
        {
            ["state"] = _ledOn ? "on" : "off",
            ["attributes"] = new Dictionary<string, object?>
            {
                ["friendly_name"] = string.IsNullOrWhiteSpace(_haName) ? "NovaForge 设备" : _haName,
                ["novaforge_gpio"] = _pin?.Gpio,
                ["novaforge_mode"] = ModeLabel,
                ["novaforge_device"] = SelectedDeviceEntity?.Name ?? "未绑定",
                ["novaforge_board"] = BoardLabel
            }
        };
        return JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
    }

    private async Task PushHaAsync()
    {
        if (_pin is null) return;
        if (string.IsNullOrWhiteSpace(_haUrl) || string.IsNullOrWhiteSpace(_haToken) ||
            string.IsNullOrWhiteSpace(_haEntity))
        {
            HaStatus = "请先填写 HA 地址、长期令牌与实体 ID";
            return;
        }

        Busy = true;
        try
        {
            var baseUrl = _haUrl.TrimEnd('/');
            var body = JsonSerializer.Serialize(new
            {
                state = _haType == "sensor" ? (_pwmValue).ToString() : (_ledOn ? "on" : "off"),
                attributes = new Dictionary<string, object?>
                {
                    ["friendly_name"] = _haName,
                    ["novaforge_gpio"] = _pin.Gpio,
                    ["novaforge_mode"] = ModeLabel,
                    ["novaforge_board"] = BoardLabel
                }
            });
            using var request = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/states/" + _haEntity.Trim())
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _haToken.Trim());
            using var response = await _http.SendAsync(request).ConfigureAwait(true);
            var text = await response.Content.ReadAsStringAsync().ConfigureAwait(true);
            HaPayload = Pretty(body);
            HaStatus = response.IsSuccessStatusCode
                ? $"写入 HA 成功 · {_haEntity} → {(_ledOn ? "on" : "off")}"
                : $"HA 返回 {(int)response.StatusCode}：{Truncate(text, 160)}";
            Append(response.IsSuccessStatusCode ? "rx" : "err", "HA POST " + _haEntity);
        }
        catch (Exception ex)
        {
            HaStatus = "HA 推送失败：" + ex.Message;
            Append("err", "HA：" + ex.Message);
        }
        finally
        {
            Busy = false;
        }
    }

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(_settingsPath)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(_settingsPath));
            var root = doc.RootElement;
            _haUrl = Str(root, "haUrl", _haUrl);
            _haToken = Str(root, "haToken", _haToken);
            _haEntity = Str(root, "haEntity", _haEntity);
            _haName = Str(root, "haName", _haName);
            _haType = Str(root, "haType", _haType);
            _pollSeconds = Math.Clamp(root.TryGetProperty("pollSeconds", out var p) && p.TryGetInt32(out var ps) ? ps : _pollSeconds, 2, 60);
            _autoPoll = root.TryGetProperty("autoPoll", out var ap) && ap.ValueKind == JsonValueKind.True;
            _pwmValue = root.TryGetProperty("pwmValue", out var pw) && pw.TryGetInt32(out var pv) ? pv : _pwmValue;
        }
        catch (Exception ex)
        {
            Append("err", "读取控制设置失败，" + ex.Message);
        }

        OnPropertyChanged(nameof(HaUrl));
        OnPropertyChanged(nameof(HaToken));
        OnPropertyChanged(nameof(HaEntity));
        OnPropertyChanged(nameof(HaName));
        OnPropertyChanged(nameof(HaTokenLabel));
        OnPropertyChanged(nameof(HaEntityLabel));
        _haTypeChoice = HaTypes.FirstOrDefault(t => t.Key == _haType) ?? HaTypes.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedHaType));
        OnPropertyChanged(nameof(PollSeconds));
        OnPropertyChanged(nameof(AutoPoll));
        OnPropertyChanged(nameof(LedOn));
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
            File.WriteAllText(_settingsPath, JsonSerializer.Serialize(new
            {
                haUrl = _haUrl,
                haToken = _haToken,
                haEntity = _haEntity,
                haName = _haName,
                haType = _haType,
                pollSeconds = _pollSeconds,
                autoPoll = _autoPoll,
                pwmValue = _pwmValue
            }, new JsonSerializerOptions { WriteIndented = true }));
            Status = "控制设置已保存（HA 令牌只在本机）";
            Append("log", "设置写入 " + _settingsPath);
        }
        catch (Exception ex)
        {
            Status = "保存失败：" + ex.Message;
            Append("err", Status);
        }
    }

    public void ApplyLoaded()
    {
        _pollTimer.Interval = TimeSpan.FromSeconds(_pollSeconds);
        if (_autoPoll) _pollTimer.Start();
        RebuildCapabilities();
        OnPropertyChanged(nameof(HaUrl));
        OnPropertyChanged(nameof(HaToken));
        OnPropertyChanged(nameof(HaEntity));
        OnPropertyChanged(nameof(HaName));
        OnPropertyChanged(nameof(PollSeconds));
    }

    public void Dispose()
    {
        _pollTimer.Stop();
        _http.Dispose();
    }

    private void Append(string kind, string text)
    {
        Lines.Add(new ControlLine(kind, text));
        while (Lines.Count > 400) Lines.RemoveAt(0);
        OnPropertyChanged(nameof(TraceSummary));
    }

    private static string Pretty(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw);
            return JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions { WriteIndented = true });
        }
        catch
        {
            return raw;
        }
    }

    private static string Truncate(string? text, int max)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        return text.Length <= max ? text.Replace("\r", " ").Replace("\n", " ") : text[..max].Replace("\r", " ").Replace("\n", " ") + "…";
    }

    private static string Str(JsonElement root, string name, string fallback) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? fallback
            : fallback;
}