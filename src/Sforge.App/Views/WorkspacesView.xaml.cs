using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>The workspaces page. The main window keeps one instance and hides it on other pages, as the 對話 page.</summary>
public partial class WorkspacesView : UserControl
{
    // How far 進行中 or 已結束 was scrolled, whichever does not show.
    private double _otherOffset;

    public WorkspacesView()
    {
        InitializeComponent();
        ListUse<WorkspacesViewModel>.Follow(List, (page, isInUse) => page.IsListInUse = isInUse);
        DataContextChanged += (_, e) =>
        {
            (e.OldValue as WorkspacesViewModel)?.PropertyChanging -= OnPageChanging;
            (e.NewValue as WorkspacesViewModel)?.PropertyChanging += OnPageChanging;
            (e.OldValue as WorkspacesViewModel)?.ChatSide?.KeyboardRequested -= OnKeyboardRequested;
            (e.NewValue as WorkspacesViewModel)?.ChatSide?.KeyboardRequested += OnKeyboardRequested;
        };
    }

    // Each of the two lists comes back where it was left.
    private void OnPageChanging(object? sender, System.ComponentModel.PropertyChangingEventArgs e)
    {
        if (e.PropertyName == nameof(WorkspacesViewModel.ShowFinished) && ScrollerOf(List) is { } scroller)
        {
            var offset = _otherOffset;
            _otherOffset = scroller.VerticalOffset;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => scroller.ScrollToVerticalOffset(offset));
        }
    }

    private static ScrollViewer? ScrollerOf(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as ScrollViewer ?? ScrollerOf(child)) is { } scroller)
            {
                return scroller;
            }
        }

        return null;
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

    // A new task that just started has the keyboard in its message box (after-start), and its row, which may stand below many
    // that wait, scrolls into sight.
    private void OnKeyboardRequested(object? sender, EventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        if (List.SelectedItem is { } row)
        {
            List.ScrollIntoView(row);
        }

        if (ChatPage.IsVisible)
        {
            ChatPage.FocusPage();
        }
    });
}
