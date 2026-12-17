using System.Windows.Controls;
using System.Windows.Input;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

public partial class WorkspacesView : UserControl
{
    public WorkspacesView()
    {
        InitializeComponent();
    }

    // Ctrl+F moves to the search box of 已結束 (finished-search); 進行中 has none.
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && DataContext is WorkspacesViewModel { ShowFinished: true })
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
    }
}
