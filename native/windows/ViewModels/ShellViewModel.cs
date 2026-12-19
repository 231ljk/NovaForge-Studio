using System.Collections.ObjectModel;
using System.Windows.Input;
using NovaForge.Windows.Core;
using NovaForge.Windows.Services;

namespace NovaForge.Windows.ViewModels;

/// <summary>左侧导航项。图标用 Path 几何数据（24 网格），避免依赖图标字体。</summary>
public sealed class NavItem : ObservableObject
{
    private bool _isSelected;

    public string Key { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string IconPath { get; init; } = string.Empty;
    public string Hint { get; init; } = string.Empty;

    /// <summary>true 表示本阶段已实现；false 显示“开发中”占位页。</summary>
    public bool Ready { get; init; } = true;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class ShellViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly List<NavItem> _all;

    private NavItem? _selected;
    private object? _currentPage;
    private string _status = string.Empty;

    public ShellViewModel(AppServices services, Models.Account account, Action signOut)
    {
        _services = services;
        Account = account;
        SignOutCommand = new RelayCommand(signOut);
        ToggleThemeCommand = new RelayCommand(ToggleTheme);

        Title = string.IsNullOrWhiteSpace(account.Email) ? "NovaForge Studio" : account.Email;
        Initial = account.Initial;

        NavItems = new ObservableCollection<NavItem>
        {
            new() { Key = "home", Label = "首页", IconPath = "M12,3 L21,10.2 V21 H14 V15 H10 V21 H3 V10.2 Z" },
            new() { Key = "devices", Label = "设备", IconPath = "M4,7 H20 V17 H4 Z M7,10 H17 M7,14 H12" },
            new() { Key = "firmware", Label = "固件", IconPath = "M8,4 H16 L18,6 V18 L16,20 H8 L6,18 V6 Z M10,9 V15 M14,9 V15" },
            new() { Key = "blocks", Label = "积木编程", IconPath = "M4,5 H11 V12 H4 Z M13,5 H20 V12 H13 Z M4,14 H11 V21 H4 Z M13,14 H20 V21 H13 Z" },
            new() { Key = "control", Label = "控制", IconPath = "M4,10 H14 V14 H4 Z M16,7 V17 M18,9 V15" },
            new() { Key = "ha", Label = "Home Assistant", IconPath = "M12,4 L20,11 V20 H4 V11 Z M9,20 V14 H15 V20" },
            new() { Key = "ai", Label = "AI 助手", IconPath = "M12,3 L14,9 L20,11 L14,13 L12,19 L10,13 L4,11 L10,9 Z" },
            new() { Key = "settings", Label = "设置", IconPath = "M12,8 A4,4 0 1 0 12,16 A4,4 0 1 0 12,8 M12,2 V5 M12,19 V22 M2,12 H5 M19,12 H22 M4.9,4.9 L7,7 M17,17 L19.1,19.1 M19.1,4.9 L17,7 M7,17 L4.9,19.1" }
        };

        _all = NavItems.ToList();
        SelectFirst();

        services.Settings.Changed += (_, _) => OnPropertyChanged(nameof(AccountLabel));
        ThemeManager.ThemeChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsDarkTheme));
            OnPropertyChanged(nameof(ThemeGlyph));
        };
    }

    public Models.Account Account { get; }

    public ObservableCollection<NavItem> NavItems { get; }

    public ICommand SignOutCommand { get; }
    public ICommand ToggleThemeCommand { get; }

    public string Title { get; private set; }
    public string Initial { get; }
    public string AccountLabel => Account.Email;
    public string Version => "1.0.0 · 原生 WPF";

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public NavItem? Selected
    {
        get => _selected;
        set
        {
            if (value is null) return;
            foreach (var item in _all) item.IsSelected = ReferenceEquals(item, value);
            if (!SetProperty(ref _selected, value)) return;
            Navigate(value);
        }
    }

    public object? CurrentPage
    {
        get => _currentPage;
        private set => SetProperty(ref _currentPage, value);
    }

    public bool IsDarkTheme => ThemeManager.IsDark;

    public string ThemeGlyph => ThemeManager.IsDark ? "☀" : "☾";

    public void NavigateTo(string key)
    {
        var item = _all.FirstOrDefault(n => n.Key == key);
        if (item is not null) Selected = item;
    }

    private void SelectFirst()
    {
        var first = _all[0];
        foreach (var item in _all) item.IsSelected = ReferenceEquals(item, first);
        _selected = first;
        Navigate(first);
    }

    /// <summary>供首页等页面按 key 换页；找不到 key 时保持当前位置。</summary>
    public void Go(string key)
    {
        var target = _all.FirstOrDefault(i => i.Key == key);
        if (target is null) return;
        Selected = target;
    }

    private void Navigate(NavItem item)
    {
        CurrentPage = item.Key switch
        {
            "home" => new HomeViewModel(_services, Go),
            "settings" => new SettingsViewModel(_services),
            _ => new PlaceholderViewModel(item.Label, item.Key)
        };

        Status = item.Key switch
        {
            "home" => "本机状态",
            "settings" => "偏好与路径",
            _ => "此页为占位，功能与 Electron 版对齐在阶段 B"
        };
    }

    private void ToggleTheme()
    {
        var next = ThemeManager.Toggle(ThemeManager.Current);
        ThemeManager.Apply(next);
        _services.Settings.Current.Theme = next;
        _services.Settings.Save();
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(ThemeGlyph));
    }

    private void ApplyTheme(string theme)
    {
        ThemeManager.Apply(theme);
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(ThemeGlyph));
    }
}