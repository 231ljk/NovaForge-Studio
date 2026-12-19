using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using NovaForge.Windows.Core;
using NovaForge.Windows.Models;
using NovaForge.Windows.Services;

namespace NovaForge.Windows.ViewModels;

/// <summary>编译输出中的一条问题，点击跳行。</summary>
public sealed class BuildIssue
{
    public int Line { get; init; }
    public int Column { get; init; }
    public bool IsError { get; init; }
    public string Message { get; init; } = string.Empty;
    public string SeverityLabel => IsError ? "错误" : "警告";
    public string LocationLabel => Line > 0 ? $"第 {Line} 行 · 第 {Column} 列" : "无行号";
}

/// <summary>
/// 固件页：工程列表 + 模板库 + 编辑器 + 编译日志 + esptool 烧录参数 + 串口监视器。
/// 真实调用 arduino-cli；缺失时给出确切原因，不伪造“烧录成功”。
/// </summary>
public sealed class FirmwareViewModel : ObservableObject
{
    private const int MaxLogLines = 800;

    private readonly AppServices _services;
    private readonly Dispatcher _dispatcher = Application.Current.Dispatcher;

    private Project? _selectedProject;
    private FirmwareTemplate _selectedTemplate;
    private string _code = string.Empty;
    private bool _dirty;
    private int _cursorLine = 1;
    private string _status = "选择左侧工程开始；没有工程就新建一个";
    private bool _busy;
    private double _progress;
    private string _progressText = "空闲";
    private string _buildSummary = "尚未编译";
    private string _planPreview = "烧录前会按板卡生成 esptool 参数";
    private string _newProjectName = "新工程";
    private string _newProjectBoard = "esp32-devkit-v1";
    private string _newProjectLanguage = "arduino";
    private bool _newPanelOpen;
    private int _scrollToLine;

    private string _flashChip = "esp32";
    private string _flashSize = "4MB";
    private string _flashMode = "dio";
    private int _flashBaud = 921600;
    private string _flashPort = string.Empty;

    private string _monitorInput = string.Empty;
    private int _monitorBaud = 115200;
    private SerialPortInfo? _monitorPort;
    private bool _autoScroll = true;
    private bool _serialOpen;
    private string _serialStatus = "串口监视器未打开";

    public FirmwareViewModel(AppServices services)
    {
        _services = services;
        _selectedTemplate = FirmwareTemplates.All[0];

        Boards = new ObservableCollection<Choice>(BoardLibrary.Boards
            .OrderBy(b => b.Vendor).ThenBy(b => b.Name)
            .Select(b => new Choice(b.Id, b.Name, $"{b.Chip} · {b.FlashLabel}")));

        Languages = new ObservableCollection<Choice>
        {
            new("arduino", "Arduino C++", "arduino-cli compile / upload 全链路"),
            new("micropython", "MicroPython", "阶段 B1 只保存 .py，烧录后续再做")
        };

        Templates = new ObservableCollection<FirmwareTemplate>(FirmwareTemplates.All);
        Projects = new ObservableCollection<Project>(_services.Store.Projects.OrderByDescending(p => p.UpdatedAt));
        Issues = new ObservableCollection<BuildIssue>();
        LogLines = new ObservableCollection<string>();
        MonitorLines = new ObservableCollection<string>();
        Ports = new ObservableCollection<SerialPortInfo>();
        FlashSizes = new[] { "1MB", "2MB", "4MB", "8MB", "16MB", "detect" };
        FlashModes = new[] { "dio", "qio", "dout", "qout" };
        BaudRates = new[] { 9600, 57600, 115200, 230400, 460800, 921600 };

        SaveCommand = new AsyncRelayCommand(SaveAsync, () => SelectedProject is not null && !Busy);
        ApplyTemplateCommand = new RelayCommand(ApplyTemplate, () => SelectedProject is not null && !Busy);
        GenerateCommand = new RelayCommand(Generate, () => SelectedProject is not null && !Busy);
        CompileCommand = new AsyncRelayCommand(CompileAsync, () => SelectedProject is not null && !Busy);
        UploadCommand = new AsyncRelayCommand(UploadAsync, () => SelectedProject is not null && !Busy);
        CopyFlashCommand = new RelayCommand(CopyFlash);
        UpdatePlanCommand = new RelayCommand(UpdatePlan, () => SelectedProject is not null);
        JumpIssueCommand = new RelayCommand<BuildIssue>(JumpIssue);
        NewProjectCommand = new RelayCommand(() => NewPanelOpen = true, () => !Busy);
        CancelNewProjectCommand = new RelayCommand(() => NewPanelOpen = false);
        CreateProjectCommand = new AsyncRelayCommand(CreateProjectAsync);
        DeleteProjectCommand = new AsyncRelayCommand(DeleteProjectAsync, () => SelectedProject is not null && !Busy);
        RefreshPortsCommand = new RelayCommand(RefreshPorts);
        CloseMonitorCommand = new RelayCommand(() => _services.Serial.Close(), () => SerialOpen);
        OpenMonitorCommand = new AsyncRelayCommand(OpenMonitorAsync, () => !SerialOpen);
        SendCommand = new RelayCommand(Send, () => SerialOpen);
        ClearMonitorCommand = new RelayCommand(() => MonitorLines.Clear());
        ClearLogCommand = new RelayCommand(() => LogLines.Clear());

        services.Serial.LineReceived += OnSerialLine;
        services.Serial.PortStateChanged += OnPortState;
        RefreshPorts();
        if (Projects.Count > 0) SelectedProject = Projects[0];
    }

