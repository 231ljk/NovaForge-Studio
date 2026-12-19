using System.Windows.Controls;
using System.Windows.Input;

namespace NovaForge.Windows.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
    }

    /// <summary>回车发送：只搬运输入焦点到发送命令，不在这里做业务判断。</summary>
    private void OnInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (DataContext is ViewModels.HomeViewModel viewModel && viewModel.SendCommand.CanExecute(null))
        {
            viewModel.SendCommand.Execute(null);
            e.Handled = true;
        }
    }
}