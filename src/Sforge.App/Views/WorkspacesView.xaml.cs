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

    // Something was opened whose row was not scrolled into sight yet: a hidden page has no layout to scroll. True at first,
    // for the page gets its data only when the first thing opens on it.
    private bool _isRowOpened = true;

    public WorkspacesView()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => ShowOpenedRow();
        ListUse<WorkspacesViewModel>.Follow(List, (page, isInUse) => page.IsListInUse = isInUse);
        DataContextChanged += (_, e) =>
        {
            (e.OldValue as WorkspacesViewModel)?.PropertyChanging -= OnPageChanging;
            (e.NewValue as WorkspacesViewModel)?.PropertyChanging += OnPageChanging;
            (e.OldValue as WorkspacesViewModel)?.RowOpened -= OnRowOpened;
            (e.NewValue as WorkspacesViewModel)?.RowOpened += OnRowOpened;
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

    // What was opened from elsewhere may stand below many that wait.
    private void OnRowOpened(object? sender, EventArgs e)
    {
        _isRowOpened = true;
        ShowOpenedRow();
    }

    private void ShowOpenedRow() => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        if (_isRowOpened && IsVisible && List.SelectedItem is { } row)
        {
            _isRowOpened = false;
            List.ScrollIntoView(row);
        }
    });

    // The button goes with the conversation that it leaves.
    private void OnBackToLead(object sender, RoutedEventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () => ChatBox.FocusText());

    // A new task that just started has the keyboard in its message box (after-start).
    private void OnKeyboardRequested(object? sender, EventArgs e) => ChatBox.FocusText();
}
