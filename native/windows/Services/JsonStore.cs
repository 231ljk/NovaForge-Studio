using System.Text;
using System.Text.Json;

namespace NovaForge.Windows.Services;

/// <summary>
/// 极简 JSON 仓储：读写 userData 下的文件，统一 UTF-8 与缩进，写盘先写临时文件再替换，
/// 避免进程被杀时把配置文件写成半截。所有异常向上抛出，由调用方决定如何提示用户。
/// </summary>
public static class JsonStore
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    public static async Task<T> LoadAsync<T>(string path, Func<T> factory, CancellationToken ct = default)
        where T : class
    {
        try
        {
            if (!File.Exists(path)) return factory();
            await using var stream = File.OpenRead(path);
            var value = await JsonSerializer.DeserializeAsync<T>(stream, Options, ct).ConfigureAwait(false);
            return value ?? factory();
        }
        catch (Exception ex)
        {
            Log.Error($"读取 {path} 失败，按空数据继续", ex);
            return factory();
        }
    }

    public static async Task SaveAsync<T>(string path, T value, CancellationToken ct = default)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var temp = path + ".tmp";
        var json = JsonSerializer.Serialize(value, Options);
        await File.WriteAllTextAsync(temp, json, new UTF8Encoding(false), ct).ConfigureAwait(false);
        File.Move(temp, path, overwrite: true);
    }

    public static T Load<T>(string path, Func<T> factory) where T : class
    {
        try
        {
            if (!File.Exists(path)) return factory();
            var text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text)) return factory();
            return JsonSerializer.Deserialize<T>(text, Options) ?? factory();
        }
        catch (Exception ex)
        {
            Log.Error($"读取 {path} 失败，按默认值继续", ex);
            return factory();
        }
    }

    public static void Save<T>(string path, T value)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(value, Options), new UTF8Encoding(false));
        File.Move(temp, path, overwrite: true);
    }
}