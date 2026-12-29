using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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
/// What is in use on the detail stays where it is while something else changes its height by itself: the options of the
/// waiting card, and the card with the focus below the header; without one the page shows its start as ever. And where the
/// focus goes when its card has gone.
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

    // From the end of the card up; more than the card is long is its start. 1600 is a window whose card does not scroll.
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
        ScrollCardTo(view, CardScroller(view).ScrollableHeight - aboveEnd);
        var before = Tops(view, Options);

        b.Card.Cards[0].Options[1].IsSelected = true;
        ViewHost.Drain();
        Assert.True(view.Shows("DetailQuestionCountdown-q"));
        AssertSame(before, Tops(view, Options));

        b.Page.WaitCard.Countdown!.UndoCommand.Execute(null);
        ViewHost.Drain();
        AssertSame(before, Tops(view, Options));
    });

    // The focus goes back to the option, which would scroll one that is partly or wholly out of sight.
    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    [InlineData(9999)]
    public void TheUndo_MovesNoOption(double aboveEnd) => WithPage(380, 754, (b, view) =>
    {
        b.Ask("q", Long);
        ViewHost.Drain();
        ScrollCardTo(view, CardScroller(view).ScrollableHeight - aboveEnd);
        var before = Tops(view, Options);
        b.Card.Cards[0].Options[1].IsSelected = true;
        ViewHost.Drain();

        var undo = (Button)view["DetailQuestionUndo-q"];
        undo.Focus();
        ((IInvokeProvider)new ButtonAutomationPeer(undo).GetPattern(PatternInterface.Invoke)).Invoke();
        ViewHost.Drain();

        Assert.Equal(Options[1], ViewHost.Focused);
        AssertSame(before, Tops(view, Options));
    });

    // Every height between a card that scrolls and one that does not.
    [Fact]
    public void ACountdown_MovesNoOption_WhereTheCardBeginsToScroll() => WithPage(380, 600, (b, view) =>
    {
        b.Ask("q", Long);
        ViewHost.Drain();
        HashSet<bool> scrolls = [];
        foreach (var height in Enumerable.Range(0, 25).Select(n => 600 + (n * 30)))
        {
            view.View.Height = height;
            ViewHost.Drain();
            ScrollCardTo(view, 0);
            scrolls.Add(CardScroller(view).ScrollableHeight > 0);
            var before = Tops(view, Options);
            b.Card.Cards[0].Options[1].IsSelected = true;
            ViewHost.Drain();
            AssertSame(before, Tops(view, Options));
            b.Page.WaitCard.Countdown!.UndoCommand.Execute(null);
            ViewHost.Drain();
            AssertSame(before, Tops(view, Options));
        }

        Assert.Equal(2, scrolls.Count);
    });

    // The line of the Open entries is there already: what comes later is only counted on it.
    [Fact]
    public void AQuestionThatArrives_MovesNoDecisionCard_WithTheFocusInOne() => WithPage(300, 754, (b, view) =>
    {
        ShowSpec(b);
        view[Decisions[0]].Focus();
        var before = Tops(view, Decisions);

        b.Ask("q", Scope);
        ViewHost.Drain();
        Assert.NotNull(b.Page.WaitCard.MoreText);
        AssertSame(before, Tops(view, Decisions));
    });

    [Theory]
    [InlineData(300, 754, 0)]
    [InlineData(300, 754, 100)]
    [InlineData(300, 754, 9999)]
    [InlineData(300, 2600, 0)]
    public void AHeaderThatGrowsAndShrinks_MovesNoDecisionCard_WithTheFocusInOne(int width, int height, double offset) => WithPage(width, height, (b, view) =>
    {
        ShowSpec(b);
        view[Decisions[0]].Focus();
        ScrollTo(view, offset);
        var before = Tops(view, Decisions);
        var header = view["DetailTopArea"].ActualHeight;

        Grow(b);
        Assert.True(view["DetailTopArea"].ActualHeight > header + 10, "The header does not grow.");
        AssertSame(before, Tops(view, Decisions));

        Shrink(b);
        Assert.Equal(header, view["DetailTopArea"].ActualHeight);
        AssertSame(before, Tops(view, Decisions));
    });

    // The page is opened with the tall header, so there is nothing above to scroll back to.
    [Fact]
    public void AHeaderThatShrinks_MovesNoDecisionCard_AndLeavesNoGapBehind() => WithPage(300, 754, (b, view) =>
    {
        Grow(b);
        ShowSpec(b);
        view[Decisions[0]].Focus();
        ScrollTo(view, 0);
        var before = Tops(view, Decisions);

        Shrink(b);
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
        // Its last line shows while it works, once it has said something.
        b.Chat(new AssistantText(S, "one"));
        ViewHost.Drain();
        var header = view["DetailTopArea"].ActualHeight;
        Stop(b);
        Assert.True(view["DetailTopArea"].ActualHeight > header + 10, "The banner does not grow.");
        AssertStart(view);

        b.Say("go on");
        ViewHost.Drain();
        Assert.Equal(header, view["DetailTopArea"].ActualHeight);
        AssertStart(view);

        Stop(b);
        b.Ask("q", Scope);
        ViewHost.Drain();
        AssertStart(view);
    });

    // The card that was picked is a line on another tab.
    [Theory]
    [InlineData(380, DetailTab.Spec, "sent")]
    [InlineData(380, DetailTab.Checks, "sent")]
    [InlineData(380, DetailTab.Spec, "undone")]
    [InlineData(380, DetailTab.Checks, "undone")]
    [InlineData(380, DetailTab.Spec, "withdrawn")]
    [InlineData(380, DetailTab.Checks, "withdrawn")]
    public void AnAnswerThatEndsWhileAnotherTabIsOpen_LeavesItsStart(int width, DetailTab tab, string end) => WithPage(width, 754, (b, view) =>
    {
        b.Ask("q", Long);
        ViewHost.Drain();
        b.Card.Cards[0].Options[1].IsSelected = true;
        ViewHost.Drain();
        b.Page.SelectedTab = tab;
        ViewHost.Drain();
        AssertStart(view);
        var header = view["DetailTopArea"].ActualHeight;

        switch (end)
        {
            case "sent":
                b.Pass(6);
                Assert.Single(b.Agents.Answers);
                ViewHost.Drain();
                Stop(b);
                break;
            case "undone":
                b.Page.WaitCard.Countdown!.UndoCommand.Execute(null);
                break;
            default:
                b.Withdraw("q");
                break;
        }

        ViewHost.Drain();
        Assert.True(Math.Abs(view["DetailTopArea"].ActualHeight - header) > 10, "The header does not change.");
        AssertStart(view);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThePlace_IsGivenBack_OnceTheFocusHasLeftTheCard(bool grows) => WithPage(300, 754, (b, view) =>
    {
        if (!grows)
        {
            Grow(b);
        }

        ShowSpec(b);
        view[Decisions[0]].Focus();
        ScrollTo(view, 0);
        var before = Tops(view, Decisions);
        (grows ? Grow : (Action<DecisionBench>)Shrink)(b);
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
            Grow(b);
        }

        ShowSpec(b);
        view[Decisions[0]].Focus();
        ScrollTo(view, 0);
        (grows ? Grow : (Action<DecisionBench>)Shrink)(b);
        ScrollTo(view, 300);
        var place = Tops(view, Decisions);
        view["DetailTab-Spec"].Focus();
        ViewHost.Drain();
        AssertSame(place, Tops(view, Decisions));
        Assert.Equal(new Thickness(24, 18, 24, 80), Content(view).Margin);
    });

    [Fact]
    public void TheManualCheckWithTheFocus_StaysWhereItIs() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var checks = new ChecksHarness("m1", "m2").Listed();
        var page = checks.Page();
        using var view = new ViewHost(new WorkspaceDetailView { DataContext = page }, 300, 754);
        AssertStaysWithTheFocus(view, "CheckPass-m2", () => page.RestartError = LongLabel);
    });

    private static void AssertStaysWithTheFocus(ViewHost view, string id, Action change)
    {
        view[id].Focus();
        ViewHost.Drain();
        var before = Tops(view, [id]);
        var header = view["DetailTopArea"].ActualHeight;
        change();
        ViewHost.Drain();
        Assert.True(Math.Abs(view["DetailTopArea"].ActualHeight - header) > 10, "The header does not change.");
        AssertSame(before, Tops(view, [id]));
    }

    [Fact]
    public void ATabThatIsPicked_ShowsItsStart_AfterThePlaceWasKept() => WithPage(300, 754, (b, view) =>
    {
        ShowSpec(b);
        view[Decisions[0]].Focus();
        ScrollTo(view, 0);
        Grow(b);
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

    [Fact]
    public void ThePage_ShowsItsStart_FromTheFirstCardToItsAnswer() => WithPage(300, 754, (b, view) =>
    {
        var header = view["DetailTopArea"].ActualHeight;
        b.Ask("q", Long);
        ViewHost.Drain();
        Assert.True(view["DetailTopArea"].ActualHeight > header + 10, "The card takes no room.");
        AssertStart(view);

        b.Card.Cards[0].Options[1].IsSelected = true;
        ViewHost.Drain();
        AssertStart(view);
        b.Pass(6);
        ViewHost.Drain();
        Assert.Single(b.Agents.Answers);
        AssertStart(view);
    });

    [Theory]
    [InlineData(300, 700)]
    [InlineData(900, 500)]
    [InlineData(500, 300)]
    public void AResizedWindow_ScrollsNothing(int width, int height) => WithPage(420, 754, (b, view) =>
    {
        b.Ask("q", Long);
        ViewHost.Drain();
        var header = view["DetailTopArea"].ActualHeight;
        (view.View.Width, view.View.Height) = (width, height);
        ViewHost.Drain();
        Assert.True(width == 300 || Math.Abs(view["DetailTopArea"].ActualHeight - header) > 10, "The header does not change.");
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
        var header = view["DetailTopArea"].ActualHeight;
        foreach (var id in new[] { "w2", "w1" })
        {
            b.Page.Open(id);
            ViewHost.Drain();
            Assert.Equal(0, Scroller(view).VerticalOffset);
            Assert.Equal(new Thickness(24, 18, 24, 80), Content(view).Margin);
        }

        Assert.Equal(header, view["DetailTopArea"].ActualHeight);
    });

    // The details of a workspace come after the page has opened.
    [Fact]
    public void TheDetailsThatArrive_ScrollNothing() => WithPage(300, 754, (b, view) =>
    {
        b.H.List(DetailHarness.Ws("w1"), DetailHarness.Ws("w2"), DetailHarness.Ws("w3"));
        b.Page.Open("w3");
        ViewHost.Drain();
        var header = view["DetailTopArea"].ActualHeight;

        b.H.Read("w3", DetailHarness.Req(open: Open), DetailHarness.Verify());
        ViewHost.Drain();

        Assert.True(Math.Abs(view["DetailTopArea"].ActualHeight - header) > 10, "The header does not change.");
        Assert.Equal(0, Scroller(view).VerticalOffset);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACardThatGoes_GivesTheFocusToTheTitleOfTheNext(bool isSentNow) => WithPage(1100, 900, (b, view) =>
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
        Assert.Equal("DetailWaitCardTitleText", ViewHost.Focused);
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
        Assert.Null(ViewHost.Focused);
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

    // The middle of the waiting card.
    private static ScrollViewer CardScroller(ViewHost view)
    {
        DependencyObject at = view[Options[0]];
        while (at is not ScrollViewer)
        {
            at = VisualTreeHelper.GetParent(at);
        }

        return (ScrollViewer)at;
    }

    private static void ScrollCardTo(ViewHost view, double offset)
    {
        CardScroller(view).ScrollToVerticalOffset(offset);
        ViewHost.Drain();
    }

    // A question that the agent took back, with an answer begun, is a line above what waits until it is closed: the header changes its height by itself.
    private static void Grow(DecisionBench b)
    {
        b.Ask("gone", Scope, Notice);
        b.Card.Cards[0].Options[1].IsSelected = true;
        b.Withdraw("gone");
        ViewHost.Drain();
    }

    private static void Shrink(DecisionBench b)
    {
        Assert.Single(b.Page.CancelledCards).DismissCommand.Execute(null);
        ViewHost.Drain();
    }

    private static void ScrollTo(ViewHost view, double offset)
    {
        Scroller(view).ScrollToVerticalOffset(offset);
        ViewHost.Drain();
    }

    private static double[] Tops(ViewHost view, string[] ids) =>
        [.. ids.Select(id => view[id].TransformToAncestor(view.View).Transform(default).Y)];

    private static void AssertSame(double[] expected, double[] actual) => Assert.Equal(expected, actual, (x, y) => Math.Abs(x - y) < 0.6);
}
