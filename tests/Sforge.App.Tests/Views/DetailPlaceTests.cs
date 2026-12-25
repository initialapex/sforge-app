using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DecisionBench;

namespace Sforge.App.Tests.Views;

/// <summary>
/// The waiting card in use on the detail stays where it is while the header above it changes its height by itself; without
/// one the page shows its start as ever. And where the focus goes when its card has gone.
/// </summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class DetailPlaceTests
{
    private const string LongLabel = "保留使用者目前的捲動位置與選取，並在背景逐列比對每一台裝置的最後回應時間，只替換真正有變動的列（包含狀態、最後回應與韌體版本三個欄位）";
    private static readonly string[] Options = ["DetailQuestionOption-q-0-0", "DetailQuestionOption-q-0-1", "DetailQuestionOther-q-0"];
    private static readonly string[] Decisions = ["InboxCardOption-w1-a-0", "InboxCardOption-w1-a-1", "InboxCardOption-w1-b-0"];
    private static readonly AskedQuestion Long = Scope with { Options = [new(LongLabel + "A"), new(LongLabel + "B")] };

    private static void WithPage(int width, int height, Action<DecisionBench, ViewHost> test) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var bench = new DecisionBench();
        bench.Page.IsShown = true;
        using var host = new ViewHost(new WorkspaceDetailView { DataContext = bench.Page }, width, height);
        test(bench, host);
    });

    // From the end of the page up; more than the page is long is its start. 1600 is a page too short to scroll.
    [Theory]
    [InlineData(380, 754, 0)]
    [InlineData(380, 754, 10)]
    [InlineData(380, 754, 30)]
    [InlineData(380, 754, 60)]
    [InlineData(380, 754, 200)]
    [InlineData(380, 754, 9999)]
    [InlineData(660, 754, 0)]
    [InlineData(660, 754, 20)]
    [InlineData(660, 754, 9999)]
    [InlineData(380, 1600, 0)]
    [InlineData(660, 1040, 0)]
    public void ACountdown_MovesNoOption_AtItsStartAndAtItsEnd(int width, int height, double aboveEnd) => WithPage(width, height, (b, view) =>
    {
        b.Ask("q", Long);
        ViewHost.Drain();
        ScrollTo(view, Scroller(view).ScrollableHeight - aboveEnd);
        var before = Tops(view, Options);
        var banner = view["DetailBanner"].ActualHeight;

        b.Card.Cards[0].Options[1].IsSelected = true;
        ViewHost.Drain();
        Assert.True(view["DetailBanner"].ActualHeight > banner + 10);
        AssertSame(before, Tops(view, Options));

        b.Page.Banner!.Countdown!.UndoCommand.Execute(null);
        ViewHost.Drain();
        Assert.Equal(banner, view["DetailBanner"].ActualHeight);
        AssertSame(before, Tops(view, Options));
    });

    // The focus goes back to the option, which would scroll one that is partly or wholly out of sight.
    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    [InlineData(9999)]
    public void TheUndoOfTheBanner_MovesNoOption(double aboveEnd) => WithPage(380, 754, (b, view) =>
    {
        b.Ask("q", Long);
        ViewHost.Drain();
        ScrollTo(view, Scroller(view).ScrollableHeight - aboveEnd);
        var before = Tops(view, Options);
        b.Card.Cards[0].Options[1].IsSelected = true;
        ViewHost.Drain();

        var undo = (Button)view["DetailBannerUndo"];
        undo.Focus();
        ((IInvokeProvider)new ButtonAutomationPeer(undo).GetPattern(PatternInterface.Invoke)).Invoke();
        ViewHost.Drain();

        Assert.Equal(Options[1], ViewHost.Focused);
        AssertSame(before, Tops(view, Options));
    });

    // Every height between a page that scrolls and one that does not: the scroll bar comes with the countdown.
    [Fact]
    public void ACountdown_MovesNoOption_WhereThePageBeginsToScroll() => WithPage(380, 900, (b, view) =>
    {
        b.Ask("q", Long);
        ViewHost.Drain();
        var fits = 900 + Scroller(view).ScrollableHeight;
        foreach (var height in Enumerable.Range(0, 12).Select(n => fits - 40 + (n * 20)))
        {
            view.View.Height = height;
            ViewHost.Drain();
            ScrollTo(view, 0);
            var before = Tops(view, Options);
            b.Card.Cards[0].Options[1].IsSelected = true;
            ViewHost.Drain();
            AssertSame(before, Tops(view, Options));
            b.Page.Banner!.Countdown!.UndoCommand.Execute(null);
            ViewHost.Drain();
            AssertSame(before, Tops(view, Options));
        }
    });

    [Theory]
    [InlineData(300, 754, 0)]
    [InlineData(300, 754, 100)]
    [InlineData(300, 754, 9999)]
    [InlineData(300, 2600, 0)]
    public void AQuestionThatArrives_MovesNoDecisionCard_WithTheFocusInOne(int width, int height, double offset) => WithPage(width, height, (b, view) =>
    {
        ShowSpec(b);
        view[Decisions[0]].Focus();
        ScrollTo(view, offset);
        var before = Tops(view, Decisions);
        var header = view["DetailHeader"].ActualHeight;

        b.Ask("q", Scope);
        ViewHost.Drain();
        Assert.True(view["DetailHeader"].ActualHeight > header + 10, "The banner does not grow.");
        AssertSame(before, Tops(view, Decisions));

        b.Withdraw("q");
        ViewHost.Drain();
        Assert.Equal(header, view["DetailHeader"].ActualHeight);
        AssertSame(before, Tops(view, Decisions));
    });

    // The page is opened with the tall banner, so there is nothing above to scroll back to.
    [Fact]
    public void ABannerThatShrinks_MovesNoDecisionCard_AndLeavesNoGapBehind() => WithPage(300, 754, (b, view) =>
    {
        b.Ask("q", Scope);
        ShowSpec(b);
        view[Decisions[0]].Focus();
        ScrollTo(view, 0);
        var before = Tops(view, Decisions);

        b.Withdraw("q");
        ViewHost.Drain();
        AssertSame(before, Tops(view, Decisions));

        // Also while the focus stays in the card.
        ScrollTo(view, 200);
        ScrollTo(view, 0);
        AssertStart(view);
    });

    // The banner of a stopped agent is higher than any other.
    [Theory]
    [InlineData(1280)]
    [InlineData(800)]
    public void AnAgentThatStopsAndGoesOn_LeavesNoGapOnTheSummary(int width) => WithPage(width - 420, 754, (b, view) =>
    {
        var header = view["DetailHeader"].ActualHeight;
        Stop(b);
        Assert.True(view["DetailHeader"].ActualHeight > header + 10, "The banner does not grow.");
        AssertStart(view);

        b.Say("go on");
        ViewHost.Drain();
        Assert.Equal(header, view["DetailHeader"].ActualHeight);
        AssertStart(view);

        Stop(b);
        b.Ask("q", Scope);
        ViewHost.Drain();
        AssertStart(view);
    });

    // The card that was picked is on another tab.
    [Theory]
    [InlineData(860, DetailTab.Spec, "sent")]
    [InlineData(860, DetailTab.Checks, "sent")]
    [InlineData(380, DetailTab.Spec, "sent")]
    [InlineData(380, DetailTab.Checks, "sent")]
    [InlineData(380, DetailTab.Spec, "undone")]
    [InlineData(380, DetailTab.Checks, "undone")]
    [InlineData(380, DetailTab.Spec, "withdrawn")]
    [InlineData(380, DetailTab.Checks, "withdrawn")]
    public void AnAnswerThatEndsWhileAnotherTabIsOpen_LeavesItsStart(int width, DetailTab tab, string end) => WithPage(width, 754, (b, view) =>
    {
        b.H.Read("w1", DetailHarness.Req(open: Open), DetailHarness.Verify());
        b.Ask("q", Long);
        ViewHost.Drain();
        b.Card.Cards[0].Options[1].IsSelected = true;
        ViewHost.Drain();
        b.Page.SelectedTab = tab;
        ViewHost.Drain();
        AssertStart(view);
        var header = view["DetailHeader"].ActualHeight;

        switch (end)
        {
            case "sent":
                b.Pass(6);
                Assert.Single(b.Agents.Answers);
                ViewHost.Drain();
                Stop(b);
                break;
            case "undone":
                b.Page.Banner!.Countdown!.UndoCommand.Execute(null);
                break;
            default:
                b.Withdraw("q");
                break;
        }

        ViewHost.Drain();
        Assert.True(Math.Abs(view["DetailHeader"].ActualHeight - header) > 10, "The header does not change.");
        AssertStart(view);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThePlace_IsGivenBack_OnceTheFocusHasLeftTheCard(bool grows) => WithPage(300, 754, (b, view) =>
    {
        if (!grows)
        {
            b.Ask("q", Scope);
        }

        ShowSpec(b);
        view[Decisions[0]].Focus();
        ScrollTo(view, 0);
        var before = Tops(view, Decisions);
        if (grows)
        {
            b.Ask("q", Scope);
        }
        else
        {
            b.Withdraw("q");
        }

        ViewHost.Drain();
        AssertSame(before, Tops(view, Decisions));

        view["DetailTab-Spec"].Focus();
        ViewHost.Drain();
        AssertStart(view);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AScrollOfTheDeveloper_IsNotTakenBack(bool grows) => WithPage(300, 754, (b, view) =>
    {
        if (!grows)
        {
            b.Ask("q", Scope);
        }

        ShowSpec(b);
        view[Decisions[0]].Focus();
        ScrollTo(view, 0);
        if (grows)
        {
            b.Ask("q", Scope);
        }
        else
        {
            b.Withdraw("q");
        }

        ViewHost.Drain();
        ScrollTo(view, 300);
        var place = Tops(view, Decisions);
        view["DetailTab-Spec"].Focus();
        ViewHost.Drain();
        AssertSame(place, Tops(view, Decisions));
        Assert.Equal(new Thickness(24, 18, 24, 80), Content(view).Margin);
    });

    // Every kind of card that takes an answer keeps its place while the focus is in it.
    [Theory]
    [InlineData("question")]
    [InlineData("permission")]
    [InlineData("cancelled")]
    public void TheCardWithTheFocus_StaysWhereItIs(string kind) => WithPage(300, 754, (b, view) =>
    {
        var id = "";
        switch (kind)
        {
            case "question":
                b.Ask("q", Scope);
                id = Options[0];
                break;
            case "permission":
                b.Hub.Apply(new PermissionRequested(InboxHub.Ask(S, "p", "ls", PermissionRisk.Normal), b.H.Time.GetUtcNow()));
                id = "DetailPermissionDeny-p";
                break;
            default:
                b.Ask("q", Scope);
                b.Card.Cards[0].Options[1].IsSelected = true;
                b.Withdraw("q");
                id = "DetailQuestionDismiss-q";
                break;
        }

        ViewHost.Drain();
        AssertStaysWithTheFocus(view, id, () => b.H.List(LongTitle));
    });

    [Fact]
    public void TheManualCheckWithTheFocus_StaysWhereItIs() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var checks = new ChecksHarness("m1", "m2").Listed();
        using var view = new ViewHost(new WorkspaceDetailView { DataContext = checks.Page() }, 300, 754);
        AssertStaysWithTheFocus(view, "CheckPass-m2", () => checks.H.List(LongTitle));
    });

    private static readonly WorkspaceInfo LongTitle = DetailHarness.Ws("w1", "verify") with { Title = LongLabel };

    private static void AssertStaysWithTheFocus(ViewHost view, string id, Action change)
    {
        view[id].Focus();
        ViewHost.Drain();
        var before = Tops(view, [id]);
        var header = view["DetailHeader"].ActualHeight;
        change();
        ViewHost.Drain();
        Assert.True(Math.Abs(view["DetailHeader"].ActualHeight - header) > 10, "The header does not change.");
        AssertSame(before, Tops(view, [id]));
    }

    [Fact]
    public void ATabThatIsPicked_ShowsItsStart_AfterThePlaceWasKept() => WithPage(300, 754, (b, view) =>
    {
        ShowSpec(b);
        view[Decisions[0]].Focus();
        ScrollTo(view, 0);
        b.Ask("q", Scope);
        ViewHost.Drain();
        var kept = Scroller(view).VerticalOffset;
        Assert.True(kept > 10);

        b.Page.SelectedTab = DetailTab.Checks;
        ViewHost.Drain();
        Assert.Equal(0, Scroller(view).VerticalOffset);
        Assert.Equal(new Thickness(24, 18, 24, 80), Content(view).Margin);
    });

    [Fact]
    public void ATabThatIsPicked_ScrollsNothing() => WithPage(300, 754, (b, view) =>
    {
        ShowSpec(b);
        ScrollTo(view, 0);
        foreach (var tab in new[] { DetailTab.Summary, DetailTab.Checks, DetailTab.Spec })
        {
            b.Page.SelectedTab = tab;
            ViewHost.Drain();
            Assert.Equal(0, Scroller(view).VerticalOffset);
        }
    });

    // 概要 moves with its first card anyway: the card shows its top, not a part under the header.
    [Fact]
    public void TheFirstCard_ShowsItsTop_AndThePageItsStart_OnceItHasGone() => WithPage(300, 754, (b, view) =>
    {
        var header = view["DetailHeader"].ActualHeight;
        b.Ask("q", Long);
        ViewHost.Drain();
        Assert.True(view["DetailHeader"].ActualHeight > header + 10, "The banner does not grow.");
        Assert.Equal(0, Scroller(view).VerticalOffset);

        b.Card.Cards[0].Options[1].IsSelected = true;
        ViewHost.Drain();
        Assert.True(Scroller(view).VerticalOffset > 10);
        b.Pass(6);
        ViewHost.Drain();
        Assert.Single(b.Agents.Answers);
        Assert.Equal(0, Scroller(view).VerticalOffset);
    });

    [Theory]
    [InlineData(300, 700)]
    [InlineData(900, 754)]
    [InlineData(500, 300)]
    public void AResizedWindow_ScrollsNothing(int width, int height) => WithPage(420, 754, (b, view) =>
    {
        b.Ask("q", Long);
        ViewHost.Drain();
        var header = view["DetailHeader"].ActualHeight;
        (view.View.Width, view.View.Height) = (width, height);
        ViewHost.Drain();
        Assert.True(width == 300 || Math.Abs(view["DetailHeader"].ActualHeight - header) > 10, "The header does not change.");
        Assert.Equal(0, Scroller(view).VerticalOffset);
        (view.View.Width, view.View.Height) = (420, 754);
        ViewHost.Drain();
        Assert.Equal(0, Scroller(view).VerticalOffset);
    });

    [Fact]
    public void AnotherWorkspace_ScrollsNothing() => WithPage(300, 754, (b, view) =>
    {
        b.Ask("q", Long);
        ViewHost.Drain();
        var header = view["DetailHeader"].ActualHeight;
        foreach (var id in new[] { "w2", "w1" })
        {
            b.Page.Open(id);
            ViewHost.Drain();
            Assert.Equal(0, Scroller(view).VerticalOffset);
            Assert.Equal(new Thickness(24, 18, 24, 80), Content(view).Margin);
        }

        Assert.Equal(header, view["DetailHeader"].ActualHeight);
    });

    // The details of a workspace come after the page has opened.
    [Fact]
    public void TheDetailsThatArrive_ScrollNothing() => WithPage(300, 754, (b, view) =>
    {
        b.H.List(DetailHarness.Ws("w1"), DetailHarness.Ws("w2"), DetailHarness.Ws("w3"));
        b.Page.Open("w3");
        ViewHost.Drain();
        var header = view["DetailHeader"].ActualHeight;

        b.H.Read("w3", DetailHarness.Req(open: Open), DetailHarness.Verify());
        ViewHost.Drain();

        Assert.True(Math.Abs(view["DetailHeader"].ActualHeight - header) > 10, "The header does not change.");
        Assert.Equal(0, Scroller(view).VerticalOffset);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACardThatGoes_GivesTheFocusToTheTitle(bool isSentNow) => WithPage(1100, 900, (b, view) =>
    {
        b.Ask("q", Scope);
        b.Ask("r", Notice);
        b.Pass(0.5);
        ViewHost.Drain();
        view[Options[0]].Focus();
        ViewHost.Press(Key.Enter);
        if (isSentNow)
        {
            ViewHost.Press(Key.Enter, ModifierKeys.Control);
        }
        else
        {
            b.Pass(6);
            ViewHost.Drain();
        }

        Assert.Single(b.Agents.Answers);
        Assert.Equal("DetailTitle", ViewHost.Focused);
        ViewHost.Press(Key.Enter, ModifierKeys.Control);
        ViewHost.Press(Key.Space);
        Assert.Single(b.Agents.Answers);
        Assert.Equal("r", Assert.Single(b.Page.AgentCards).RequestId);
    });

    [Fact]
    public void ACardThatGoes_LeavesTheFocusThatIsElsewhere() => WithPage(1100, 900, (b, view) =>
    {
        b.Ask("q", Scope);
        b.Pass(0.5);
        ViewHost.Drain();
        view[Options[0]].Focus();
        ViewHost.Press(Key.Enter);
        view["DetailTab-Spec"].Focus();
        b.Pass(6);
        ViewHost.Drain();
        Assert.Single(b.Agents.Answers);
        Assert.Equal("DetailTab-Spec", ViewHost.Focused);

        b.Ask("r", Notice);
        ViewHost.Drain();
        Keyboard.ClearFocus();
        b.Withdraw("r");
        ViewHost.Drain();
        Assert.NotEqual("DetailTitle", ViewHost.Focused);
    });

    private static readonly Core.Cli.OpenView[] Open = [DetailHarness.Open("a", "哪一種格式？", ["CSV", "Excel"]), DetailHarness.Open("b", "哪一種檔名？", ["日期", "批號"])];

    private static void ShowSpec(DecisionBench b)
    {
        b.H.Read("w1", DetailHarness.Req(open: Open), null);
        b.Page.SelectedTab = DetailTab.Spec;
        ViewHost.Drain();
    }

    // The agent ends its turn with a question in its text: the banner shows it, with a box for a reply.
    private static void Stop(DecisionBench b)
    {
        b.Chat(new AssistantText(S, "一\n二\n三？"));
        b.Chat(new TurnCompleted(S, "success", false, "一\n二\n三？", 0.1m, 0.1m));
        ViewHost.Drain();
    }

    private static FrameworkElement Content(ViewHost view) => (FrameworkElement)view.View.FindName("ScrolledContent");

    // The page starts right below the header, with nothing but its own margin.
    private static void AssertStart(ViewHost view)
    {
        Assert.Equal(0, Scroller(view).VerticalOffset);
        Assert.Equal(new Thickness(24, 18, 24, 80), Content(view).Margin);
    }

    private static ScrollViewer Scroller(ViewHost view) => (ScrollViewer)view.View.FindName("Scroller");

    private static void ScrollTo(ViewHost view, double offset)
    {
        Scroller(view).ScrollToVerticalOffset(offset);
        ViewHost.Drain();
    }

    private static double[] Tops(ViewHost view, string[] ids) =>
        [.. ids.Select(id => view[id].TransformToAncestor(view.View).Transform(default).Y)];

    private static void AssertSame(double[] expected, double[] actual) => Assert.Equal(expected, actual, (x, y) => Math.Abs(x - y) < 0.6);
}
