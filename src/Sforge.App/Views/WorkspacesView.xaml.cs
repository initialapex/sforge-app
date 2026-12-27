using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

public partial class WorkspacesView : UserControl
{
    // The scroll position of 已結束. Navigation builds a new view for every showing of the page, so the position is
    // kept here, outside the instance: ‹ 回工作區 from a finished workshop returns to it (finished-design).
    private static double _finishedOffset;

    // False until this view restored the position: the first layout of a new view scrolls to the top and must not
    // overwrite it.
    private bool _restored;

    public WorkspacesView()
    {
        InitializeComponent();
        ListUse<WorkspacesViewModel>.Follow(LiveList, (page, isInUse) => page.IsListInUse = isInUse);
        LiveList.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnRowPressed), handledEventsToo: true);
        LiveList.AddHandler(Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler(OnRowPressed), handledEventsToo: true);
        LiveList.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true)
            {
                Waiting?.Refresh();
            }
        };
    }

    private WaitingRows? Waiting => (DataContext as WorkspacesViewModel)?.Waiting;

    // Before what the press does: it may open the page of the row, and 返回 comes back to it.
    private void OnRowPressed(object sender, RoutedEventArgs e)
    {
        for (var at = e.OriginalSource as DependencyObject; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
        {
            if (at is FrameworkElement { DataContext: IListRow row })
            {
                if (row is WorkspaceRowViewModel or PendingRowViewModel)
                {
                    Waiting?.Press(row.AutomationId, Scroller.VerticalOffset);
                }

                return;
            }
        }
    }

    // After 返回 the list stands as the developer left it, with the focus on the same row or the one in its place
    // (back-to-origin decision). False when the page opens as always.
    private bool Restore()
    {
        if (Waiting?.TakeReturn() is not var (button, offset))
        {
            return false;
        }

        LiveList.UpdateLayout();
        if (!FocusButton(button))
        {
            return false;
        }

        // The focus scrolls to all of the row, of which only a part may have been in view.
        Scroller.ScrollToVerticalOffset(offset);
        Scroller.UpdateLayout();
        if (Keyboard.FocusedElement is FrameworkElement row
            && row.TranslatePoint(default, Scroller).Y is var top && (top + row.ActualHeight <= 0 || top >= Scroller.ViewportHeight))
        {
            row.BringIntoView();
        }

        return true;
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

    // Esc takes back the question whether to close the row's workspace.
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape
            && DataContext is WorkspacesViewModel page
            && AskingRowOf(Keyboard.FocusedElement as DependencyObject) is { } row)
        {
            e.Handled = true;
            page.CancelCloseCommand.Execute(row);
        }
    }

    // The focus may be on a file of the question, whose DataContext is not the row.
    private static WorkspaceRowViewModel? AskingRowOf(DependencyObject? element)
    {
        for (; element is Visual; element = VisualTreeHelper.GetParent(element))
        {
            if (element is FrameworkElement { DataContext: WorkspaceRowViewModel row })
            {
                return row.IsConfirmingClose ? row : null;
            }
        }

        return null;
    }

    // A click beside the answers of the question must not open the row.
    private void OnStripMouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

    // The row with the focus left its list: it follows the row to its new group, else it goes to the new-task box.
    private void OnRowFocusLost(object? sender, RowFocusLostEventArgs e)
    {
        if (Keyboard.FocusedElement is UIElement { IsVisible: true, IsEnabled: true } and not Window)
        {
            return;
        }

        if (!FocusButton(e.ButtonId) && !NewTaskBox.Focus())
        {
            RefreshButton.Focus();
        }
    }

    // The button is gone then: the focus goes to the first row that it added.
    private void OnMoreIdleClick(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;

        // Click comes before the command: look once the list has its rows.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (button.DataContext is WorkspaceRepositoryViewModel { Groups: [.., { Rows: { Count: > WorkspacesViewModel.IdleShown } rows }] })
            {
                FocusButton("WorkspaceChat-" + rows[WorkspacesViewModel.IdleShown].Key);
            }
        });
    }

    private bool FocusButton(string automationId) => automationId.Length > 0 && FindButton(this, automationId)?.Focus() == true;

    private static Button? FindButton(DependencyObject parent, string automationId)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child is Button { IsVisible: true, IsEnabled: true } button && AutomationProperties.GetAutomationId(button) == automationId ? button : FindButton(child, automationId)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    // The new-task box takes the focus whenever it shows: the page opened under 進行中, or 進行中 was picked (mockup-v1). After
    // 返回 of the detail page the row that was left has it.
    private void OnNewTaskBoxShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            // After layout: a control that has just become visible cannot take the focus yet.
            NewTaskBox.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (!Restore())
                {
                    NewTaskBox.Focus();
                }
            });
        }
    }

    private void OnScrollerLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is WorkspacesViewModel { ShowFinished: true })
        {
            Scroller.ScrollToVerticalOffset(_finishedOffset);
        }

        _restored = true;
    }

    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        // The search box's own scroll viewer raises this event too.
        if (_restored && ReferenceEquals(e.OriginalSource, Scroller) && DataContext is WorkspacesViewModel { ShowFinished: true })
        {
            _finishedOffset = e.VerticalOffset;
        }
    }
}
