using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Sforge.App.Core.Cli;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DecisionBench;

namespace Sforge.App.Tests.Views;

/// <summary>The keys, the pointer and the focus on the decision cards, the banner and the rows, and what a screen reader gets.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class DecisionCardInputTests
{
    private const string A = "DetailQuestionOption-q-0-0";
    private const string B = "DetailQuestionOption-q-0-1";
    private const string Other = "DetailQuestionOther-q-0";
    private const string OtherText = "DetailQuestionOtherText-q-0";
    private const string LongLabel = "保留使用者目前的捲動位置與選取，並在背景逐列比對每一台裝置的最後回應時間，只替換真正有變動的列（包含狀態、最後回應與韌體版本三個欄位）";

    private static void WithPage(Action<DecisionBench, ViewHost> test, params AskedQuestion[] questions) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var bench = new DecisionBench();
        bench.Page.IsShown = true;
        if (questions.Length > 0)
        {
            bench.Ask("q", questions);

            // Past the half second in which a card that has just come takes no press (DecisionCardGuardTests).
            bench.Pass(0.5);
        }

        using var host = new ViewHost(new WorkspaceDetailView { DataContext = bench.Page });
        test(bench, host);
    });

    [Fact]
    public void TheArrows_MoveTheFocus_AndPickNothing() => WithPage((b, view) =>
    {
        view[A].Focus();

        Assert.True(ViewHost.Press(Key.Down));
        Assert.Equal(B, ViewHost.Focused);
        ViewHost.Press(Key.Down);
        Assert.Equal(Other, ViewHost.Focused);
        ViewHost.Press(Key.Down);
        Assert.Equal(A, ViewHost.Focused);
        ViewHost.Press(Key.Up);
        Assert.Equal(Other, ViewHost.Focused);

        Assert.False(b.Card.Cards[0].IsAnswered);
        Assert.False(b.Card.Cards[0].IsOtherSelected);
    }, Scope);

    [Fact]
    public void Enter_Picks_AndEsc_TakesItBack_WithTheFocusOnTheOption() => WithPage((b, view) =>
    {
        view[B].Focus();

        ViewHost.Press(Key.Enter);
        Assert.Equal("更新整份清單", b.Countdown.AnswerText);
        ViewHost.Press(Key.Up);
        Assert.Equal(A, ViewHost.Focused);

        ViewHost.Press(Key.Escape);
        Assert.Null(b.Card.Countdown);
        Assert.False(b.Card.Cards[0].IsAnswered);
        Assert.Equal(B, ViewHost.Focused);
        b.Pass(6);
        Assert.Empty(b.Agents.Answers);
    }, Scope);

    [Fact]
    public void CtrlEnter_SendsNow_AndAHeldEnterPicksNothing() => WithPage((b, view) =>
    {
        view[A].Focus();
        ViewHost.Press(Key.Enter, isRepeat: true);
        Assert.Null(b.Card.Countdown);
        ViewHost.Press(Key.Enter, ModifierKeys.Control);
        Assert.Empty(b.Agents.Answers);

        ViewHost.Press(Key.Enter);
        ViewHost.Press(Key.Enter, ModifierKeys.Control);

        Assert.Equal("只更新一列", Assert.Single(b.Agents.Answers).Answer.Answers!["要更新哪些列？"]);
    }, Scope);

    [Fact]
    public void SeveralQuestions_AreSentWithCtrlEnter_OnceAllAreAnswered() => WithPage((b, view) =>
    {
        view[A].Focus();
        ViewHost.Press(Key.Enter);
        ViewHost.Press(Key.Enter, ModifierKeys.Control);
        Assert.Empty(b.Agents.Answers);

        view["DetailQuestionOption-q-1-1"].Focus();
        ViewHost.Press(Key.Enter);
        ViewHost.Press(Key.Enter, ModifierKeys.Control);
        Assert.Single(b.Agents.Answers);
    }, Scope, Limit);

    [Fact]
    public void ACheckBox_TogglesOnEnter() => WithPage((b, view) =>
    {
        view[A].Focus();
        ViewHost.Press(Key.Enter);
        Assert.True(b.Card.Cards[0].Options[0].IsSelected);
        ViewHost.Press(Key.Enter);
        Assert.False(b.Card.Cards[0].Options[0].IsSelected);
    }, Scope with { MultiSelect = true });

    [Fact]
    public void Other_TakesTheFocus_AndEnterInItSends() => WithPage((b, view) =>
    {
        view[Other].Focus();
        ViewHost.Press(Key.Enter);
        Assert.Equal(OtherText, ViewHost.Focused);
        ViewHost.Press(Key.Enter);
        Assert.Empty(b.Agents.Answers);

        ((TextBox)view[OtherText]).Text = "都不要";
        ViewHost.Press(Key.ImeProcessed);
        Assert.Empty(b.Agents.Answers);
        ViewHost.Press(Key.Enter);
        Assert.Equal("都不要", Assert.Single(b.Agents.Answers).Answer.Answers!["要更新哪些列？"]);
    }, Scope);

    // The picks are shared with the chat panel, where the developer may be typing.
    [Fact]
    public void Other_PickedOnAnotherScreen_LeavesTheFocus() => WithPage((b, view) =>
    {
        view["DetailTab-Spec"].Focus();
        var before = ViewHost.Focused;

        b.Desk.Pick("q", 0, new Core.Hub.QuestionPick([], "x"));
        ViewHost.Drain();

        Assert.True(view.Shows(OtherText));
        Assert.Equal(before, ViewHost.Focused);
    }, Scope);

    [Fact]
    public void EscOfTheMergeConfirm_StillClosesIt() => WithPage((b, view) =>
    {
        b.Ask("m", new AskedQuestion("Merge", "要合併嗎？", new("合併"), new("先不要")));
        b.Pass(0.5);
        ViewHost.Drain();
        view["DetailQuestionOption-m-0-0"].Focus();
        ViewHost.Press(Key.Enter);
        Assert.Equal("DetailQuestionConfirm-m", ViewHost.Focused);
        ViewHost.Press(Key.Enter, isRepeat: true);
        Assert.Empty(b.Agents.Answers);

        ViewHost.Press(Key.Escape);

        Assert.False(view.Shows("DetailQuestionConfirmPanel-m"));
        Assert.Equal("DetailQuestionOption-m-0-0", ViewHost.Focused);
        Assert.Empty(b.Agents.Answers);
    });

    [Fact]
    public void AnOpenEntry_HasTheSameKeys_ButSendsNothing() => WithPage((b, view) =>
    {
        b.H.Read("w1", DetailHarness.Req(open: [DetailHarness.Open("a", "Q?", ["CSV", "Excel"])]), null);
        b.Page.SelectedTab = DetailTab.Spec;
        ViewHost.Drain();
        view["InboxCardOption-w1-a-0"].Focus();

        ViewHost.Press(Key.Down);
        Assert.Equal("InboxCardOption-w1-a-1", ViewHost.Focused);
        Assert.Empty(b.Hub.State.Drafts);
        ViewHost.Press(Key.Enter);
        Assert.Equal(1, b.Hub.State.Drafts["w1"].Answers["a"].Option);
    });

    [Fact]
    public void ACard_DoesNotTakeTheFocus() => WithPage((b, view) =>
    {
        view["DetailTab-Spec"].Focus();
        b.Ask("q", Scope);
        ViewHost.Drain();
        Assert.True(view.Shows(A));
        Assert.Equal("DetailTab-Spec", ViewHost.Focused);
    });

    [Theory]
    [InlineData("DetailQuestionCountdown-q")]
    [InlineData("DetailBanner-box")]
    public void ThePointer_HoldsTheCountdown_UntilItLeavesOrTheElementGoes(string area) => WithPage((b, view) =>
    {
        b.Card.Cards[0].Options[0].IsSelected = true;
        ViewHost.Drain();
        var element = area == "DetailBanner-box" ? (FrameworkElement)view.View.FindName("BannerBox") : view[area];

        ViewHost.Point(element, true);
        Assert.True(b.Countdown.IsHeld);
        b.Pass(10);
        Assert.Empty(b.Agents.Answers);
        ViewHost.Point(element, false);
        Assert.False(b.Countdown.IsHeld);

        ViewHost.Point(element, true);
        Assert.True(b.Countdown.IsHeld);
        view.View.Visibility = Visibility.Collapsed;
        ViewHost.Drain();
        Assert.False(b.Countdown.IsHeld);
        b.Pass(6);
        Assert.Single(b.Agents.Answers);
    }, Scope);

    [Fact]
    public void AnElementThatIsUnloaded_LetsTheCountdownGo() => WithPage((b, view) =>
    {
        b.Card.Cards[0].Options[0].IsSelected = true;
        ViewHost.Drain();
        ViewHost.Point(view["DetailQuestionCountdown-q"], true);
        Assert.True(b.Countdown.IsHeld);

        ((ItemsControl)view.View.FindName("AgentCardList")).ItemsSource = null;
        ViewHost.Drain();

        Assert.False(b.Countdown.IsHeld);
    }, Scope);

    [Fact]
    public void TheFocusOnTheBar_HoldsTheCountdown_AndUndoReturnsIt() => WithPage((b, view) =>
    {
        b.Card.Cards[0].Options[0].IsSelected = true;
        ViewHost.Drain();
        var undo = (Button)view["DetailQuestionUndo-q"];
        undo.Focus();
        ViewHost.Drain();
        Assert.True(b.Countdown.IsHeld);

        Click(undo);

        Assert.False(b.Card.Cards[0].IsAnswered);
        Assert.Equal(A, ViewHost.Focused);
    }, Scope);

    [Fact]
    public void ASendThatFails_LeavesTheFocusOnTheOption() => WithPage((b, view) =>
    {
        b.Agents.Refuses = true;
        b.Card.Cards[0].Options[1].IsSelected = true;
        ViewHost.Drain();
        var now = (Button)view["DetailQuestionSendNow-q"];
        now.Focus();
        ViewHost.Drain();

        Click(now);

        Assert.True(view.Shows("DetailQuestionSendError-q"));
        Assert.Equal(B, ViewHost.Focused);
    }, Scope);

    [Fact]
    public void TheBannerUndo_TakesTheAnswerBack_AndTheOptionGetsTheFocus() => WithPage((b, view) =>
    {
        Assert.False(view.Shows("DetailBannerUndo"));
        b.Card.Cards[0].Options[1].IsSelected = true;
        ViewHost.Drain();
        Assert.Equal("5 秒後送出：更新整份清單", ((TextBlock)view["DetailBannerCountdown"]).Text);
        Assert.False(view.Shows("DetailBannerAction"));
        var undo = (Button)view["DetailBannerUndo"];
        undo.Focus();
        ViewHost.Drain();
        Assert.True(b.Countdown.IsHeld);

        Click(undo);

        Assert.False(b.Card.Cards[0].IsAnswered);
        Assert.Equal(B, ViewHost.Focused);
        Assert.False(view.Shows("DetailBannerUndo"));
        Assert.True(view.Shows("DetailBannerAction"));
    }, Scope);

    [Fact]
    public void TheBannerUndo_OnAnotherTab_LeavesTheFocusInTheBanner() => WithPage((b, view) =>
    {
        b.Card.Cards[0].Options[1].IsSelected = true;
        b.Page.SelectedTab = DetailTab.Spec;
        ViewHost.Drain();
        var undo = (Button)view["DetailBannerUndo"];
        undo.Focus();

        Click(undo);

        Assert.Equal("DetailBannerAction", ViewHost.Focused);
    }, Scope);

    // Every change of the hub derives the rows again: the button under the pointer has to stay the same one.
    [Fact]
    public void TheUndoOfARow_StaysUnderThePointer_WhenTheRowsAreBuiltAgain() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var b = new DecisionBench();
        var list = ListOf(b);
        b.Ask("q", Scope);
        using var view = new ViewHost(new WorkspacesView { DataContext = list }, 820);
        Assert.False(view.Shows("WorkspaceUndo-w1"));
        var row = view["WorkspaceRow-w1"];
        var height = row.ActualHeight;

        b.Desk.Pick("q", 0, new Core.Hub.QuestionPick([0]));
        ViewHost.Drain();
        var undo = (Button)view["WorkspaceUndo-w1"];
        Assert.Equal(height, row.ActualHeight);
        Assert.Equal("將送出：只更新一列 · 5 秒後送出", ((TextBlock)view["WorkspaceReason-w1"]).Text);
        ViewHost.Point(undo, true);
        Assert.True(b.Countdown.IsHeld);

        b.Say("something else");
        b.Ask("p", Notice);
        ViewHost.Drain();
        Assert.Same(undo, view["WorkspaceUndo-w1"]);
        Assert.True(b.Hub.State.QuestionDrafts["q"].Countdown!.IsHeld);
        b.Pass(10);

        Click(undo);
        Assert.Empty(b.Hub.State.QuestionDrafts);
        Assert.Empty(b.Agents.Answers);
        Assert.False(view.Shows("WorkspaceUndo-w1"));
    });

    [Fact]
    public void AListThatIsLeft_LetsTheCountdownGo() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var b = new DecisionBench();
        b.Ask("q", Scope);
        b.Desk.Pick("q", 0, new Core.Hub.QuestionPick([0]));
        using (var view = new ViewHost(new WorkspacesView { DataContext = ListOf(b) }))
        {
            ViewHost.Point(view["WorkspaceUndo-w1"], true);
            Assert.True(b.Countdown.IsHeld);
            view.View.Visibility = Visibility.Collapsed;
            ViewHost.Drain();
        }

        b.Pass(6);
        Assert.Single(b.Agents.Answers);
    });

    // Another element can show the same countdown before the one under the pointer goes.
    [Fact]
    public void AnElementThatTakesOver_KeepsTheHold() => WithPage((b, view) =>
    {
        b.Card.Cards[0].Options[0].IsSelected = true;
        ViewHost.Drain();
        var (old, next) = (new Border { Width = 9, Height = 9 }, new Border { Width = 9, Height = 9 });
        var panel = new StackPanel { Children = { old } };
        using var other = new ViewHost(panel, 99, 99);
        CountdownArea.SetCountdown(old, b.Countdown);
        CountdownArea.SetCountdown(next, b.Countdown);
        ViewHost.Point(old, true);

        panel.Children.Add(next);
        ViewHost.Point(next, true);
        panel.Children.Remove(old);
        ViewHost.Drain();
        Assert.True(b.Countdown.IsHeld);

        ViewHost.Point(next, false);
        Assert.False(b.Countdown.IsHeld);
    }, Scope);

    [Fact]
    public void APick_MovesNoOption() => WithPage((b, view) =>
    {
        double[] Tops() => [.. new[] { A, B, Other }.Select(id => view[id].TransformToAncestor(view.View).Transform(new Point(0, 0)).Y)];
        var before = Tops();
        var banner = view["DetailBanner"].ActualHeight;
        var card = view["DetailQuestion-q"].ActualHeight;

        b.Card.Cards[0].Options[0].IsSelected = true;
        ViewHost.Drain();

        Assert.True(view.Shows("DetailQuestionCountdown-q"));
        Assert.Equal(before, Tops());
        Assert.Equal(banner, view["DetailBanner"].ActualHeight);
        Assert.Equal(card, view["DetailQuestion-q"].ActualHeight, 1.0);
    }, Scope);

    // 380 is the page beside the chat panel in the smallest window (800), 660 in the default one (1280).
    [Theory]
    [InlineData(380, 754, 0)]
    [InlineData(380, 754, 1)]
    [InlineData(380, 1600, 0)]
    [InlineData(380, 454, 0)]
    [InlineData(660, 754, 0)]
    public void ALongAnswer_ShowsWholeInTheBanner_AndMovesNoOption(int width, int height, int option) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var b = new DecisionBench();
        b.Page.IsShown = true;
        b.Ask("q", Scope with { Options = [new(LongLabel), new("更新整份清單")] });
        using var view = new ViewHost(new WorkspaceDetailView { DataContext = b.Page }, width, height);
        double[] Tops() => [.. new[] { A, B, Other }.Select(id => view[id].TransformToAncestor(view.View).Transform(new Point(0, 0)).Y)];
        var before = Tops();
        var banner = view["DetailBanner"].ActualHeight;

        b.Card.Cards[0].Options[option].IsSelected = true;
        ViewHost.Drain();
        Assert.Equal(before, Tops(), (x, y) => Math.Abs(x - y) < 0.6);

        var text = (TextBlock)view["DetailBannerCountdown"];
        Assert.EndsWith(option == 0 ? LongLabel : "更新整份清單", text.Text, StringComparison.Ordinal);
        AssertWhole(text);
        var counting = view["DetailBanner"].ActualHeight;
        var undo = view["DetailBannerUndo"];
        var header = view["DetailHeader"];
        Assert.InRange(undo.TransformToAncestor(header).Transform(new Point(0, undo.ActualHeight)).Y, undo.ActualHeight, header.ActualHeight + 0.5);

        // Neither the seconds nor a hold change the height.
        foreach (var step in new Action[] { () => b.Pass(1), () => b.Pass(3), () => b.Page.Banner!.Countdown!.Hold(true) })
        {
            step();
            ViewHost.Drain();
            Assert.Equal(counting, view["DetailBanner"].ActualHeight);
            AssertWhole((TextBlock)view["DetailBannerCountdown"]);
            Assert.Equal(before, Tops(), (x, y) => Math.Abs(x - y) < 0.6);
        }

        b.Page.Banner!.Countdown!.UndoCommand.Execute(null);
        ViewHost.Drain();
        Assert.Equal(banner, view["DetailBanner"].ActualHeight);
        Assert.Equal(before, Tops(), (x, y) => Math.Abs(x - y) < 0.6);

        static void AssertWhole(TextBlock text)
        {
            Assert.Equal((TextWrapping.Wrap, TextTrimming.None), (text.TextWrapping, text.TextTrimming));
            Assert.Null(LayoutInformation.GetLayoutClip(text));
            var free = new TextBlock { Text = text.Text, FontSize = text.FontSize, FontWeight = text.FontWeight, FontFamily = text.FontFamily, TextWrapping = TextWrapping.Wrap };
            free.Measure(new Size(text.ActualWidth, double.PositiveInfinity));
            Assert.True(text.ActualHeight >= free.DesiredSize.Height - 0.5, "The answer is cut.");
        }
    });

    // The focus would scroll an option that is partly out of sight, under the pointer that presses it.
    [Fact]
    public void PressingAnOptionThatIsPartlyOutOfSight_DoesNotMoveIt() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var b = new DecisionBench();
        b.Page.IsShown = true;
        b.Ask("q", Scope with { Options = [new("只更新一列"), new(LongLabel)] });
        b.Pass(0.5);
        using var view = new ViewHost(new WorkspaceDetailView { DataContext = b.Page }, 380, 600);
        double Top() => view[B].TransformToAncestor(view.View).Transform(new Point(0, 0)).Y;
        var before = Top();
        Assert.InRange(before, 300, 599);
        Assert.True(before + view[B].ActualHeight > 600);

        view[B].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseDownEvent });
        view[B].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseDownEvent });
        ViewHost.Drain();

        Assert.Equal(B, ViewHost.Focused);
        Assert.Equal(before, Top());
    });

    [Fact]
    public void AnOption_SaysItsAdvice_AndItsProsAndCons() => WithPage((b, view) =>
    {
        var csv = UIElementAutomationPeer.CreatePeerForElement(view[A]);
        Assert.Equal("CSV, 建議", csv.GetName());
        Assert.Equal("優點: 快; 小\n缺點: 醜", csv.GetHelpText());
        var excel = UIElementAutomationPeer.CreatePeerForElement(view[B]);
        Assert.Equal("Excel", excel.GetName());
        Assert.Equal("好看但是慢", excel.GetHelpText());
    }, new AskedQuestion("格式", "哪一種？", new("CSV", "優點：快；小。缺點：醜。建議：夠用。"), new("Excel", "好看但是慢")));

    [Fact]
    public void ACancelledCard_KeepsItsPlace_AndItsAnswers() => WithPage((b, view) =>
    {
        b.Card.Cards[0].Options[0].IsSelected = true;
        b.Card.Cards[1].IsOtherSelected = true;
        b.Card.Cards[1].OtherText = "20 秒";
        b.Ask("r", Notice);

        b.Withdraw("q");
        ViewHost.Drain();

        Assert.Equal(["q", "r"], b.Page.ShownCards.Select(c => c is CancelledQuestionsViewModel gone ? gone.RequestId : ((AgentCardViewModel)c).RequestId));
        Assert.False(view.Shows("DetailQuestion-q"));
        var answer = Assert.IsType<TextBox>(view["DetailQuestionCancelledAnswer-q-1"]);
        Assert.Equal("20 秒", answer.Text);
        Assert.True(answer.IsReadOnly);
        Assert.Equal("等多久算逾時？", UIElementAutomationPeer.CreatePeerForElement(answer).GetName());

        Click((Button)view["DetailQuestionCopyAnswer-q"]);
        Assert.Contains("20 秒", b.Clipboard.Text, StringComparison.Ordinal);

        Assert.False(view.Shows("DetailQuestionCancelledOption-q-1-0"));
        ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(view["DetailQuestionCancelledDetails-q"]).GetPattern(PatternInterface.Toggle)).Toggle();
        Assert.True(view.Shows("DetailQuestionCancelledOption-q-1-0"));

        Click((Button)view["DetailQuestionDismiss-q"]);
        Assert.False(view.Shows("DetailQuestionCancelled-q"));
        Assert.True(view.Shows("DetailQuestion-r"));
    }, Scope, Limit);

    [Fact]
    public void TheOverviewOfTheQuestions_GoesToOne() => WithPage((_, view) =>
    {
        var row = (Button)view["DetailQuestionIndex-q-1"];
        Assert.Equal("逾時: 還沒回答", UIElementAutomationPeer.CreatePeerForElement(row).GetName());
        Click(row);

        Assert.Equal("DetailQuestionOption-q-1-0", ViewHost.Focused);
    }, Scope, Limit, Notice);

    [Fact]
    public void TheProsAndCons_StackInANarrowPage() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var b = new DecisionBench();
        b.Ask("q", new AskedQuestion("格式", "哪一種？", new("CSV", "優點：快。缺點：醜。"), new("Excel", "優點：好看。缺點：慢。")));
        foreach (var (width, isStacked) in new[] { (1100, false), (420, true) })
        {
            using var view = new ViewHost(new WorkspaceDetailView { DataContext = b.Page }, width);
            var (pros, cons) = (Place("Pros"), Place("Cons"));
            Assert.Equal(isStacked, cons.Y > pros.Y);
            Assert.Equal(!isStacked, cons.X > pros.X + 50);

            Point Place(string part) => view[$"DetailQuestionOption{part}-q-0-0"].TransformToAncestor(view.View).Transform(new Point(0, 0));
        }
    });

    private static WorkspacesViewModel ListOf(DecisionBench b) => new(
        b.Hub, new FakeWorkspaceSource(), b.Localizer, b.H.Time, null, null, null, null, null, b.Agents, null, desk: b.Desk);

    private static void Click(Button button)
    {
        ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.Invoke)).Invoke();
        ViewHost.Drain();
    }
}