    // ---------- 集合 ----------

    public ObservableCollection<Project> Projects { get; }
    public ObservableCollection<Choice> Boards { get; }
    public ObservableCollection<Choice> Languages { get; }
    public ObservableCollection<FirmwareTemplate> Templates { get; }
    public ObservableCollection<BuildIssue> Issues { get; }
    public ObservableCollection<string> LogLines { get; }
    public ObservableCollection<string> MonitorLines { get; }
    public ObservableCollection<SerialPortInfo> Ports { get; }
    public IReadOnlyList<string> FlashSizes { get; }
    public IReadOnlyList<string> FlashModes { get; }
    public IReadOnlyList<int> BaudRates { get; }

    // ---------- 命令 ----------

    public ICommand SaveCommand { get; }
    public ICommand ApplyTemplateCommand { get; }
    public ICommand GenerateCommand { get; }
    public ICommand CompileCommand { get; }
    public ICommand UploadCommand { get; }
    public ICommand CopyFlashCommand { get; }
    public ICommand UpdatePlanCommand { get; }
    public ICommand JumpIssueCommand { get; }
    public ICommand NewProjectCommand { get; }
    public ICommand CreateProjectCommand { get; }
    public ICommand CancelNewProjectCommand { get; }
    public ICommand DeleteProjectCommand { get; }
    public ICommand RefreshPortsCommand { get; }
    public ICommand CloseMonitorCommand { get; }
    public ICommand OpenMonitorCommand { get; }

    public ICommand SendCommand { get; }
    public ICommand ClearMonitorCommand { get; }
    public ICommand ClearLogCommand { get; }

    // ---------- 当前工程 ----------

    public Project? SelectedProject
    {
        get => _selectedProject;
        set
        {
            if (!SetProperty(ref _selectedProject, value)) return;
            LoadProject(value);
            RaiseCommands();
        }
    }

    public string Code
    {
        get => _code;
        set
        {
            if (!SetProperty(ref _code, value)) return;
            OnPropertyChanged(nameof(CaretLabel));
            OnPropertyChanged(nameof(CodeLines));
            IsDirty = value != (SelectedProject?.Code ?? string.Empty);
        }
    }

    public bool IsDirty
    {
        get => _dirty;
        private set
        {
            if (SetProperty(ref _dirty, value)) OnPropertyChanged(nameof(ProjectStateLabel));
        }
    }

    public int CursorLine
    {
        get => _cursorLine;
        set
        {
            if (!SetProperty(ref _cursorLine, value)) return;
            OnPropertyChanged(nameof(CaretLabel));
        }
    }

    public int ScrollToLine
    {
        get => _scrollToLine;
        private set => SetProperty(ref _scrollToLine, value);
    }

    public string CaretLabel => $"第 {CursorLine} 行 · 共 {CodeLines} 行 · {ProjectStateLabel}";

    public int CodeLines => string.IsNullOrEmpty(Code) ? 1 : Code.Count(c => c == '\n') + 1;

    public string ProjectStateLabel => IsDirty ? "未保存修改" : "已同步";

    public FirmwareTemplate SelectedTemplate
    {
        get => _selectedTemplate;
        set
        {
            if (!SetProperty(ref _selectedTemplate, value)) return;
            OnPropertyChanged(nameof(TemplateHint));
        }
    }

