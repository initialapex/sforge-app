using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>The question of 收尾 as it is drawn: its files and buttons fit, and the keyboard reaches them.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class CloseQuestionViewTests
{
    private const string Id = "same";
    private static readonly string[] Many = [.. Enumerable.Range(1, 400).Select(i => $"src/a-folder-with-a-long-name/another-folder-with-a-long-name/File{i:000}.cs")];

    public enum Place
    {
        Overview,
        List,
        Detail,
    }

    public static TheoryData<Place, double> Sizes()
    {
        var sizes = new TheoryData<Place, double>();
        foreach (var place in Enum.GetValues<Place>())
        {
            sizes.Add(place, 1200);
            sizes.Add(place, 720);
            sizes.Add(place, 400);
        }

        return sizes;
    }

    [Theory]
    [MemberData(nameof(Sizes))]
    public void TheFilesAndButtons_AreNotCut_AndTheListStaysLow(Place place, double width) => Show(place, width, (_, view, id) =>
    {
        var files = Element(view, id("CloseFiles"));
        Assert.InRange(files.ActualHeight, 100, 150);
        foreach (var part in (string[])["CloseText", "CloseFiles", "CloseCancel", "CloseDiscard", "CloseOpenFolder"])
        {
            var element = Element(view, id(part));
            var box = element.TransformToAncestor(view).TransformBounds(new Rect(element.RenderSize));
            Assert.True(box.Left >= 0 && box.Right <= width, $"{part} {box} is outside {width}.");
            Assert.True(System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(element) is null, $"{part} is cut.");
        }

        var lefts = new[] { "CloseCancel", "CloseDiscard", "CloseOpenFolder" }
            .Select(p => Element(view, id(p)).TransformToAncestor(view).Transform(default)).Select(p => (p.Y * 10000) + p.X).ToList();
        Assert.Equal(lefts.Order(), lefts);
        Assert.False(Has(view, id("CloseConfirm")));
        Assert.False(Has(view, id("CloseRetry")));
    });

    [Theory]
    [InlineData(Place.Overview)]
    [InlineData(Place.List)]
    [InlineData(Place.Detail)]
    public void AChangeOfTheHub_KeepsTheScrollPosition_AndANewListStartsAtCancel(Place place) => Show(place, 1000, (h, view, id) =>
    {
        Assert.Equal(id("CloseCancel"), Focused());
        var scroller = Descendants(Element(view, id("CloseFiles"))).OfType<ScrollViewer>().First();
        scroller.ScrollToVerticalOffset(500);
        Drain();
        var offset = scroller.VerticalOffset;
        Assert.True(offset > 400);
        h.Put(B, new Shop("other"));
        Drain();
        Assert.Equal(offset, scroller.VerticalOffset);
        Assert.Equal(id("CloseCancel"), Focused());

        var discard = (Button)Element(view, id("CloseDiscard"));
        discard.Focus();
        h.Closer.Uncommitted = new(["new.txt"], null);
        h.Closer.ReadGate = new TaskCompletionSource();
        discard.Command.Execute(discard.CommandParameter);
        Drain();
        Assert.False(discard.IsEnabled);
        h.Closer.ReadGate.SetResult();
        Drain();
        Assert.Empty(h.Closer.Closed);
        Assert.Equal(id("CloseCancel"), Focused());

        h.Closer.ReadGate = null;
        h.Closer.Uncommitted = new(null, "locked");
        discard.Command.Execute(discard.CommandParameter);
        Drain();
        Assert.Equal(id("CloseCancel"), Focused());
        var retry = (Button)Element(view, id("CloseRetry"));
        retry.Focus();
        retry.Command.Execute(retry.CommandParameter);
        Drain();
        Assert.Equal(id("CloseCancel"), Focused());
    });

    [Fact]
    public void InTheOverview_TheArrowsReachTheFiles_AndScrollThem() => Show(Place.Overview, 1000, (_, view, id) =>
    {
        var files = (ListBox)Element(view, id("CloseFiles"));
        Press(Key.Left);
        Assert.True(files.IsKeyboardFocusWithin);
        Press(Key.Down);
        Press(Key.Down);
        Assert.True(files.IsKeyboardFocusWithin);
        Assert.Equal(1, files.SelectedIndex);
        Press(Key.Right);
        Assert.Equal(id("CloseCancel"), Focused());
        Press(Key.Left);
        Press(Key.Escape);
        Assert.False(Has(view, id("CloseCancel")));
    });

    [Fact]
    public void InTheList_EscapeOnAFile_TakesTheQuestionBack() => Show(Place.List, 1000, (_, view, id) =>
    {
        ((ListBox)Element(view, id("CloseFiles"))).Focus();
        Press(Key.Down);
        Assert.IsType<ListBoxItem>(Keyboard.FocusedElement);
        Press(Key.Escape);
        Assert.False(Has(view, id("CloseCancel")));
    });

    // A merged workspace whose close asks about the many files, after 收尾 was pressed with the keyboard.
    private static void Show(Place place, double width, Action<OneListHarness, FrameworkElement, Func<string, string>> test) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness();
        h.Open.Open(OneListHarness.Group);
        h.Open.Enter(A);
        h.Hub.Apply(new RepositoryOpened(A, Now));
        h.Put(A, new Shop(Id, "pr") { Merged = true });
        h.Put(B);
        h.Put(C);
        h.Closer.Uncommitted = new(Many, null);
        if (place == Place.Detail)
        {
            h.Detail.Open(Id);
        }

        FrameworkElement view = place switch
        {
            Place.Overview => new OverviewView { DataContext = h.Overview },
            Place.List => new WorkspacesView { DataContext = h.Workspaces },
            _ => new WorkspaceDetailView { DataContext = h.Detail },
        };
        Func<string, string> id = place switch
        {
            Place.Overview => part => $"Overview{part}-app-{Id}",
            Place.List => part => $"Workspace{part}-app-{Id}",
            _ => part => "Detail" + part,
        };
        using var window = new HwndSource(new HwndSourceParameters("close-question", (int)width, 900) { WindowStyle = 0 }) { RootVisual = view };
        view.Width = width;
        view.UpdateLayout();
        Drain();
        var close = (Button)Element(view, id("Close"));
        Assert.True(close.Focus());
        close.Command.Execute(close.CommandParameter);
        Drain();
        test(h, view, id);
    });

    private static void Press(Key key)
    {
        var target = Assert.IsAssignableFrom<UIElement>(Keyboard.FocusedElement);
        foreach (var route in (RoutedEvent[])[Keyboard.PreviewKeyDownEvent, Keyboard.KeyDownEvent])
        {
            var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, 0, key) { RoutedEvent = route };
            target.RaiseEvent(e);
            if (e.Handled)
            {
                break;
            }
        }

        Drain();
    }

    private static string? Focused() =>
        Keyboard.FocusedElement is DependencyObject element ? AutomationProperties.GetAutomationId(element) : null;

    private static FrameworkElement Element(DependencyObject view, string id) =>
        Descendants(view).OfType<FrameworkElement>().Single(e => e.IsVisible && AutomationProperties.GetAutomationId(e) == id);

    private static bool Has(DependencyObject view, string id) =>
        Descendants(view).OfType<FrameworkElement>().Any(e => e.IsVisible && AutomationProperties.GetAutomationId(e) == id);

    private static void Drain() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in Descendants(child))
            {
                yield return below;
            }
        }
    }
}
