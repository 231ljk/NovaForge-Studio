using System.Text;

namespace NovaForge.Windows.Services;

/// <summary>极简日志：落盘到 userData\logs\novaforge.log，异常也不抛。</summary>
public static class Log
{
    private static readonly object Gate = new();
    private static string? _file;

    public static void Configure(string file)
    {
        _file = file;
    }

    public static void Info(string message) => Write("INFO", message, null);

    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        try
        {
            if (_file is null) return;
            var sb = new StringBuilder();
            sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append(" [").Append(level).Append("] ").Append(message);
            if (ex is not null)
            {
                sb.AppendLine();
                sb.Append(ex);
            }
            sb.AppendLine();
            lock (Gate) File.AppendAllText(_file, sb.ToString(), Encoding.UTF8);
        }
        catch
        {
            // 日志绝不成为故障来源
        }
    }
}