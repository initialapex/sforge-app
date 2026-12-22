using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.Views;

/// <summary>The PR / MR link as the inbox and 總覽 draw it, and the keys that reach it on 總覽 (overview-keyboard).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class PrLinkViewTests
{
    private const string PrRow = "OverviewWaiting-b-stops-b1";
    private const string PrButton = "OverviewWaitingOpenPr-b-stops-b1";
    private const string PlainRow = "OverviewWaiting-c-stops-c1";
    private const string PlainButton = "OverviewWaitingOpenPr-c-stops-c1";
    private const string PrUrl = "https://github.com/o/r/pull/41";

    [Fact]
    [Trait("AC", "inbox.pr-link")]
    public void TheInboxCard_ShowsTheButtonTheNoteAndTheLink() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var hub = new InboxHub().Sections();
        hub.Hub.Apply(new PermissionRequested(PrCardAsk(InboxHub.S1, "pr9"), InboxHub.Now));
        var links = new FakeLinkOpener();
        var sessions = new FakeAgentSessions();
        var view = new InboxView
        {
            DataContext = new InboxViewModel(
                hub.Hub, sessions, new FakeWorkspaceCloser(), new FakeClipboard(), new FakeNotifications(), new FakeFolderOpener(),
                new Localizer(AppLocale.TraditionalChinese), TimeProvider.System, new FakeChatPanel(), links: links),
        };
        Layout(view);

        Assert.True(Shown(view, "InboxQuestionOpenPrButton-pr9"));
        Assert.True(Shown(view, "InboxQuestionAutoNote-pr9"));
        var text = Descendants(view).OfType<TextBlock>().Single(t => AutomationProperties.GetAutomationId(t) == "InboxQuestionText-pr9-0" && t.ActualHeight > 0);
        var link = Assert.Single(text.Inlines.OfType<Hyperlink>());
        Assert.Equal("InboxQuestionLink-pr9", AutomationProperties.GetAutomationId(link));
        Assert.Equal(PrQuestion, new TextRange(text.ContentStart, text.ContentEnd).Text);

        ((IInvokeProvider)ContentElementAutomationPeer.CreatePeerForElement(link).GetPattern(PatternInterface.Invoke)).Invoke();

        Assert.Equal([PrUrl], links.Opened);
        Assert.Empty(sessions.Answers);
    });

    [Fact]
    [Trait("AC", "overview.pr-link")]
    public void TheOverviewButton_ShowsOnThePrRowOnly_AndOpensThePage() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = Group();
        List<OverviewTarget> opened = [];
        h.Overview.OpenRequested += (_, target) => opened.Add(target);
        var view = new OverviewView { DataContext = h.Overview };
        Layout(view);

        Assert.True(Shown(view, PrRow));
        Assert.True(Shown(view, PlainRow));
        Assert.True(Shown(view, PrButton), PrButton + " is not shown");
        Assert.False(Shown(view, PlainButton));

        var button = Named(view, PrButton);
        ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.Invoke)).Invoke();
        Drain();

        Assert.Equal([PrUrl], h.Links.Opened);
        Assert.Empty(opened);
    });

    [Fact]
    [Trait("AC", "overview.pr-link-keyboard")]
    public void TheArrows_ReachTheButton_AndMoveBetweenTheRows() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = Group();
        var view = new OverviewView { DataContext = h.Overview };
        using var window = Host(view);
        Assert.True(Named(view, PrRow).Focus());
        Assert.Equal(PrRow, Focused());

        Press(Key.Right);
        Assert.Equal(PrButton, Focused());

        Press(Key.Left);
        Assert.Equal(PrRow, Focused());

        Press(Key.Right);
        Press(Key.Down);
        Assert.Equal(PlainRow, Focused());

        Press(Key.Left);
        Assert.Equal(PrRow, Focused());
    });

    [Fact]
    [Trait("AC", "overview.pr-link-keyboard")]
    public void TheButton_KeepsTheFocus_WhenTheListUpdates() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = Group();
        var view = new OverviewView { DataContext = h.Overview };
        using var window = Host(view);
        Named(view, PrRow).Focus();
        Press(Key.Right);
        Assert.Equal(PrButton, Focused());
        var before = h.Overview.Waiting;

        h.Time.Advance(TimeSpan.FromMinutes(5));
        h.Read(GroupHarness.C, [GroupHarness.Ws(GroupHarness.C, "c1"), GroupHarness.Ws(GroupHarness.C, "c2")], [GroupHarness.Asks("c2", 1)]);
        Drain();

        Assert.NotSame(before, h.Overview.Waiting);
        Assert.Equal(3, h.Overview.Waiting.Count);
        Assert.Equal(PrButton, Focused());
    });

    // b1's agent waits on a PR card, c1's on a plain question; the rows stand in this order.
    private static GroupHarness Group()
    {
        var h = new GroupHarness();
        h.Open.Open(GroupHarness.Group);
        h.Open.Enter(GroupHarness.A);
        h.Hub.Apply(new RepositoryOpened(GroupHarness.A, GroupHarness.Now));
        h.Read(GroupHarness.B, [GroupHarness.Ws(GroupHarness.B, "b1", "pr")]);
        h.Read(GroupHarness.C, [GroupHarness.Ws(GroupHarness.C, "c1")]);
        var (b, c) = (Guid.NewGuid(), Guid.NewGuid());
        h.Hub.Apply(new AgentSessionOpened(b, "b1", "b1-lead", GroupHarness.Now) { Repository = GroupHarness.B });
        h.Hub.Apply(new AgentSessionOpened(c, "c1", "c1-lead", GroupHarness.Now) { Repository = GroupHarness.C });
        h.Hub.Apply(new PermissionRequested(PrCardAsk(b, "pr"), GroupHarness.Now));
        h.Hub.Apply(new PermissionRequested(Card(c, "q", "範圍", "Which scope?", "小", "大"), GroupHarness.Now));
        Assert.Equal([PrRow, PlainRow], h.Overview.Waiting.Select(w => w.AutomationId));
        return h;
    }

    // The keyboard focus needs a window; this one is never shown on the screen.
    private static HwndSource Host(FrameworkElement view)
    {
        var source = new HwndSource(new HwndSourceParameters("pr-link", 1100, 900) { WindowStyle = 0 }) { RootVisual = view };
        view.UpdateLayout();
        Drain();
        return source;
    }

    private static void Press(Key key)
    {
        var target = Assert.IsAssignableFrom<UIElement>(Keyboard.FocusedElement);
        var source = PresentationSource.FromVisual(target)!;
        var preview = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        target.RaiseEvent(preview);
        if (!preview.Handled)
        {
            target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
        }

        Drain();
    }

    private static string? Focused() =>
        Keyboard.FocusedElement is DependencyObject element ? AutomationProperties.GetAutomationId(element) : null;

    private static void Drain() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static void Layout(FrameworkElement view)
    {
        view.Measure(new Size(1100, 6000));
        view.Arrange(new Rect(0, 0, 1100, 6000));
        view.UpdateLayout();
    }

    private static FrameworkElement Named(DependencyObject root, string id) =>
        Descendants(root).OfType<FrameworkElement>().First(e => AutomationProperties.GetAutomationId(e) == id);

    private static bool Shown(DependencyObject root, string id) =>
        Descendants(root).OfType<FrameworkElement>().Any(e => AutomationProperties.GetAutomationId(e) == id && e.ActualHeight > 0);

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
