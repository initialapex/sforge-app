using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Sforge.App.ViewModels;

namespace Sforge.App.Views;

/// <summary>總覽. View concerns only: one or two columns, and where the keyboard focus goes.</summary>
public partial class OverviewView : UserControl
{
    /// <summary>The page width from which the issues stand beside the other lists.</summary>
    private const double WideFrom = 1000;

    /// <summary>The page width from which 剛剛更新 has room beside the labels of the repositories.</summary>
    private const double RefreshFrom = 760;

    private const double IssuesWidth = 380;
    private const double ColumnGap = 24;

    private readonly InPlaceUse<OverviewViewModel> _inPlace;

    // True while the editor, opened from this page, covers it.
    private bool _returnsToEdit;

    public OverviewView()
    {
        InitializeComponent();
        ListUse<OverviewViewModel>.Follow(WorkspaceList, (page, isInUse) => page.IsListInUse = isInUse);
        _inPlace = InPlaceUse<OverviewViewModel>.Follow(WorkspaceList, page => page.InPlace, FocusRow);
    }

    private bool FocusRow(string automationId) =>
        WorkspaceList.FocusRow((WorkspaceList.Rows ?? []).ToList().FindIndex(r => r.AutomationId == automationId));

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var isWide = ActualWidth >= WideFrom;
        GapColumn.Width = new GridLength(isWide ? ColumnGap : 0);
        IssuesColumn.Width = new GridLength(isWide ? IssuesWidth : 0);
        Grid.SetColumn(IssuesSection, isWide ? 2 : 0);
        Grid.SetRow(IssuesSection, isWide ? 0 : 1);

        // In the smallest window the labels need the room.
        RefreshLine.Visibility = ActualWidth < RefreshFrom ? Visibility.Collapsed : Visibility.Visible;
    }

    // The page opens with the focus on what waits, else on the first repository; after the editor it is on the link that
    // opened it, and after 返回 of the detail page on the row that was left. A page chosen with the arrows of the rail leaves the focus there.
    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true)
        {
            return;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            // Not "is the focus within": WPF may already have moved it from the page before to the first control of this one.
            if (!IsVisible || _inPlace.Restore() || Keyboard.FocusedElement is TabItem { IsVisible: true })
            {
                return;
            }

            var isBack = _returnsToEdit;
            _returnsToEdit = false;
            var isWaiting = DataContext is OverviewViewModel { WaitingCount: > 0 };
            if (!(isBack && EditGroupLink.Focus()) && !(isWaiting && WorkspaceList.FocusRow(0)))
            {
                RepositoryList.FocusRow(0);
            }
        });
    }

    private void OnEditGroupClick(object sender, RoutedEventArgs e) => _returnsToEdit = true;

    // The focused row went away and left no other: the focus stays on the page.
    private void OnRowFocusLost(object? sender, RowFocusLostEventArgs e) => RefreshButton.Focus();

    // Esc takes back the question whether to close the row's workspace.
    private void OnWorkspacesKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && WorkspaceList.FocusedRow is OverviewWorkspace { IsConfirmingClose: true } row && DataContext is OverviewViewModel page)
        {
            e.Handled = true;
            page.CancelCloseCommand.Execute(row);
        }
    }

    // "Show more" moves the focus to the first row it added; "show fewer" keeps its own button in view.
    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var list = ReferenceEquals(button, MoreIssuesButton) ? IssueList : WorkspaceList;
        var shown = (list.Rows ?? []).Select(r => r.AutomationId).ToHashSet(StringComparer.Ordinal);

        // Click comes before the command: look once the list has its rows.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!list.FocusRow((list.Rows ?? []).ToList().FindIndex(r => !shown.Contains(r.AutomationId))))
            {
                button.BringIntoView();
            }
        });
    }
}
