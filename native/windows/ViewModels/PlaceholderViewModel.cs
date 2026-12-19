using System.Collections.ObjectModel;
using System.Windows.Input;
using NovaForge.Windows.Core;

namespace NovaForge.Windows.ViewModels;

/// <summary>
/// 占位页。阶段 A 只实现首页与设置，其余功能页必须明确写“开发中”，
/// 并把 Electron 版里这一页已有的能力列清楚，避免用户误以为按钮已能工作。
/// </summary>
public sealed class PlaceholderViewModel : ObservableObject
{
    public PlaceholderViewModel(string title, string key)
    {
        Title = title;
        Key = key;
        Stage = "开发中 · 阶段 B 接入";
        Summary = key switch
        {
            "devices" => "设备列表、串口绑定、在线状态探测在 Electron 版已可用；原生版数据层已就绪（设备 JSON 读写 + 串口枚举），界面留到阶段 B。",
            "firmware" => "固件工程、板卡选择、编译与上传。工具链服务与 arduino-cli 调用已在本阶段实现，本页只差编辑器与进度 UI。",
            "blocks" => "积木编程：需要拖拽画布与代码生成，Electron 版基于渲染层实现，原生版用 WPF 重做画布成本较高，安排在阶段 B。",
            "control" => "实时控制（Pin 控制、串口命令、WebSocket）。串口与网关客户端已就绪，控件层留到阶段 B。",
            "ha" => "Home Assistant 实体浏览与场景绑定。HA REST 客户端已实现（读取版本 / 实体），页面留到阶段 B。",
            "ai" => "AI 助手会话。OpenAI 兼容客户端已实现（chat/completions），会话界面留到阶段 B。",
            _ => "此页在阶段 A 只做导航占位，功能与 Electron 版对齐安排在阶段 B。"
        };

        Features = new ObservableCollection<string>(key switch
        {
            "devices" => new[] { "设备列表与在线探测", "串口绑定 / 解绑", "批量刷新状态" },
            "firmware" => new[] { "工程与板卡选择", "编译与上传进度", "日志输出与产物定位" },
            "blocks" => new[] { "积木拖拽画布", "事件 / 引脚配置", "生成 Arduino 代码" },
            "control" => new[] { "引脚实时控制", "串口命令面板", "WebSocket 状态回传" },
            "ha" => new[] { "实体列表与状态", "场景 / 自动化", "令牌保存与加密" },
            "ai" => new[] { "对话会话", "上下文注入板卡型号", "本地 / 云端渠道切换" },
            _ => new[] { "功能开发中" }
        });
    }

    public string Title { get; }
    public string Key { get; }
    public string Stage { get; }
    public string Summary { get; }
    public ObservableCollection<string> Features { get; }
    public ICommand? None => null;
}