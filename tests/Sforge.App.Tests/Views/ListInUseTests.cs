using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;

namespace Sforge.App.Tests.Views;

/// <summary>When the list of the workspaces counts as in use, so that its rows keep their places (reorder-hold).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class ListInUseTests
{
    [Fact]
    [Trait("AC", "waiting-truth.no-reorder")]
    public void TheFocusThatThePageSets_IsNoUse_AKeyIs_UntilTheFocusLeaves() => Shown((h, list, view) =>
    {
        Assert.True(list.IsKeyboardFocusWithin);
        Assert.False(h.List.IsListInUse);

        var target = Assert.IsAssignableFrom<UIElement>(Keyboard.FocusedElement);
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, 0, Key.Down) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Drain();
        Assert.True(list.IsKeyboardFocusWithin);
        Assert.True(h.List.IsListInUse);

        Assert.True(DetailLayout.Element(view, "WorkspacesRefresh").Focus());
        Drain();
        Assert.False(h.List.IsListInUse);
    });

    [Fact]
    [Trait("AC", "waiting-truth.no-reorder")]
    public void ThePointerOverTheList_IsUse_UntilItLeaves() => Shown((h, list, _) =>
    {
        list.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
        Assert.True(h.List.IsListInUse);

        list.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent });
        Assert.False(h.List.IsListInUse);
    });

    private static void Shown(Action<GroupHarness, UIElement, WorkspacesView> test) => AppResources.Run(() =>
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
        var view = new WorkspacesView { DataContext = h.List };
        using var window = new HwndSource(new HwndSourceParameters("list-in-use", 1100, 900) { WindowStyle = 0 }) { RootVisual = view };
        view.UpdateLayout();
        Drain();
        var list = (UIElement)view.FindName("List");
        Assert.True(DetailLayout.Element(view, "WorkspaceOpen-b-b1").Focus());

        test(h, list, view);
    });

    private static void Drain() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
}
