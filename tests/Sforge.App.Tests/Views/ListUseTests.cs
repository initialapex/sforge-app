using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>The use of a list ends with its page, and 順序有更新 leaves the focus where it is (hold-details).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class ListUseTests
{
    [Fact]
    [Trait("AC", "waiting-truth.no-reorder")]
    public void HidingTheWorkspaces_EndsTheirUse() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = Opened();
        var view = new WorkspacesView { DataContext = h.Workspaces };
        using var window = Show(view);
        var list = (UIElement)view.FindName("LiveList");

        list.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
        Assert.True(h.Workspaces.IsListInUse);

        view.Visibility = Visibility.Collapsed;
        Assert.False(h.Workspaces.IsListInUse);
    });

    [Fact]
    [Trait("AC", "waiting-truth.no-reorder")]
    public void TheNewOrder_KeepsTheFocusOnItsRow() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = Opened();
        var view = new OverviewView { DataContext = h.Overview };
        using var window = Show(view);
        var list = (RowList)view.FindName("WorkspaceList");
        Assert.True(list.FocusRow(0));
        var focused = (UIElement)Keyboard.FocusedElement;
        focused.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(focused)!, 0, Key.F2) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

        // The other row begins to wait: it stays below.
        h.Put(A, new Shop("one"), new Shop("two") { Questions = 1 });
        Drain();
        Assert.True(h.Overview.HasNewOrder);
        Assert.Equal("one", h.Overview.Workspaces[0].Id);

        var button = Assert.IsType<Button>(DetailLayout.Element(view, "OverviewApplyOrder"));
        button.Command.Execute(null);
        Drain();

        Assert.Equal(["two", "one"], h.Overview.Workspaces.Select(r => r.Id));
        Assert.Equal("one", ((Sforge.App.ViewModels.OverviewWorkspace?)list.FocusedRow)?.Id);
        Assert.Null(DetailLayout.Find(view, "OverviewApplyOrder"));
    });

    private static OneListHarness Opened()
    {
        var h = new OneListHarness();
        h.Open.Open(OneListHarness.Group);
        h.Open.Enter(A);
        h.Hub.Apply(new RepositoryOpened(A, Now));
        h.Put(A, new Shop("one"), new Shop("two"));
        h.Put(B);
        h.Put(C);
        return h;
    }

    private static HwndSource Show(FrameworkElement view)
    {
        var window = new HwndSource(new HwndSourceParameters("list-use", 1100, 900) { WindowStyle = 0 }) { RootVisual = view };
        view.UpdateLayout();
        Drain();
        return window;
    }

    private static void Drain() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
}
