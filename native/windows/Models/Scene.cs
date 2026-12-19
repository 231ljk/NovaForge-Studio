using System.Text.Json.Serialization;
using NovaForge.Windows.Core;

namespace NovaForge.Windows.Models;

/// <summary>场景动作：把某设备的某个引脚目标值批量下发。</summary>
public sealed class SceneAction
{
    [JsonPropertyName("deviceId")] public string DeviceId { get; set; } = string.Empty;
    [JsonPropertyName("pin")] public string Pin { get; set; } = "板载LED";
    [JsonPropertyName("target")] public string Target { get; set; } = "1";
}

/// <summary>
/// 场景：多设备引脚联动的一次性操作。数据模型与持久化在本阶段完成，
/// 执行入口（“运行场景”）属于后续阶段，界面上明确标注未实现，不做假按钮。
/// </summary>
public sealed class Scene : ObservableObject
{
    private string _name = "新场景";
    private string _description = string.Empty;

    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("n");

    [JsonPropertyName("name")]
    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    [JsonPropertyName("description")]
    public string Description
    {
        get => _description;
        set => SetProperty(ref _description, value);
    }

    [JsonPropertyName("actions")] public List<SceneAction> Actions { get; set; } = new();
    [JsonPropertyName("createdAt")] public long CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    [JsonIgnore] public string Summary => $"{Actions.Count} 个动作 · {Actions.Select(a => a.DeviceId).Distinct().Count()} 台设备";

    [JsonIgnore] public string CreateLabel => DateTimeOffset.FromUnixTimeMilliseconds(CreatedAt).LocalDateTime.ToString("yyyy-MM-dd HH:mm");
}