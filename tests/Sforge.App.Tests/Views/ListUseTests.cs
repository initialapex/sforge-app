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
        var list = (UIElement)view.FindName("List");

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
        var view = new WorkspacesView { DataContext = h.Workspaces };
        using var window = Show(view);
        var focused = (UIElement)DetailLayout.Element(view, "WorkspaceOpen-app-one");
        Assert.True(focused.Focus());
        focused.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(focused)!, 0, Key.F2) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

        // The other row begins to wait: it stays below.
        h.Put(A, new Shop("one"), new Shop("two") { Questions = 1 });
        Drain();
        Assert.True(h.Workspaces.HasNewOrder);
        Assert.Equal("one", h.Workspaces.Rows()[0].Id);

        var button = Assert.IsType<Button>(DetailLayout.Element(view, "WorkspacesApplyOrder"));
        button.Command.Execute(null);
        Drain();

        Assert.Equal(["two", "one"], h.Workspaces.Rows().Select(r => r.Id));
        Assert.Same(focused, Keyboard.FocusedElement);
        Assert.Null(DetailLayout.Find(view, "WorkspacesApplyOrder"));
    });

    // A host may make a new view for every showing of a page, and take the view model away from the old one.
    [Fact]
    public void AViewThatIsReplaced_EndsItsUse_AndTheNextOneBeginsItsOwn() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = Opened();
        var page = h.Workspaces;
        bool IsInUse() => page.IsListInUse;
        var host = HostOf(page);
        using var window = Show(host);

        var first = ListIn(host);
        Point(first, Mouse.MouseEnterEvent);
        Assert.True(IsInUse());

        host.Content = "another page";
        Drain();
        Assert.False(IsInUse());

        host.Content = page;
        Drain();
        var second = ListIn(host);
        Assert.NotSame(first, second);
        Assert.False(IsInUse());
        Point(second, Mouse.MouseEnterEvent);
        Assert.True(IsInUse());
        Point(second, Mouse.MouseLeaveEvent);
        Assert.False(IsInUse());
    });

    [Fact]
    public void AnOldViewThatGoesLate_DoesNotEndTheUseOfTheNewOne() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = Opened();
        var page = h.Workspaces;
        bool IsInUse() => page.IsListInUse;
        var old = HostOf(page);
        using var oldWindow = Show(old);
        Point(ListIn(old), Mouse.MouseEnterEvent);
        var next = HostOf(page);
        using var window = Show(next);
        Point(ListIn(next), Mouse.MouseEnterEvent);

        old.Content = "another page";
        Drain();
        Assert.True(IsInUse());

        Point(ListIn(next), Mouse.MouseLeaveEvent);
        Assert.False(IsInUse());
    });

    private static ContentControl HostOf(object page)
    {
        var template = new DataTemplate(page.GetType()) { VisualTree = new FrameworkElementFactory(typeof(WorkspacesView)) };
        return new ContentControl { Content = page, Resources = { [new DataTemplateKey(page.GetType())] = template } };
    }

    private static UIElement ListIn(ContentControl host) =>
        DetailLayout.Descendants(host).OfType<WorkListBox>().Single();

    private static void Point(UIElement list, RoutedEvent at) =>
        list.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = at });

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
