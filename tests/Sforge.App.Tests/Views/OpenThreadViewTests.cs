using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Fakes.StopHarness;
using static Sforge.App.Tests.Views.DetailLayout;

namespace Sforge.App.Tests.Views;

/// <summary>
/// 來自規格留言 of an inbox card in the real view (inbox-source): the detail page is not shown while the inbox is, so
/// its view is created after <see cref="WorkspaceDetailViewModel.OpenThread"/>, and still scrolls to the thread, once.
/// </summary>
public sealed class OpenThreadViewTests
{
    private const string Other = "w2";

    private readonly StopHarness _s = new();

    [Fact]
    [Trait("AC", "inbox.line-source")]
    public void AViewCreatedAfterOpenThread_ShowsTheThread() => InWindow((page, host) =>
    {
        Comment(Id, "c1");
        _s.Workspace(Spec());
        page.Open(Id);

        page.OpenThread(Id, "c1");
        host.Content = page;

        AssertShown(host, "Thread-c1");
    });

    [Fact]
    [Trait("AC", "inbox.line-source")]
    public void AWorkspaceReadAfterTheViewAppeared_ShowsTheThread() => InWindow((page, host) =>
    {
        Comment(Id, "c1");
        _s.H.List(Ws(Id));

        page.OpenThread(Id, "c1");
        host.Content = page;
        Settle();
        Assert.True(page.IsLoading);
        _s.Reread(Spec());

        AssertShown(host, "Thread-c1");
    });

    [Fact]
    [Trait("AC", "inbox.line-source")]
    public void TheNextVisitOfThePage_DoesNotScrollAgain() => InWindow((page, host) =>
    {
        Comment(Id, "c1");
        _s.Workspace(Spec());
        page.OpenThread(Id, "c1");
        host.Content = page;
        AssertShown(host, "Thread-c1");

        // A new read while the page shows, after the developer scrolled back, and then a new visit.
        Scroller(host).ScrollToTop();
        _s.Reread(Spec());
        AssertAtTop(host);
        host.Content = "another page";
        Settle();
        host.Content = page;

        AssertAtTop(host);
    });

    [Fact]
    [Trait("AC", "inbox.line-source")]
    public void AThreadThatIsGone_DoesNotScrollWhenItComesBack() => InWindow((page, host) =>
    {
        Comment(Id, "c1");
        _s.Workspace(Spec());
        page.OpenThread(Id, "c2");
        host.Content = page;
        AssertAtTop(host);

        Comment(Id, "c2");
        _s.Reread(Spec());
        Settle();

        Assert.NotNull(Find(host, "Thread-c2"));
        AssertAtTop(host);
    });

    [Fact]
    [Trait("AC", "inbox.line-source")]
    public void APageLeftBeforeItsRead_DoesNotScrollOnTheNextVisit() => InWindow((page, host) =>
    {
        Comment(Id, "c1");
        _s.H.List(Ws(Id));
        page.OpenThread(Id, "c1");
        host.Content = page;
        Settle();

        host.Content = "another page";
        Settle();
        _s.Reread(Spec());
        host.Content = page;

        AssertAtTop(host);
    });

    [Fact]
    [Trait("AC", "inbox.line-source")]
    public void AWorkspaceLeftForAnother_DoesNotScrollEither() => InWindow((page, host) =>
    {
        Comment(Id, "c1");
        Comment(Other, "c1");
        _s.H.List(Ws(Id), Ws(Other));
        _s.H.Read(Other, Spec(), Verify());
        page.OpenThread(Id, "c1");
        host.Content = page;
        Settle();

        page.Open(Other);
        page.SelectedTab = DetailTab.Spec;
        AssertAtTop(host);
        _s.Reread(Spec());
        page.Open(Id);
        page.SelectedTab = DetailTab.Spec;

        AssertAtTop(host);
    });

    // The goal fills more than the window, so the thread on the decision below it is out of view at the top.
    private static ReqView Spec() =>
        Req(string.Join("\n\n", Enumerable.Repeat("A long goal line that takes room.", 30)), [Decision("filter-bar", "The filter bar is above the list", "It is used most")], [], []);

    private void Comment(string workspace, string id) => _s.Reviews.Files[Ws(workspace).Path] = new ReviewFile(
        2,
        [new ReviewComment(id, "Decision-filter-bar", "The filter bar is above the list", "And on a small screen?", CommentState.Sent, null, false, Now.AddMinutes(-20), 1)],
        [new ReviewRound(1, Now.AddMinutes(-20), null)],
        null);

    // Shows pages as the shell does: a ContentControl that creates the view of its content from ViewTemplates.xaml.
    private void InWindow(Action<WorkspaceDetailViewModel, ContentControl> test) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var host = new ContentControl();
        var window = new Window
        {
            Content = host,
            Width = 900,
            Height = 600,
            Left = -20000,
            Top = -20000,
            WindowStyle = WindowStyle.None,
            ShowInTaskbar = false,
            ShowActivated = false,
        };
        window.Show();
        try
        {
            test(Create(_s, AppLocale.TraditionalChinese), host);
        }
        finally
        {
            window.Close();
        }
    });

    private static void AssertShown(ContentControl host, string automationId)
    {
        Settle();
        var scroller = Scroller(host);
        var top = Bounds(Element(scroller, automationId), scroller).Top;
        Assert.True(top >= 0 && top < scroller.ViewportHeight - 72, $"{automationId} is at {top:0} of {scroller.ViewportHeight:0} visible.");
    }

    private static void AssertAtTop(ContentControl host)
    {
        Settle();
        var scroller = Scroller(host);
        Assert.True(scroller.ScrollableHeight > 100, "The page fits in the window; the test needs a longer one.");
        Assert.Equal(0, scroller.VerticalOffset);
    }

    private static ScrollViewer Scroller(ContentControl host) =>
        Descendants(host).OfType<ScrollViewer>().Single(s => s.Name == "Scroller");

    // Runs every queued dispatcher operation down to the idle ones, the deferred scroll included.
    private static void Settle()
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ContextIdle, () => { });
        }
    }
}
