using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using NovaForge.Windows.Core;
using NovaForge.Windows.Services;

namespace NovaForge.Windows.ViewModels;

/// <summary>设置：外观、工具链路径、串口默认、账号会话与日志位置。</summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly AppServices _services;

    private string _theme;
    private string _cliPath;
    private string _esptoolPath;
    private string _platformioPath;
    private int _baudRate;
    private bool _serialAutoRefresh;
    private bool _rememberSession;
    private string _message = string.Empty;
    private bool _hasMessage;

    public SettingsViewModel(AppServices services)
    {
        _services = services;
        var settings = services.Settings.Current;
        _theme = ThemeManager.Normalize(settings.Theme);
        _cliPath = settings.ArduinoCliPath ?? string.Empty;
        _esptoolPath = settings.EsptoolPath ?? string.Empty;
        _platformioPath = settings.PlatformioPath ?? string.Empty;
        _baudRate = settings.BaudRate <= 0 ? 115200 : settings.BaudRate;
        _serialAutoRefresh = settings.SerialAutoRefresh;
        _rememberSession = settings.RememberSession;

        ThemeOptions = new[]
        {
            new Option(ThemeManager.Light, "浅色"),
            new Option(ThemeManager.Dark, "深色")
        };
        BaudRates = new[] { 9600, 57600, 115200, 230400, 460800, 921600 };

        SaveCommand = new RelayCommand(Save);
        SelectThemeCommand = new RelayCommand<Option>(option => Theme = option.Value);
        DetectToolchainCommand = new AsyncRelayCommand(DetectToolchainAsync);
        OpenDataFolderCommand = new RelayCommand(() => OpenFolder(_services.Paths.UserData));
        OpenLogCommand = new RelayCommand(OpenLog);
        RefreshLogCommand = new RelayCommand(RefreshLog);
    }

    public IReadOnlyList<Option> ThemeOptions { get; }
    public IReadOnlyList<int> BaudRates { get; }

    public ICommand SaveCommand { get; }
    public ICommand SelectThemeCommand { get; }
    public ICommand DetectToolchainCommand { get; }
    public ICommand OpenDataFolderCommand { get; }
    public ICommand OpenLogCommand { get; }
    public ICommand RefreshLogCommand { get; }

    public string AppVersion => "1.0.0 · 原生 WPF";
    public string UserDataDir => _services.Paths.UserData;
    public string SettingsFile => _services.Paths.SettingsFile;
    public string LogFile => _services.Paths.LogFile;
    public string LogTailText => ReadLogTail();

    public string ThemeLabel => ThemeManager.Normalize(Theme) == ThemeManager.Dark ? "深色" : "浅色";

    public string Theme
    {
        get => _theme;
        set
        {
            var next = ThemeManager.Normalize(value);
            if (!SetProperty(ref _theme, next)) return;
            OnPropertyChanged(nameof(ThemeLabel));
            ThemeManager.Apply(next);
        }
    }

    public string ArduinoCliPath
    {
        get => _cliPath;
        set => SetProperty(ref _cliPath, value);
    }

    public string EsptoolPath
    {
        get => _esptoolPath;
        set => SetProperty(ref _esptoolPath, value);
    }

    public string PlatformioPath
    {
        get => _platformioPath;
        set => SetProperty(ref _platformioPath, value);
    }

    public int BaudRate
    {
        get => _baudRate;
        set => SetProperty(ref _baudRate, value);
    }

    public bool SerialAutoRefresh
    {
        get => _serialAutoRefresh;
        set => SetProperty(ref _serialAutoRefresh, value);
    }

    public bool RememberSession
    {
        get => _rememberSession;
        set => SetProperty(ref _rememberSession, value);
    }

    public bool HasMessage
    {
        get => _hasMessage;
        private set => SetProperty(ref _hasMessage, value);
    }

    public string Message
    {
        get => _message;
        private set => SetProperty(ref _message, value);
    }

    public string DotnetRuntime => ".NET " + (Environment.Version.ToString().Split('.')[0] + ".0") + " · " + Environment.Version;
    public string Machine => Environment.MachineName;

    private void Save()
    {
        var settings = _services.Settings.Current;
        settings.Theme = ThemeManager.Normalize(Theme);
        settings.ArduinoCliPath = EmptyOrNull(ArduinoCliPath);
        settings.EsptoolPath = EmptyOrNull(EsptoolPath);
        settings.PlatformioPath = EmptyOrNull(PlatformioPath);
        settings.BaudRate = BaudRate;
        settings.SerialAutoRefresh = SerialAutoRefresh;
        settings.RememberSession = RememberSession;
        _services.Settings.Save();

        ShowMessage($"已保存：{_services.Paths.SettingsFile}");
        OnPropertyChanged(nameof(LogTailText));
    }

    private async Task DetectToolchainAsync()
    {
        var status = await _services.Toolchain.DetectAsync();
        ShowMessage(status.Ready ? $"arduino-cli 就绪：{status.CliPath}（{status.VersionLabel}）" : status.CliPath is null ? "未检测到 arduino-cli.exe" : status.CliPath);
    }

    private void OpenLog()
    {
        var logFile = _services.Paths.LogFile;
        if (!File.Exists(logFile))
        {
            ShowMessage("还没有日志文件，先做一次操作再看。");
            return;
        }

        Process.Start(new ProcessStartInfo(logFile) { UseShellExecute = true });
    }

    private void RefreshLog()
    {
        OnPropertyChanged(nameof(LogTailText));
        ShowMessage("日志末尾已刷新");
    }

    private void ShowMessage(string text)
    {
        Message = text;
        HasMessage = true;
    }

    private static string? EmptyOrNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private void OpenFolder(string path)
    {
        if (!Directory.Exists(path))
        {
            ShowMessage("目录还不存在：" + path);
            return;
        }

        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = false });
    }

    private string ReadLogTail()
    {
        var logFile = _services.Paths.LogFile;
        if (!File.Exists(logFile)) return "（尚无日志文件）";
        try
        {
            var lines = File.ReadAllLines(logFile);
            var tail = lines.Skip(Math.Max(0, lines.Length - 12));
            return string.Join(Environment.NewLine, tail);
        }
        catch (Exception ex)
        {
            return "读取日志失败：" + ex.Message;
        }
    }
}

/// <summary>单选/下拉的简单选项。</summary>
public sealed class Option
{
    public Option(string value, string label)
    {
        Value = value;
        Label = label;
    }

    public string Value { get; }
    public string Label { get; }
}