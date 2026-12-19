using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using NovaForge.Windows.Core;
using NovaForge.Windows.Models;
using NovaForge.Windows.Services;

namespace NovaForge.Windows.ViewModels;

/// <summary>下拉选项：Key 参与逻辑，Label 给人看。</summary>
public sealed record Choice(string Key, string Label, string Hint = "")
{
    public override string ToString() => Label;
}

/// <summary>设备页：增删改查 + 探测 + 串口连接 + Wi-Fi 状态读取。所有失败都会回显真实原因。</summary>
public sealed class DevicesViewModel : ObservableObject
{
    private readonly AppServices _services;
    private Device? _selected;
    private bool _editorOpen;
    private bool _isNew;
    private string _editorTitle = "新建设备";
    private string _draftName = "新设备";
    private string _draftBoardId = "esp32-devkit-v1";
    private string _draftTransport = "serial";
    private string _draftPort = string.Empty;
    private string _draftAddress = string.Empty;
    private string _draftNote = string.Empty;
    private int _draftTimeout = 3;
    private string _filter = string.Empty;
    private string _status = "点「探测全部」检查串口在位与 HTTP /api/state 可达性";
    private string _lastProbe = "尚未探测";
    private bool _busy;
    private string _selectedPort = string.Empty;
    private SerialPortInfo? _portOption;

    public DevicesViewModel(AppServices services)
    {
        _services = services;

        Boards = new ObservableCollection<Choice>(BoardLibrary.Boards
            .OrderBy(b => b.Vendor)
            .ThenBy(b => b.Name)
            .Select(b => new Choice(b.Id, b.Name, $"{b.Chip} · {b.FamilyLabel} · {b.MemoryLabel()}")));

        Transports = new ObservableCollection<Choice>
        {
            new("serial", "USB 串口", "Arduino/demo 板直连；通过 SerialPort 打开"),
            new("wifi", "Wi-Fi HTTP", "局域网 IP，控制接口 /api/state"),
            new("mqtt", "MQTT", "阶段 B1 只登记，不参与探测：需要常驻 broker 客户端")
        };

        Pins = new ObservableCollection<PinAssignment>(_services.Store.Projects.FirstOrDefault()?.Pins ??
                                                      new List<PinAssignment>());

        Devices = new ObservableCollection<Device>(_services.Store.Devices);
        FilteredDevices = new ObservableCollection<Device>(Devices);

        NewCommand = new RelayCommand(BeginNew);
        EditCommand = new RelayCommand(BeginEdit);
        DeleteCommand = new RelayCommand(Delete);
        SaveCommand = new RelayCommand(Save);
        CancelEditorCommand = new RelayCommand(CancelEditor);
        RefreshPortsCommand = new RelayCommand(RefreshPorts);
        SelectCommand = new RelayCommand(OnRowSelected);
        ProbeAllCommand = new AsyncRelayCommand(ProbeAllAsync, () => !Busy);
        ProbeOneCommand = new AsyncRelayCommand(ProbeOneAsync, () => Selected is not null && !Busy);
        ConnectCommand = new AsyncRelayCommand(ConnectAsync, () => Selected is not null && !Busy);
        DisconnectCommand = new AsyncRelayCommand(DisconnectAsync, () => !Busy);
    }

    public ObservableCollection<Choice> Boards { get; }
    public ObservableCollection<Choice> Transports { get; }
    public ObservableCollection<Device> Devices { get; }
    public ObservableCollection<Device> FilteredDevices { get; }
    public ObservableCollection<SerialPortInfo> Ports { get; } = new();
    public ObservableCollection<PinAssignment> Pins { get; }

    public ICommand NewCommand { get; }
    public ICommand EditCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand CancelEditorCommand { get; }
    public ICommand RefreshPortsCommand { get; }
    public ICommand SelectCommand { get; }
    public ICommand ProbeAllCommand { get; }
    public ICommand ProbeOneCommand { get; }
    public ICommand ConnectCommand { get; }
    public ICommand DisconnectCommand { get; }

