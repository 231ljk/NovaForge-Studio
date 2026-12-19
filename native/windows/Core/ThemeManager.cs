using System.Windows;

namespace NovaForge.Windows.Core;

/// <summary>
/// 主题：把 Themes/Tokens.Light.xaml 或 Themes/Tokens.Dark.xaml 换进 Application 级字典。
/// 所有控件样式只用 DynamicResource 引用颜色，切换时立即生效。
/// </summary>
public static class ThemeManager
{
    public const string Light = "light";
    public const string Dark = "dark";

    public static string Current { get; private set; } = Light;

    public static event EventHandler<string>? ThemeChanged;

    public static bool IsDark => Current == Dark;

    public static void Apply(string? theme)
    {
        var normalized = Normalize(theme);
        Current = normalized;

        var app = Application.Current;
        if (app is null) return;

        var dictionaries = app.Resources.MergedDictionaries;
        var tokens = new ResourceDictionary
        {
            Source = new Uri($"Themes/Tokens.{(normalized == Dark ? "Dark" : "Light")}.xaml", UriKind.Relative)
        };

        var index = -1;
        for (var i = 0; i < dictionaries.Count; i++)
        {
            var source = dictionaries[i].Source?.OriginalString;
            if (source is not null && source.Contains("Tokens.", StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        if (index >= 0) dictionaries[index] = tokens;
        else dictionaries.Insert(0, tokens);

        ThemeChanged?.Invoke(null, normalized);
    }

    public static string Toggle(string current) => Normalize(current) == Dark ? Light : Dark;

    public static string Normalize(string? theme) =>
        string.Equals(theme, Dark, StringComparison.OrdinalIgnoreCase) ? Dark : Light;
}