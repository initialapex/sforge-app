using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DecisionBench;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What the screens do with a question beside the accepted cases: holds that nobody lets go, late texts, old messages.</summary>
public sealed class QuestionCardEdgeTests : IDisposable
{
    private const string Text = "The list loads again after each reconnect.";

    private readonly DecisionBench _b = new();

    public void Dispose() => _b.Dispose();

    private void AssertGoesOn()
    {
        _b.Pass(5.1);
        Assert.Single(_b.Agents.Answers);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LeavingThePage_WithThePointerOnTheCountdown_LetsItGoOn(bool toAnotherWorkspace)
    {
        _b.Ask("q", Scope);
        _b.Card.Cards[0].Options[0].IsSelected = true;
        _b.Countdown.Hold(true);
        _b.Page.WaitCard.Countdown!.Hold(true);

        if (toAnotherWorkspace)
        {
            _b.Page.Open("w2");
        }
        else
        {
            _b.Page.IsShown = false;
        }

        AssertGoesOn();
    }

    [Theory]
    [InlineData("collapse")]
    [InlineData("other")]
    [InlineData("reload")]
    public void ThePanelOutOfSight_HoldsNothing(string how)
    {
        _b.Ask("q", Scope);
        _b.Web.Receive(new AskPickMessage("q", 0, [0]));
        _b.Web.Receive(new AskHoldMessage("q", true));
        _b.Pass(10);
        Assert.Empty(_b.Agents.Answers);

        switch (how)
        {
            case "collapse":
                _b.Panel.IsExpanded = false;
                break;
            case "other":
                _b.Panel.Show("w2");
                break;
            default:
                _b.Panel.Attach(new FakeWebBridge());
                break;
        }

        AssertGoesOn();
    }

    [Fact]
    public void TheBanner_ShowsTheCountdown_AndTakesItBack()
    {
        _b.Ask("q", Scope);
        Assert.Null(_b.Page.WaitCard.Countdown);

        _b.Card.Cards[0].Options[1].IsSelected = true;
        var shown = _b.Page.WaitCard.Countdown!;
        Assert.Equal(("更新整份清單", "5 秒後送出", 1.0), (shown.AnswerText, shown.RemainingText, shown.Fraction));

        // The page is built again: the banner keeps the countdown that the view shows.
        _b.H.List(DetailHarness.Ws("w1", "implement"), DetailHarness.Ws("w2"));
        Assert.Same(shown, _b.Page.WaitCard.Countdown);

        shown.UndoCommand.Execute(null);
        Assert.False(shown.IsRunning);
        Assert.Null(_b.Page.WaitCard.Countdown);
        Assert.Empty(_b.Hub.State.QuestionDrafts);
    }

    [Fact]
    public void TheCard_SaysWhatHappens_WhileItCountsDown()
    {
        _b.Ask("q", Scope);

        _b.Card.Cards[0].Options[0].IsSelected = true;

        Assert.Equal(("將送出", null, false), (_b.Card.Cards[0].StateText, _b.Card.SendHintText, _b.Card.ShowsSend));
    }

    [Fact]
    public void ASecondPrompt_KeepsTheCountdownOfTheFirst()
    {
        _b.Ask("q1", Scope);
        _b.Card.Cards[0].Options[0].IsSelected = true;

        _b.Ask("q2", Limit);

        var cards = _b.Page.AgentCards.Cast<QuestionItemViewModel>().ToList();
        Assert.Equal(["q1", "q2"], cards.Select(c => c.RequestId));
        Assert.NotNull(cards[0].Countdown);
        Assert.Null(cards[1].Countdown);
        Assert.Equal("將送出：只更新一列", _b.Page.WaitCard.Countdown!.Text);
        AssertGoesOn();
        Assert.Equal("q2", _b.Card.RequestId);
    }

    [Fact]
    public void AMultiSelectQuestion_KeepsEveryPick_AndTakesThemBack()
    {
        _b.Ask("q", Scope with { MultiSelect = true });
        var card = _b.Card.Cards[0];

        card.Options[1].IsSelected = true;
        card.Options[0].IsSelected = true;
        card.IsOtherSelected = true;
        card.OtherText = "mine";
        Assert.Equal("只更新一列、更新整份清單、mine", card.AnswerText);

        card.Options[1].IsSelected = false;
        card.IsOtherSelected = false;
        Assert.Equal([new QuestionPick([0])], _b.Hub.State.QuestionDrafts["q"].Picks);
        Assert.Null(_b.Card.Countdown);
    }

    [Fact]
    public void ATextThatEndsAfterTheQuestion_IsItsBackground()
    {
        _b.Chat(new TextDelta(S, Text));
        _b.Ask("q", Scope);
        Assert.Null(_b.Card.Cards[0].BackgroundText);

        _b.Chat(new AssistantText(S, Text));

        Assert.Equal(Text, _b.Card.Cards[0].BackgroundText);
        Assert.Equal(Text, _b.PanelEntry("q").Ask!.Questions[0].Content!.Background);
    }

    [Fact]
    public void TheOldAnswerMessage_IsSentOnce_AlsoDuringACountdown()
    {
        _b.Ask("q", Scope);
        _b.Web.Receive(new AskPickMessage("q", 0, [0]));

        _b.Web.Receive(new AskAnswerMessage("q", [new AskPick(["更新整份清單"])]));
        _b.Pass(30);

        Assert.Equal(new Dictionary<string, string> { ["要更新哪些列？"] = "更新整份清單" }, Assert.Single(_b.Agents.Answers).Answer.Answers);
    }

    [Fact]
    public void ARefusedSend_IsSaidInThePanelToo()
    {
        _b.Agents.Refuses = true;
        _b.Ask("q", Scope);
        _b.Web.Receive(new AskPickMessage("q", 0, [0]));
        _b.Pass(5.1);

        var ask = _b.PanelEntry("q").Ask!;
        Assert.Equal(("無法送出：agent 沒有收到", null), (ask.SendErrorText, ask.Countdown));
        Assert.Equal([0], ask.Questions[0].Draft!.Options);
    }

    [Fact]
    public void TheLocalMergePickedInThePanel_OpensTheConfirmOnThePage()
    {
        _b.Ask("m", new AskedQuestion("Merge", "Merge feat/w1 into develop now?", new("合併"), new("先不要")));

        _b.Web.Receive(new AskPickMessage("m", 0, [0]));
        Assert.True(_b.Card.IsConfirming);

        _b.Card.ConfirmBackCommand.Execute(null);
        Assert.False(_b.Card.IsConfirming);
        Assert.Null(_b.PanelEntry("m").Ask!.Questions[0].Draft);
    }

    [Fact]
    public void ARestartedAgent_LeavesTheAnswersOfTheOneBefore()
    {
        _b.Ask("q", Limit, Notice);
        _b.Card.Cards[0].Options[1].IsSelected = true;

        _b.Hub.Apply(new AgentSessionEnded(S, Stopped: true, 0, null, _b.H.Time.GetUtcNow()));
        _b.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", _b.H.Time.GetUtcNow()));

        var kept = Assert.Single(_b.Page.CancelledCards);
        Assert.Equal(["DetailQuestionCancelledAnswer-q-0"], kept.Answers.Select(a => a.AutomationId));
        Assert.Equal("複製我的回答", kept.CopyLabel);
        kept.CopyCommand.Execute(null);
        Assert.Equal(("已複製", "等多久算逾時？\n30 秒"), (kept.CopyLabel, _b.Clipboard.Text));
    }
}