    public string Version => "1.0.0 · 原生 WPF";
    public string OtaHint => "OTA · 批量下发 · 自定义心跳间隔：开发中（本阶段不做假按钮）";
    public string DeviceCountLabel => $"{Devices.Count} 台设备 · {Devices.Count(d => d.Online)} 台在线";

    public Device? Selected
    {
        get => _selected;
        set
        {
            if (!SetProperty(ref _selected, value)) return;
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(SelectedSummary));
            OnPropertyChanged(nameof(SelectedEndpoint));
            RaiseCommands();
        }
    }

    public bool HasSelection => Selected is not null;
    public string SelectedSummary => Selected is null ? "选择左侧设备查看详情" :
        $"{Selected.Name} · {Selected.BoardLabel} · {Selected.TransportLabel}";
    public string SelectedEndpoint => Selected?.Endpoint ?? "-";

    public ObservableCollection<string> RecentLines { get; } = new();

    public string Filter
    {
        get => _filter;
        set
        {
            if (!SetProperty(ref _filter, value)) return;
            ApplyFilter();
        }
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

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public string LastProbe
    {
        get => _lastProbe;
        private set => SetProperty(ref _lastProbe, value);
    }

    public bool EditorOpen
    {
        get => _editorOpen;
        private set => SetProperty(ref _editorOpen, value);
    }

    public string EditorTitle
    {
        get => _editorTitle;
        private set => SetProperty(ref _editorTitle, value);
    }

    public string DraftName
    {
        get => _draftName;
        set => SetProperty(ref _draftName, value);
    }

    public string DraftNote
    {
        get => _draftNote;
        set => SetProperty(ref _draftNote, value);
    }

    public int DraftTimeout
    {
        get => _draftTimeout;
        set => SetProperty(ref _draftTimeout, Math.Clamp(value, 1, 30));
    }

    public string DraftBoardId
    {
        get => _draftBoardId;
        set
        {
            if (!SetProperty(ref _draftBoardId, value)) return;
            OnPropertyChanged(nameof(DraftBoardLabel));
        }
    }

    public string DraftBoardLabel => Boards.FirstOrDefault(b => b.Key == DraftBoardId)?.Label ?? DraftBoardId;

    public string DraftTransport
    {
        get => _draftTransport;
        set
        {
            if (!SetProperty(ref _draftTransport, value)) return;
            OnPropertyChanged(nameof(IsSerialDraft));
            OnPropertyChanged(nameof(IsWifiDraft));
        }
    }

    public bool IsSerialDraft => DraftTransport == "serial";
    public bool IsWifiDraft => !IsSerialDraft;

    public string DraftPort
    {
        get => _draftPort;
        set => SetProperty(ref _draftPort, value);
    }

    public string DraftAddress
    {
        get => _draftAddress;
        set => SetProperty(ref _draftAddress, value);
    }

    public SerialPortInfo? PortOption
    {
        get => _portOption;
        set
        {
            if (!SetProperty(ref _portOption, value) || value is null) return;
            DraftPort = value.Path;
        }
    }

    public string SelectedPort
    {
        get => _selectedPort;
        private set => SetProperty(ref _selectedPort, value);
    }

    private void RaiseCommands()
    {
        foreach (var command in new[] { ProbeAllCommand, ProbeOneCommand, ConnectCommand, DisconnectCommand })
            (command as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }

    private void ApplyFilter()
    {
        var keyword = (Filter ?? string.Empty).Trim();
        FilteredDevices.Clear();
        foreach (var device in Devices.Where(d => keyword.Length == 0 ||
                                                  d.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                                                  d.BoardLabel.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                                                  d.Endpoint.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
            FilteredDevices.Add(device);
    }

    private void Reload()
    {
        Devices.Clear();
        foreach (var device in _services.Store.Devices) Devices.Add(device);
        ApplyFilter();
        RefreshPorts();
        RecentLines.Clear();
        RecentLines.Add("[设备] 已载入 " + Devices.Count + " 台");
        OnPropertyChanged(nameof(DeviceCountLabel));
    }

    public void Initialize()
    {
        Reload();
        if (Devices.Count > 0) Selected = Devices[0];
    }

    private void RefreshPorts()
    {
        try
        {
            var list = _services.Serial.GetPorts();
            Ports.Clear();
            foreach (var port in list) Ports.Add(port);
            PortOption = Ports.FirstOrDefault(p => p.Path == _draftPort) ?? Ports.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(DraftPort) && Ports.Count > 0) DraftPort = Ports[0].Path;
        }
        catch (Exception ex)
        {
            Log.Error("设备页刷新串口失败", ex);
            Status = "刷新串口失败：" + ex.Message;
        }
    }

    private void OnRowSelected() => OnPropertyChanged(nameof(Selected));

    private void BeginNew()
    {
        _isNew = true;
        EditorTitle = "新建设备";
        DraftName = "新设备";
        DraftBoardId = "esp32-devkit-v1";
        DraftTransport = "serial";
        DraftPort = Ports.FirstOrDefault()?.Path ?? string.Empty;
        DraftAddress = string.Empty;
        DraftNote = string.Empty;
        DraftTimeout = 3;
        EditorOpen = true;
        RefreshPorts();
    }

    private void BeginEdit()
    {
        if (Selected is null) return;
        _isNew = false;
        EditorTitle = "编辑设备 · " + Selected.Name;
        DraftName = Selected.Name;
        DraftBoardId = Selected.BoardId;
        DraftTransport = Selected.Transport;
        DraftPort = Selected.Port;
        DraftAddress = Selected.Address;
        DraftNote = Selected.Note;
        DraftTimeout = Selected.TimeoutSeconds;
        RefreshPorts();
        _portOption = Ports.FirstOrDefault(p => p.Path == DraftPort);
        OnPropertyChanged(nameof(PortOption));
        EditorOpen = true;
    }

    private void CancelEditor()
    {
        EditorOpen = false;
        Status = "已取消编辑，没有写入磁盘";
    }

    private async void Save()
    {
        try
        {
            var name = string.IsNullOrWhiteSpace(DraftName) ? "未命名设备" : DraftName.Trim();
            if (_isNew)
            {
                var created = _services.Store.CreateDevice(name, DraftBoardId, DraftTransport);
                ApplyDraft(created);
                _services.Store.Devices.Add(created);
            }
            else
            {
                if (Selected is null) return;
                var target = Selected;
                var snapshot = target.Transport;
                target.Name = name;
                target.BoardId = DraftBoardId;
                target.Transport = DraftTransport;
                ApplyDraft(target);
                if (snapshot == "serial") _services.Serial.Close();
            }

            await _services.Store.SaveDevicesAsync();
            EditorOpen = false;
            Status = "已保存设备：" + name;
            RecentLines.Add($"[保存] {name} · {DraftTransport} · {(DraftTransport == "serial" ? DraftPort : DraftAddress)}");
            var keep = Selected;
            Reload();
            Selected = keep is null ? Devices.FirstOrDefault() : Devices.FirstOrDefault(d => d.Id == keep.Id);
        }
        catch (Exception ex)
        {
            Log.Error("保存设备失败", ex);
            Status = "保存失败：" + ex.Message;
        }
    }

    private void ApplyDraft(Device device)
    {
        device.BoardId = string.IsNullOrWhiteSpace(DraftBoardId) ? "esp32-devkit-v1" : DraftBoardId;
        device.Transport = DraftTransport;
        device.Port = DraftTransport == "serial" ? DraftPort : string.Empty;
        device.Address = DraftTransport == "wifi" ? DraftAddress.Trim() : string.Empty;
        device.Note = DraftNote;
        device.TimeoutSeconds = DraftTimeout;
    }

    private async void Delete()
    {
        if (Selected is null) return;
        var target = Selected;
        var confirm = MessageBox.Show($"删除设备「{target.Name}」？只删除本机登记，不动设备上的固件。",
            "NovaForge Studio", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            _services.Store.Devices.Remove(target);
            await _services.Store.SaveDevicesAsync();
            Selected = null;
            Reload();
            Status = "已删除设备：" + target.Name;
        }
        catch (Exception ex)
        {
            Log.Error("删除设备失败", ex);
            Status = "删除失败：" + ex.Message;
        }
    }

    private async Task ProbeAllAsync()
    {
        Busy = true;
        Status = "正在探测 " + Devices.Count + " 台设备…";
        try
        {
            await _services.Store.ProbeDevicesAsync(Devices);
            LastProbe = "探测于 " + DateTime.Now.ToString("HH:mm:ss");
            var online = Devices.Count(d => d.Online);
            Status = $"探测完成：{online}/{Devices.Count} 台在线";
            RecentLines.Clear();
            foreach (var device in Devices)
                RecentLines.Add($"{device.Name} · {device.StatusLabel}");
            OnPropertyChanged(nameof(DeviceCountLabel));
        }
        catch (Exception ex)
        {
            Log.Error("探测设备失败", ex);
            Status = "探测失败：" + ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task ProbeOneAsync()
    {
        if (Selected is null) return;
        Busy = true;
        try
        {
            await _services.Store.ProbeDevicesAsync(new[] { Selected });
            LastProbe = "探测于 " + DateTime.Now.ToString("HH:mm:ss");
            Status = $"{Selected.Name}：{Selected.StatusLabel}";
            OnPropertyChanged(nameof(DeviceCountLabel));
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task ConnectAsync()
    {
        if (Selected is null) return;
        var device = Selected;
        Busy = true;
        try
        {
            if (device.Transport == "serial")
            {
                if (string.IsNullOrWhiteSpace(device.Port))
                {
                    Status = "连接失败：未选择 COM 口";
                    return;
                }

                var open = await Task.Run(() => _services.Serial.Open(device.Port, 115200, out var message));
                Status = open ? $"已打开 {device.Port} @ 115200" : "串口打开失败：" + LastSerialError;
                RecentLines.Add(Status);
                return;
            }

            Status = "正在读取 " + device.Endpoint + "/api/state …";
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            var url = Normalize(device.Address) + "/api/state";
            var response = await client.GetAsync(url);
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                Status = $"HTTP {(int)response.StatusCode}：{Trim(body)}";
                RecentLines.Add(Status);
                device.LastError = $"HTTP {(int)response.StatusCode}";
                return;
            }

            device.Online = true;
            device.LastError = null;
            Status = "设备在线：" + Trim(body);
            RecentLines.Add(Status);
            OnPropertyChanged(nameof(DeviceCountLabel));
        }
        catch (Exception ex)
        {
            Log.Error("连接设备失败", ex);
            Status = "连接失败：" + ex.Message;
            RecentLines.Add(Status);
            if (Selected is not null) Selected.LastError = ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }

    private string LastSerialError { get; set; } = "未知错误";

    private Task DisconnectAsync()
    {
        _services.Serial.Close();
        Status = "串口已关闭（Wi-Fi 设备无需断开，只是停止轮询）";
        return Task.CompletedTask;
    }

    private static string Normalize(string address)
    {
        var text = (address ?? string.Empty).Trim();
        if (text.Length == 0) return "http://127.0.0.1";
        return text.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? text.TrimEnd('/') : "http://" + text.TrimEnd('/');
    }

    private static string Trim(string text) => text.Length <= 160 ? text.Replace('\n', ' ') : text[..160].Replace('\n', ' ');
}

internal static class BoardTextExtensions
{
    public static string MemoryLabel(this Board board) =>
        $"{board.ClockLabel} · {board.FlashLabel}" + (board.Psram is { Length: > 0 } ? $" · PSRAM {board.Psram}" : string.Empty);
}