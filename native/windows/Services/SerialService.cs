using System.IO.Ports;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using NovaForge.Windows.Models;

namespace NovaForge.Windows.Services;

/// <summary>
/// 串口服务：枚举 COM 口（带友好名称/VID/PID 推断）、开关端口、按行读取输出。
/// 只用 System.IO.Ports，不引其它三方包。
/// </summary>
public sealed class SerialService : IDisposable
{
    private static readonly Regex VidPidPattern = new(@"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ComPattern = new(@"COM\d+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly object _gate = new();
    private readonly StringBuilder _lineBuffer = new();
    private readonly List<SerialPortInfo> _cache = new();

    private List<(string Friendly, string Instance)> _pnp = new();
    private DateTime _pnpLoadedAt = DateTime.MinValue;
    private SerialPort? _port;

    public event EventHandler<string>? LineReceived;
    public event EventHandler<string>? ErrorOccurred;
    public event EventHandler<bool>? PortStateChanged;

    public bool IsOpen
    {
        get
        {
            lock (_gate) return _port?.IsOpen == true;
        }
    }

    public string? OpenPortName
    {
        get
        {
            lock (_gate) return _port?.IsOpen == true ? _port.PortName : null;
        }
    }

    /// <summary>枚举串口。COM 号升序，同号优先带友好名称的条目。</summary>
    public IReadOnlyList<SerialPortInfo> GetPorts(bool refreshLabels = true)
    {
        try
        {
            if (refreshLabels) EnsurePnp(refreshLabels);
            var names = SerialPort.GetPortNames()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(ComNumber)
                .ToList();

            var result = new List<SerialPortInfo>(names.Count);
            foreach (var name in names)
            {
                var match = _pnp.FirstOrDefault(p =>
                    p.Instance.Contains(name, StringComparison.OrdinalIgnoreCase) ||
                    (ComPattern.Match(p.Instance) is { Success: true } m && m.Value.Contains(ComNumber(name).ToString())));
                var instance = match.Instance ?? string.Empty;
                var vidpid = VidPidPattern.Match(instance);
                result.Add(new SerialPortInfo
                {
                    Path = name,
                    FriendlyName = string.IsNullOrWhiteSpace(match.Friendly) ? SafeFriendlyFallback(name) : match.Friendly,
                    Manufacturer = null,
                    VendorId = vidpid.Success ? Convert.ToInt32(vidpid.Groups[1].Value, 16) : null,
                    ProductId = vidpid.Success ? Convert.ToInt32(vidpid.Groups[2].Value, 16) : null
                });
            }

            _cache.Clear();
            _cache.AddRange(result);
            return result;
        }
        catch (Exception ex)
        {
            Log.Error("枚举串口失败", ex);
            return _cache.ToList();
        }
    }

    /// <summary>打开端口。失败时返回 false 并给出可展示的原因（不吞异常）。</summary>
    public bool Open(string portName, int baudRate, out string message)
    {
        message = string.Empty;
        if (string.IsNullOrWhiteSpace(portName))
        {
            message = "未选择串口";
            return false;
        }

        try
        {
            Close();
            var port = new SerialPort(portName, baudRate <= 0 ? 115200 : baudRate)
            {
                Encoding = Encoding.UTF8,
                NewLine = "\n",
                ReadTimeout = 1000,
                WriteTimeout = 1000,
                DtrEnable = false,
                RtsEnable = false
            };
            port.DataReceived += OnDataReceived;
            port.ErrorReceived += (_, e) => ErrorOccurred?.Invoke(this, $"[串口错误] {e.EventType}");
            port.Open();

            lock (_gate)
            {
                _port = port;
                _lineBuffer.Clear();
            }

            PortStateChanged?.Invoke(this, true);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            message = $"{portName} 被占用（其它串口工具或本程序已打开），请先释放";
        }
        catch (IOException ex)
        {
            message = $"{portName} 打开失败：{ex.Message}";
        }
        catch (Exception ex)
        {
            message = $"{portName} 打开失败：{ex.Message}";
        }

        Log.Error($"打开串口 {portName} 失败：{message}");
        return false;
    }

    public void Close()
    {
        SerialPort? port;
        lock (_gate)
        {
            port = _port;
            _port = null;
            _lineBuffer.Clear();
        }

        if (port is null) return;
        try
        {
            if (port.IsOpen) port.Close();
            port.DataReceived -= OnDataReceived;
            port.Dispose();
        }
        catch (Exception ex)
        {
            Log.Error("关闭串口时出错", ex);
        }

        PortStateChanged?.Invoke(this, false);
    }

    public bool Write(string text, out string message)
    {
        message = string.Empty;
        try
        {
            SerialPort? port;
            lock (_gate) port = _port;
            if (port?.IsOpen != true)
            {
                message = "串口未打开";
                return false;
            }

            port.Write(text + (text.EndsWith('\n') ? string.Empty : "\n"));
            return true;
        }
        catch (Exception ex)
        {
            message = $"写入失败：{ex.Message}";
            Log.Error("串口写入失败", ex);
            return false;
        }
    }

    private void OnDataReceived(object sender, SerialDataReceivedEventArgs e)
    {
        try
        {
            SerialPort? port;
            lock (_gate) port = _port;
            if (port?.IsOpen != true) return;

            var chunk = port.ReadExisting();
            if (string.IsNullOrEmpty(chunk)) return;

            var lines = new List<string>();
            lock (_gate)
            {
                _lineBuffer.Append(chunk);
                var text = _lineBuffer.ToString();
                var parts = text.Split('\n');
                for (var i = 0; i < parts.Length - 1; i++) lines.Add(parts[i].TrimEnd('\r'));
                _lineBuffer.Clear();
                if (parts.Length > 0) _lineBuffer.Append(parts[^1]);
            }

            foreach (var line in lines) LineReceived?.Invoke(this, line);
        }
        catch (Exception ex)
        {
            Log.Error("串口读取失败", ex);
            ErrorOccurred?.Invoke(this, ex.Message);
        }
    }

    private string SafeFriendlyFallback(string port)
    {
        try
        {
            var friendly = QueryDeviceName(port);
            return string.IsNullOrWhiteSpace(friendly) ? port : friendly;
        }
        catch
        {
            return port;
        }
    }

    private string? QueryDeviceName(string port)
    {
        EnsurePnp();
        return _pnp.FirstOrDefault(p => p.Instance.Contains(port, StringComparison.OrdinalIgnoreCase)).Friendly;
    }

    private void EnsurePnp(bool force = false)
    {
        if (!force && (DateTime.UtcNow - _pnpLoadedAt).TotalSeconds < 10) return;
        _pnpLoadedAt = DateTime.UtcNow;
        var list = new List<(string, string)>();

        // 注册表：USB 设备的 Device Parameters\PortName + 友好名称（键名）
        try
        {
            using var enumRoot = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB") ??
                                 Registry.LocalMachine.OpenSubKey(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Enum\USB");
            if (enumRoot is not null)
            {
                foreach (var vendor in enumRoot.GetSubKeyNames())
                {
                    using var vendorKey = SafeOpen(enumRoot, vendor);
                    if (vendorKey is null) continue;
                    foreach (var instance in vendorKey.GetSubKeyNames())
                    {
                        using var instanceKey = SafeOpen(vendorKey, instance);
                        if (instanceKey is null) continue;
                        using var paramsKey = SafeOpen(instanceKey, "Device Parameters");
                        var portName = paramsKey?.GetValue("PortName") as string;
                        var friendly = instanceKey.GetValue("FriendlyName") as string;

                        if (!string.IsNullOrWhiteSpace(portName))
                            list.Add((friendly ?? portName, $"usb:{instance}"));
                        if (!string.IsNullOrWhiteSpace(friendly))
                            list.Add((friendly, $"{instance}|{portName}"));
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("读取 USB 串口注册表失败（仅影响友好名称）", ex);
        }

        _pnp = list;
    }

    private static RegistryKey? SafeOpen(RegistryKey parent, string name)
    {
        try
        {
            return parent.OpenSubKey(name);
        }
        catch
        {
            return null;
        }
    }

    private static int ComNumber(string port)
    {
        var digits = new string(port.Where(char.IsDigit).ToArray());
        return int.TryParse(digits, out var number) ? number : int.MaxValue;
    }

    public void Dispose() => Close();
}