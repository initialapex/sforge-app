using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;

namespace Sforge.App.Tests.Views;

/// <summary>When the work list of 總覽 counts as in use, so that its rows keep their places (reorder-hold).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class ListInUseTests
{
    [Fact]
    [Trait("AC", "waiting-truth.no-reorder")]
    public void TheFocusThatThePageSets_IsNoUse_AKeyIs_UntilTheFocusLeaves() => Shown((h, list, view) =>
    {
        Assert.True(list.IsKeyboardFocusWithin);
        Assert.False(h.Overview.IsListInUse);

        var target = Assert.IsAssignableFrom<UIElement>(Keyboard.FocusedElement);
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, 0, Key.Down) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Drain();
        Assert.True(list.IsKeyboardFocusWithin);
        Assert.True(h.Overview.IsListInUse);

        Assert.True(((UIElement)view.FindName("RefreshButton")).Focus());
        Drain();
        Assert.False(h.Overview.IsListInUse);
    });

    [Fact]
    [Trait("AC", "waiting-truth.no-reorder")]
    public void ThePointerOverTheList_IsUse_UntilItLeaves() => Shown((h, list, _) =>
    {
        list.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
        Assert.True(h.Overview.IsListInUse);

        list.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
        Assert.False(h.Overview.IsListInUse);
    });

    private static void Shown(Action<GroupHarness, RowList, OverviewView> test) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new GroupHarness();
        h.Open.Open(GroupHarness.Group);
        h.Open.Enter(GroupHarness.A);
        h.Hub.Apply(new RepositoryOpened(GroupHarness.A, GroupHarness.Now));
        h.Read(
            GroupHarness.B,
            [GroupHarness.Ws(GroupHarness.B, "b1"), GroupHarness.Ws(GroupHarness.B, "b2")],
            [GroupHarness.Asks("b1", 1), GroupHarness.Asks("b2", 1)]);
        var view = new OverviewView { DataContext = h.Overview };
        using var window = new HwndSource(new HwndSourceParameters("list-in-use", 1100, 900) { WindowStyle = 0 }) { RootVisual = view };
        view.UpdateLayout();
        Drain();
        var list = (RowList)view.FindName("WorkspaceList");
        if (!list.IsKeyboardFocusWithin)
        {
            Assert.True(list.FocusRow(0));
        }

        test(h, list, view);
    });

    private static void Drain() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
}
