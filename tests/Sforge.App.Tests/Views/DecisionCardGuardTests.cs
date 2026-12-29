using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DecisionBench;

namespace Sforge.App.Tests.Views;

/// <summary>
/// Question cards and cancelled questions that came or moved by themselves take no press for half a second (shared-guards);
/// what the developer does is no arrival.
/// </summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class DecisionCardGuardTests
{
    private const string A = "DetailQuestionOption-q-0-0";
    private const string B = "DetailQuestionOption-q-0-1";
    private const string Hint = "DetailQuestionEarly-q";
    private const string HintText = "這張卡剛出現，剛才那一下沒有算。請再按一次。";

    private static void WithPage(Action<DecisionBench, ViewHost> test) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var bench = new DecisionBench();
        bench.Page.IsShown = true;
        using var host = new ViewHost(new WorkspaceDetailView { DataContext = bench.Page });
        test(bench, host);
    });

    // What ended is above the card.
    private static IEnumerable<object> Shown(WorkspaceDetailViewModel page) => page.WaitCard.Ended.Select(e => e.Card).Concat(page.WaitCard.Items);

    private static bool IsHeld(DecisionBench b, string requestId) =>
        Shown(b.Page).OfType<IArriving>().Single(c => IdOf(c) == requestId).Arrival.IsHolding;

    private static string IdOf(IArriving card) => card is AgentCardViewModel agent ? agent.RequestId : ((CancelledQuestionsViewModel)card).RequestId;

    private static void Arrive(DecisionBench b, string requestId, params AskedQuestion[] questions)
    {
        b.Ask(requestId, questions);
        ViewHost.Drain();
    }

    // The press as the input system routes it; true when the control never got it.
    private static bool IsStopped(FrameworkElement element)
    {
        var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseDownEvent };
        element.RaiseEvent(press);
        ViewHost.Drain();
        return press.Handled;
    }

    [Fact]
    public void AnOption_TakesNoClickOrEnter_ForHalfASecond() => WithPage((b, view) =>
    {
        Arrive(b, "q", Scope);
        view[A].Focus();
        b.Pass(0.4);

        Assert.True(IsStopped(view[A]));
        Assert.True(ViewHost.Press(Key.Enter));
        Assert.True(ViewHost.Press(Key.Space));
        Assert.True(ViewHost.Press(Key.Enter, ModifierKeys.Control));
        Assert.False(b.Card.Cards[0].IsAnswered);
        Assert.Equal(HintText, ((TextBlock)view[Hint]).Text);

        b.Pass(0.1);
        Assert.False(IsStopped(view[A]));
        ViewHost.Press(Key.Enter);
        Assert.Equal("只更新一列", b.Countdown.AnswerText);
        Assert.False(view.Shows(Hint));
    });

    [Fact]
    public void TheArrows_StillMoveTheFocus_OnACardThatHolds() => WithPage((b, view) =>
    {
        Arrive(b, "q", Scope);
        view[A].Focus();
        ViewHost.Press(Key.Down);
        Assert.Equal(B, ViewHost.Focused);
        Assert.False(view.Shows(Hint));
    });

    [Fact]
    public void AnAnswerThatIsReady_IsNotSentByAnEarlyKey() => WithPage((b, view) =>
    {
        Arrive(b, "p", Limit);
        Arrive(b, "q", Scope);
        b.Pass(1);
        b.Desk.Pick("q", 0, new QuestionPick([], "都不要"));

        // The card goes, and the one that was answered in the chat takes its place.
        b.Withdraw("p");
        ViewHost.Drain();
        view["DetailQuestionOtherText-q-0"].Focus();
        ViewHost.Press(Key.Space);
        Assert.False(view.Shows(Hint));
        ViewHost.Press(Key.Enter);
        ViewHost.Press(Key.Enter, ModifierKeys.Control);
        Assert.True(IsStopped(view["DetailQuestionSend-q"]));
        Assert.True(view.Shows(Hint));
        Assert.Empty(b.Agents.Answers);

        b.Pass(0.5);
        ViewHost.Press(Key.Enter);
        Assert.Single(b.Agents.Answers);
    });

    [Fact]
    public void AKeyHeldSinceBefore_PicksNothing_AlsoLater() => WithPage((b, view) =>
    {
        Arrive(b, "q", Scope);
        view[A].Focus();
        b.Pass(1);
        ViewHost.Press(Key.Enter, isRepeat: true);
        Assert.False(b.Card.Cards[0].IsAnswered);
    });

    [Fact]
    public void TheHint_MovesNothing() => WithPage((b, view) =>
    {
        Arrive(b, "q", Scope);
        double[] Places() =>
        [
            .. new[] { A, B, "DetailQuestionOther-q-0" }.Select(id => view[id].TransformToAncestor(view.View).Transform(new Point(0, 0)).Y),
            view["DetailQuestion-q"].ActualHeight,
        ];
        var before = Places();

        IsStopped(view[A]);
        Assert.True(view.Shows(Hint));
        Assert.Equal(before, Places(), (x, y) => Math.Abs(x - y) < 0.6);

        b.Pass(0.5);
        b.Card.Cards[0].Options[0].IsSelected = true;
        ViewHost.Drain();
        Assert.False(view.Shows(Hint));
        Assert.Equal(before, Places(), (x, y) => Math.Abs(x - y) < 0.6);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AfterAPick_EverythingOnTheCardWorksAtOnce(bool isPickedInThePanel) => WithPage((b, view) =>
    {
        Arrive(b, "q", Scope);
        Arrive(b, "r", Notice);
        b.Pass(1);

        Pick(0);
        Assert.False(IsHeld(b, "q"));
        Assert.False(IsStopped(view["DetailQuestionUndo-q"]));
        Assert.False(IsStopped(view["DetailQuestionSendNow-q"]));
        Assert.False(IsStopped(view[B]));
        Pick(1);
        Assert.False(IsStopped(view[A]));
        view[A].Focus();
        ViewHost.Press(Key.Escape);
        Assert.Empty(b.Hub.State.QuestionDrafts);
        Assert.False(IsStopped(view[A]));

        b.Desk.Pick("q", 0, new QuestionPick([], "x"));
        b.Desk.Pick("q", 0, new QuestionPick([], "xy"));
        ViewHost.Drain();
        Assert.False(IsHeld(b, "q"));

        void Pick(int option)
        {
            if (isPickedInThePanel)
            {
                b.Web.Receive(new Core.Bridge.AskPickMessage("q", 0, [option], null));
            }
            else
            {
                view[option == 0 ? A : B].Focus();
                ViewHost.Press(Key.Enter);
            }

            ViewHost.Drain();
        }
    });

    [Fact]
    public void ACardThatHolds_CountsDownAndSends_AndUndoWorksAtOnce() => WithPage((b, view) =>
    {
        Arrive(b, "p", Limit);
        Arrive(b, "q", Scope);
        b.Pass(1);
        b.Desk.Pick("q", 0, new QuestionPick([0]));
        b.Withdraw("p");
        ViewHost.Drain();
        Assert.True(IsHeld(b, "q"));

        Assert.True(IsStopped(view[B]));
        Assert.True(IsStopped(view["DetailQuestionSendNow-q"]));
        Assert.Equal(HintText, ((TextBlock)view[Hint]).Text);
        Assert.False(IsStopped(view["DetailQuestionUndo-q"]));
        b.Pass(0.2);
        ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(view["DetailQuestionUndo-q"]).GetPattern(PatternInterface.Invoke)).Invoke();
        ViewHost.Drain();
        Assert.Empty(b.Hub.State.QuestionDrafts);

        b.Pass(1);
        b.Desk.Pick("q", 0, new QuestionPick([1]));
        b.Pass(4.8);
        Arrive(b, "s", Notice);
        b.Pass(0.2);
        Assert.Equal("q", Assert.Single(b.Agents.Answers).RequestId);
    });

    [Fact]
    public void ACancelledCard_IsAnArrival_AndSoIsWhatIsBelowIt() => WithPage((b, view) =>
    {
        Arrive(b, "q", Scope);
        Arrive(b, "r", Limit);
        b.Pass(1);
        b.Desk.Pick("q", 0, new QuestionPick([0]));

        b.Withdraw("q");
        ViewHost.Drain();
        Assert.Equal([true, true], new[] { "q", "r" }.Select(id => IsHeld(b, id)));
        b.Page.WaitCard.Ended[0].IsExpanded = true;
        ViewHost.Drain();
        Assert.True(IsStopped(view["DetailQuestionDismiss-q"]));
        view["DetailQuestionDismiss-q"].Focus();
        Assert.True(ViewHost.Press(Key.Enter));
        Assert.Equal(HintText, ((TextBlock)view["DetailQuestionCancelledEarly-q"]).Text);

        b.Pass(0.5);
        Assert.False(IsStopped(view["DetailQuestionDismiss-q"]));
        Assert.False(IsStopped(view["DetailQuestionOption-r-0-0"]));

        // 關閉 moves the card below up.
        b.Page.CancelledCards[0].DismissCommand.Execute(null);
        ViewHost.Drain();
        Assert.True(IsHeld(b, "r"));
    });

    // The cancelled card stays first although the prompts that wait come first in the hub.
    [Fact]
    public void ANewCard_BelowACancelledOne_IsTheOnlyArrival() => WithPage((b, _) =>
    {
        Arrive(b, "q", Scope);
        b.Desk.Pick("q", 0, new QuestionPick([0]));
        b.Withdraw("q");
        b.Pass(1);

        Arrive(b, "r", Limit);

        Assert.Equal(["q", "r"], Shown(b.Page).OfType<IArriving>().Select(IdOf));
        Assert.Equal([false, true], new[] { "q", "r" }.Select(id => IsHeld(b, id)));
    });

    [Fact]
    public void ABackgroundThatComesLate_MovesTheOptions() => WithPage((b, _) =>
    {
        b.Say("go on");
        b.Chat(new TextDelta(S, "我看完了重新連線的流程，清單目前"));
        Arrive(b, "q", Scope);
        b.Pass(1);
        Assert.Null(b.Card.Cards[0].BackgroundText);

        b.Chat(new AssistantText(S, "我看完了重新連線的流程，清單目前沒有單列更新的方法。"));

        Assert.NotNull(b.Card.Cards[0].BackgroundText);
        Assert.True(IsHeld(b, "q"));
    });

    [Fact]
    public void CardsThatWaited_WhenTheDeveloperOpensTheWorkspace_AreNoArrivals() => WithPage((b, _) =>
    {
        b.Ask("q", Scope);
        b.Pass(1);
        b.Page.Open("w2");
        b.Page.Open("w1");
        Assert.False(IsHeld(b, "q"));

        // The details of this one are read only once it is open: the cards come with them.
        var h = new DetailHarness();
        h.List(DetailHarness.Ws("w1"));
        h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", DetailHarness.Now));
        h.Hub.Apply(new PermissionRequested(AskOf("q", Scope), DetailHarness.Now));
        var agents = new AnsweringAgents(h.Hub, h.Time);
        var page = new WorkspaceDetailViewModel(
            h.Hub, h.Details, h.Navigation, h.Folders, h.Terminal, b.Localizer, h.Time, null, null, null, h.Notifications, h.Motion, null, null, b.Links, null,
            agents, desk: new QuestionDesk(h.Hub, agents, h.Time, run => run()), clipboard: b.Clipboard);
        page.Open("w1");
        Assert.Empty(Shown(page));
        h.Read("w1", DetailHarness.Req(), DetailHarness.Verify());
        Assert.Equal([false], Shown(page).OfType<IArriving>().Select(c => c.Arrival.IsHolding));

        // What comes later is only counted.
        h.Hub.Apply(new PermissionRequested(AskOf("r", Limit), DetailHarness.Now));
        Assert.Equal([false], Shown(page).OfType<IArriving>().Select(c => c.Arrival.IsHolding));
    });
}