    public string TemplateHint => SelectedTemplate?.Hint ?? string.Empty;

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
            if (SetProperty(ref _busy, value)) RaiseCommands();
        }
    }

    public double Progress
    {
        get => _progress;
        private set => SetProperty(ref _progress, value);
    }

    public string ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    public string BuildSummary
    {
        get => _buildSummary;
        private set => SetProperty(ref _buildSummary, value);
    }

    public string PlanPreview
    {
        get => _planPreview;
        private set => SetProperty(ref _planPreview, value);
    }

    public string IssueSummary => Issues.Count == 0 ? "无问题" : $"{Issues.Count} 条（错误 {Issues.Count(i => i.IsError)}）";

    public bool HasProject => SelectedProject is not null;

    // ---------- 新建 ----------

    public bool NewPanelOpen
    {
        get => _newPanelOpen;
        private set => SetProperty(ref _newPanelOpen, value);
    }

    public string NewProjectName
    {
        get => _newProjectName;
        set => SetProperty(ref _newProjectName, value);
    }

    public string NewProjectBoard
    {
        get => _newProjectBoard;
        set => SetProperty(ref _newProjectBoard, value);
    }

    public string NewProjectLanguage
    {
        get => _newProjectLanguage;
        set => SetProperty(ref _newProjectLanguage, value);
    }

    // ---------- 烧录参数 ----------

    public string FlashChip { get => _flashChip; set => SetProperty(ref _flashChip, value); }
    public string FlashSize { get => _flashSize; set => SetProperty(ref _flashSize, value); }
    public string FlashMode { get => _flashMode; set => SetProperty(ref _flashMode, value); }
    public int FlashBaud { get => _flashBaud; set => SetProperty(ref _flashBaud, value); }

    public string FlashPort
    {
        get => _flashPort;
        set => SetProperty(ref _flashPort, value);
    }

    public SerialPortInfo? MonitorPort
    {
        get => _monitorPort;
        set
        {
            if (!SetProperty(ref _monitorPort, value)) return;
            if (value is not null && string.IsNullOrWhiteSpace(FlashPort)) FlashPort = value.Path;
        }
    }

    public int MonitorBaud
    {
        get => _monitorBaud;
        set => SetProperty(ref _monitorBaud, value);
    }

    public string MonitorInput
    {
        get => _monitorInput;
        set => SetProperty(ref _monitorInput, value);
    }

    public bool AutoScroll
    {
        get => _autoScroll;
        set => SetProperty(ref _autoScroll, value);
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

    public string SerialButtonLabel => SerialOpen ? "关闭监视器" : "打开监视器";

    public string SerialStatus
    {
        get => _serialStatus;
        private set => SetProperty(ref _serialStatus, value);
    }

    public string PortsLabel => Ports.Count == 0 ? "未检测到串口设备" : $"发现 {Ports.Count} 个串口";

    // ---------- 初始化 ----------

    private void LoadProject(Project? project)
    {
        Issues.Clear();
        OnPropertyChanged(nameof(IssueSummary));
        RaiseCommands();
        if (project is null)
        {
            Code = string.Empty;
            IsDirty = false;
            Status = "没有打开的工程";
            return;
        }

        Code = project.Code ?? string.Empty;
        IsDirty = false;
        OnPropertyChanged(nameof(HasProject));
        BuildSummary = string.IsNullOrWhiteSpace(project.Code) ? "代码为空：建议先套用模板" : $"最近保存 {project.UpdatedLabel}";
        Status = $"已打开「{project.Name}」· {project.BoardLabel} · {project.ModeLabel}";

        var board = project.Board;
        if (board is not null)
        {
            FlashChip = FlashPlanner.MapChip(board.Chip);
            FlashSize = FlashPlanner.MapFlashSize(board.FlashMB);
        }

        UpdatePlan();
    }

    private void UpdatePlan()
    {
        if (SelectedProject is null) return;
        try
        {
            var plan = FlashPlanner.Build(SelectedProject, new FlashOptions
            {
                Port = PortOf(SelectedProject),
                Baud = FlashBaud,
                ChipOverride = FlashChip,
                FlashSizeOverride = FlashSize,
                FlashMode = FlashMode
            });
            PlanPreview = plan.Command + Environment.NewLine + "// " + plan.Notes;
        }
        catch (Exception ex)
        {
            PlanPreview = "生成烧录参数失败：" + ex.Message;
        }
    }

    private string PortOf(Project project)
    {
        if (!string.IsNullOrWhiteSpace(FlashPort)) return FlashPort.Trim();
        var device = _services.Store.Devices.FirstOrDefault(d => d.ProjectId == project.Id && d.Transport == "serial");
        if (device is not null && !string.IsNullOrWhiteSpace(device.Port)) return device.Port;
        return Ports.FirstOrDefault()?.Path ?? "COMx";
    }

    private void RefreshPorts()
    {
        try
        {
            var list = _services.Serial.GetPorts();
            var previous = MonitorPort?.Path;
            Ports.Clear();
            foreach (var port in list) Ports.Add(port);
            MonitorPort = Ports.FirstOrDefault(p => p.Path == previous) ?? Ports.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(FlashPort) && Ports.Count > 0) FlashPort = Ports[0].Path;
            OnPropertyChanged(nameof(PortsLabel));
            if (!SerialOpen)
                SerialStatus = Ports.Count == 0
                    ? "未检测到串口（插 USB 后点刷新）"
                    : $"可用 {Ports[0].Path} · {Ports[0].ChipHint}";
            UpdatePlan();
        }
        catch (Exception ex)
        {
            Log.Error("固件页刷新串口失败", ex);
            SerialStatus = "刷新失败：" + ex.Message;
        }
    }

    // ---------- 编辑 ----------

    private void JumpIssue(BuildIssue? issue)
    {
        if (issue is null || issue.Line <= 0) return;
        ScrollToLine = issue.Line;
        CursorLine = issue.Line;
        Status = $"跳到第 {issue.Line} 行：{issue.Message}";
    }

    private void ApplyTemplate()
    {
        if (SelectedProject is null) return;
        if (IsDirty && MessageBox.Show("编辑器有未保存修改，套用模板会覆盖当前内容。继续？", "NovaForge Studio",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;

        var board = SelectedProject.Board;
        Code = FirmwareTemplates.Render(SelectedTemplate.Key, board);
        IsDirty = true;
        Status = $"已套用「{SelectedTemplate.Name}」，保存后即可编译";
        AppendLog($"[模板] {SelectedTemplate.Name} → {SelectedProject.Name}");
    }

    private void Generate()
    {
        if (SelectedProject is null) return;
        var board = SelectedProject.Board;
        if (board is null)
        {
            Status = "生成失败：工程没有绑定板卡";
            return;
        }

        if (board.Family == "linux-sbc")
        {
            Status = "生成失败：Linux 单板没有 Arduino 引脚接口";
            return;
        }

        var generated = FirmwareGenerator.Generate(SelectedProject, out var note);
        if (generated == Code)
        {
            Status = "骨架与编辑器内容一致，无需覆盖：" + note;
            return;
        }

        if (MessageBox.Show("按当前引脚与令牌重新生成骨架会覆盖编辑器。继续？", "NovaForge Studio",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        Code = generated;
        IsDirty = true;
        Status = "已生成骨架：" + note;
        AppendLog("[生成] " + note);
    }

    // ---------- 保存 / 工程管理 ----------

    private async Task SaveAsync()
    {
        if (SelectedProject is null) return;
        var project = SelectedProject;
        project.Code = Code;
        project.UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        await _services.Store.SaveProjectsAsync();
        var path = await SaveSourceAsync(project);
        IsDirty = false;
        Status = "已保存：" + path;
        AppendLog("[保存] " + path);
    }

    private async Task<string> SaveSourceAsync(Project project)
    {
        var dir = Path.Combine(_services.Paths.ProjectsDir, project.Id);
        Directory.CreateDirectory(dir);
        var name = string.Equals(project.Language, "micropython", StringComparison.OrdinalIgnoreCase) ? "main.py" : "main.ino";
        var path = Path.Combine(dir, name);
        await File.WriteAllTextAsync(path, Code ?? string.Empty);
        return path;
    }

    private async Task CreateProjectAsync()
    {
        try
        {
            var name = string.IsNullOrWhiteSpace(NewProjectName) ? "未命名工程" : NewProjectName.Trim();
            var project = new Project
            {
                Name = name,
                BoardId = string.IsNullOrWhiteSpace(NewProjectBoard) ? "esp32-devkit-v1" : NewProjectBoard,
                Language = NewProjectLanguage,
                Mode = "code"
            };

            var board = project.Board;
            project.Pins = new List<PinAssignment>
            {
                new() { Label = "LED", Gpio = BoardPins.DefaultLedGpio(board), Mode = "output", HaType = "switch" }
            };
            project.Net = new NetworkConfig { Ssid = "2.4G SSID", Mdns = "novaforge" };
            project.CtrlToken = Guid.NewGuid().ToString("n")[..16];
            project.Code = string.Equals(NewProjectLanguage, "micropython", StringComparison.OrdinalIgnoreCase)
                ? FirmwareTemplates.MicroPythonSkeleton(board)
                : FirmwareTemplates.Render(FirmwareTemplates.DefaultKey, board);

            _services.Store.Projects.Add(project);
            Projects.Insert(0, project);
            NewPanelOpen = false;
            SelectedProject = project;
            await _services.Store.SaveProjectsAsync();
            var path = await SaveSourceAsync(project);
            Status = $"已新建「{project.Name}」（{project.BoardLabel}）→ {path}";
            AppendLog("[新建] " + project.Name);
        }
        catch (Exception ex)
        {
            Log.Error("新建工程失败", ex);
            Status = "新建失败：" + ex.Message;
        }
    }

    private async Task DeleteProjectAsync()
    {
        if (SelectedProject is null) return;
        var target = SelectedProject;
        if (MessageBox.Show($"删除工程「{target.Name}」？projects.json 会移除，磁盘源文件保留。", "NovaForge Studio",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        _services.Store.Projects.Remove(target);
        Projects.Remove(target);
        await _services.Store.SaveProjectsAsync();
        SelectedProject = Projects.FirstOrDefault();
        Status = "已删除工程：" + target.Name;
    }

    // ---------- 编译 ----------

    private async Task CompileAsync()
    {
        if (SelectedProject is null) return;
        if (SelectedProject.Board is null)
        {
            Status = "编译中止：工程没有板卡";
            return;
        }

        if (string.IsNullOrWhiteSpace(Code))
        {
            Status = "编译中止：代码为空";
            return;
        }

        Busy = true;
        Issues.Clear();
        OnPropertyChanged(nameof(IssueSummary));
        Progress = 5;
        ProgressText = "编译中…";
        Status = "编译中（首次会下载内核，可能较久）";
        AppendLog("[编译] " + SelectedProject.Name);
        try
        {
            await SaveAsync();
            if (!_services.Toolchain.Status.Ready) await _services.Toolchain.DetectAsync();
            Progress = 10;
            var started = Environment.TickCount;
            var result = await _services.Toolchain.BuildAsync(SelectedProject, line =>
            {
                _dispatcher.BeginInvoke(new Action(() => AppendLog(line)));
            });

            ParseIssues(result.Output);
            Progress = 100;
            ProgressText = result.Success ? "编译成功" : "编译失败";
            var seconds = (Environment.TickCount - started) / 1000.0;
            BuildSummary = result.Success
                ? $"编译成功 · {seconds:0.0}s · 产物 {Path.GetFileName(result.ArtifactPath ?? "未生成 hex/bin")}"
                : $"编译失败 · {seconds:0.0}s · {FirstLine(result.Output)}";
            Status = result.Success ? "编译成功，可以烧录" : "编译失败：" + FirstLine(result.Output);
        }
        catch (Exception ex)
        {
            Progress = 100;
            ProgressText = "编译异常";
            BuildSummary = "编译异常：" + ex.Message;
            Status = "编译异常：" + ex.Message;
            AppendLog("[编译] 异常 " + ex.Message);
        }
        finally
        {
            Busy = false;
        }
    }

    private void ParseIssues(string output)
    {
        Issues.Clear();
        foreach (var raw in (output ?? string.Empty).Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var marker = line.Contains(": error:") ? ": error:" : line.Contains(": warning:") ? ": warning:" : null;
            if (marker is null) continue;
            var index = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index < 0) continue;
            var prefix = line[..index];
            var parts = prefix.Split(':');
            _ = int.TryParse(parts.ElementAtOrDefault(parts.Length - 1), out var lineNumber);
            _ = int.TryParse(parts.ElementAtOrDefault(parts.Length - 2), out var column);
            Issues.Add(new BuildIssue
            {
                Line = lineNumber,
                Column = column,
                IsError = marker == ": error:",
                Message = line[(index + marker.Length)..].Trim()
            });
        }

        OnPropertyChanged(nameof(IssueSummary));
    }

    private async Task UploadAsync()
    {
        if (SelectedProject is null) return;
        if (SelectedProject.Language == "micropython")
        {
            Status = "MicroPython 不支持 arduino-cli 烧录，阶段 B2 再接 mpremote";
            return;
        }

        var port = PortOf(SelectedProject);
        if (string.IsNullOrWhiteSpace(port) || port == "COMx")
        {
            Status = "烧录中止：没有可用串口（插线后刷新）";
            return;
        }

        if (SerialOpen)
        {
            _services.Serial.Close();
            SerialOpen = false;
        }

        Busy = true;
        Progress = 5;
        ProgressText = "烧录 " + port;
        UpdatePlan();
        Status = $"正在烧录 {SelectedProject.Name} → {port} @ {FlashBaud}";
        AppendLog("[烧录] " + port);
        try
        {
            await SaveAsync();
            var result = await _services.Toolchain.UploadAsync(SelectedProject, port, line =>
            {
                _dispatcher.BeginInvoke(new Action(() => AppendLog(line)));
            });

            Progress = 100;
            ProgressText = result.Success ? "烧录完成" : "烧录失败";
            Status = result.Success ? $"烧录成功：{port}" : "烧录失败：" + FirstLine(result.Output);
            AppendLog(result.Success ? "[烧录] 成功" : "[烧录] 失败");
        }
        catch (Exception ex)
        {
            Log.Error("烧录失败", ex);
            Status = "烧录异常：" + ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }

    private void CopyFlash()
    {
        try
        {
            Clipboard.SetText(PlanPreview);
            Status = "已复制 esptool 命令";
        }
        catch (Exception ex)
        {
            Status = "复制失败：" + ex.Message;
        }
    }

    // ---------- 串口监视器 ----------

    private void OnSerialLine(object? sender, string line)
    {
        if (_dispatcher.CheckAccess()) AppendMonitor(line);
        else _dispatcher.BeginInvoke(new Action(() => AppendMonitor(line)));
    }

    private void OnPortState(object? sender, bool open)
    {
        if (_dispatcher.CheckAccess()) SerialOpen = open;
        else _dispatcher.BeginInvoke(new Action(() => SerialOpen = open));
    }

    private void AppendMonitor(string text)
    {
        MonitorLines.Add($"[{DateTime.Now:HH:mm:ss}] {text}");
        while (MonitorLines.Count > 500) MonitorLines.RemoveAt(0);
        SerialStatus = $"监视中 · {MonitorLines.Count} 行";
    }

    private void Send()
    {
        var text = MonitorInput ?? string.Empty;
        if (!_services.Serial.Write(text + "\n", out var message))
        {
            SerialStatus = "发送失败：" + message;
            return;
        }

        AppendMonitor("> " + text);
        MonitorInput = string.Empty;
    }

    public async Task OpenMonitorAsync()
    {
        if (MonitorPort is null)
        {
            SerialStatus = "未检测到串口设备";
            return;
        }

        var port = MonitorPort.Path;
        var baud = MonitorBaud;
        var ok = await Task.Run(() => _services.Serial.Open(port, baud, out var message) ? string.Empty : message);
        SerialOpen = _services.Serial.IsOpen;
        SerialStatus = SerialOpen ? $"{port} @ {baud} 已打开" : $"{port} 打开失败：{ok}";
        AppendMonitor("=== " + SerialStatus + " ===");
    }

    // ---------- 工具 ----------

    private void AppendLog(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        foreach (var chunk in text.Split('\n'))
        {
            var line = chunk.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line)) continue;
            LogLines.Add(line);
        }

        while (LogLines.Count > MaxLogLines) LogLines.RemoveAt(0);
    }

    private static string FirstLine(string text) =>
        (text ?? string.Empty).Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "无输出";

    private void RaiseCommands()
    {
        OnPropertyChanged(nameof(HasProject));
        foreach (var command in new[]
                 {
                     SaveCommand, ApplyTemplateCommand, GenerateCommand, CompileCommand, UploadCommand,
                     DeleteProjectCommand, NewProjectCommand, CloseMonitorCommand, OpenMonitorCommand, SendCommand, UpdatePlanCommand
                 })
        {
            switch (command)
            {
                case AsyncRelayCommand async: async.RaiseCanExecuteChanged(); break;
                case RelayCommand relay: relay.RaiseCanExecuteChanged(); break;
            }
        }
    }
}