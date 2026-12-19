using System.Windows;
using System.Windows.Controls;
using NovaForge.Windows.ViewModels;

namespace NovaForge.Windows.Windows;

/// <summary>主框架：左侧导航 + 顶部状态 + 内容区。导航选中由 Checked 事件回写到视图模型。</summary>
public partial class ShellWindow : Window
{
    public ShellWindow()
    {
        InitializeComponent();
    }

    private void OnNavChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { DataContext: NavItem item } && DataContext is ShellViewModel viewModel)
        {
            viewModel.Selected = item;
            if (viewModel.NavItems.Count > 0) return;
        }
    }

    private void OnToggleThemeClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel viewModel && viewModel.ToggleThemeCommand.CanExecute(null))
        {
            viewModel.ToggleThemeCommand.Execute(null);
        }
    }
}