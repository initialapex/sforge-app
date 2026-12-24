using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DecisionBench;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.ViewModels;

/// <summary>A pick on a single question is sent after 5 seconds, which the developer can take back, hold or skip.</summary>
public sealed class QuestionCountdownTests : IDisposable
{
    private DecisionBench _b = new();

    public void Dispose() => _b.Dispose();

    private QuestionCardViewModel Pick(int option)
    {
        var card = _b.Card.Cards[0];
        card.Options[option].IsSelected = true;
        return card;
    }

    private void AssertSentOnce(string question, string answer)
    {
        var sent = Assert.Single(_b.Agents.Answers);
        Assert.Equal(new Dictionary<string, string> { [question] = answer }, sent.Answer.Answers);
    }

    // ---------- decision-card.countdown ----------

    [Fact]
    [Trait("AC", "decision-card.countdown")]
    public void APick_SaysWhatWillBeSent_AndIsSentOnceAfter5Seconds()
    {
        _b.Ask("q", Scope);
        Assert.Equal("點選項後 5 秒送出，期間可以復原。", _b.Card.SendHintText);

        Pick(1);

        Assert.Equal(("將送出：更新整份清單", "5 秒後送出"), (_b.Countdown.Text, _b.Countdown.RemainingText));
        _b.Pass(2);
        Assert.Equal("3 秒後送出", _b.Countdown.RemainingText);
        _b.Pass(2.9);
        Assert.Empty(_b.Agents.Answers);

        _b.Pass(0.2);
        AssertSentOnce("要更新哪些列？", "更新整份清單");
        _b.Pass(30);
        Assert.Single(_b.Agents.Answers);
    }

    [Fact]
    [Trait("AC", "decision-card.countdown")]
    public void Undo_SendsNothing_AndTheCardWaitsAgain()
    {
        _b.Ask("q", Scope);
        var card = Pick(1);

        _b.Countdown.UndoCommand.Execute(null);
        _b.Pass(30);

        Assert.Empty(_b.Agents.Answers);
        Assert.Null(_b.Card.Countdown);
        Assert.All(card.Options, o => Assert.False(o.IsSelected));
        Assert.Equal("等你決定", card.StateText);
    }

    [Fact]
    [Trait("AC", "decision-card.countdown")]
    public void AnotherPick_StartsTheSecondsAnew_AndOnlyItIsSent()
    {
        _b.Ask("q", Scope);
        Pick(0);
        _b.Pass(4);

        Pick(1);
        _b.Pass(4);
        Assert.Empty(_b.Agents.Answers);

        _b.Pass(1.1);
        AssertSentOnce("要更新哪些列？", "更新整份清單");
    }

    [Fact]
    [Trait("AC", "decision-card.countdown")]
    public void 其他_StopsTheCountdown_AndWaitsFor送出回答()
    {
        _b.Ask("q", Scope);
        var card = Pick(0);

        card.IsOtherSelected = true;
        card.OtherText = "只更新可見的列";
        _b.Pass(30);
        Assert.Null(_b.Card.Countdown);
        Assert.Empty(_b.Agents.Answers);
        Assert.True(_b.Card.ShowsSend);

        _b.Card.SendCommand.Execute(null);
        AssertSentOnce("要更新哪些列？", "只更新可見的列");
    }

    [Fact]
    [Trait("AC", "decision-card.countdown")]
    public void SendNow_SendsAtOnce_AndNotAgain()
    {
        _b.Ask("q", Scope);
        Pick(0);

        _b.Countdown.SendNowCommand.Execute(null);

        AssertSentOnce("要更新哪些列？", "只更新一列");
        _b.Pass(30);
        Assert.Single(_b.Agents.Answers);
    }

    // ---------- decision-card.countdown-pause ----------

    [Fact]
    [Trait("AC", "decision-card.countdown-pause")]
    public void ThePointerOnTheCountdown_HoldsIt_AndItGoesOnWithWhatWasLeft()
    {
        _b.Ask("q", Scope);
        Pick(0);
        _b.Pass(2);

        _b.Countdown.Hold(true);
        Assert.Equal("已暫停，移開後繼續 · 還剩 3 秒", _b.Countdown.RemainingText);
        Assert.True(_b.Countdown.IsHeld);
        _b.Pass(10);
        Assert.Empty(_b.Agents.Answers);

        _b.Countdown.Hold(false);
        _b.Pass(2.9);
        Assert.Empty(_b.Agents.Answers);
        _b.Pass(0.2);
        Assert.Single(_b.Agents.Answers);
    }

    [Fact]
    [Trait("AC", "decision-card.countdown-pause")]
    public void TwoPlacesThatHoldIt_MustBothLetGo()
    {
        _b.Ask("q", Scope);
        Pick(0);
        _b.Desk.Hold("q", "card", true);
        _b.Desk.Hold("q", "banner", true);

        _b.Desk.Hold("q", "card", false);
        _b.Pass(30);
        Assert.Empty(_b.Agents.Answers);

        _b.Desk.Hold("q", "banner", false);
        _b.Pass(5.1);
        Assert.Single(_b.Agents.Answers);
    }

    [Fact]
    [Trait("AC", "decision-card.countdown-pause")]
    public void ThePointerOnThePanelsCountdown_HoldsItOnBothSides()
    {
        _b.Ask("q", Scope);
        Pick(0);
        _b.Pass(2);

        _b.Web.Receive(new AskHoldMessage("q", true));
        _b.Pass(10);
        Assert.Empty(_b.Agents.Answers);
        Assert.True(_b.Countdown.IsHeld);
        Assert.Equal(3, _b.PanelEntry("q").Ask!.Countdown!.HeldSeconds);

        _b.Web.Receive(new AskHoldMessage("q", false));
        _b.Pass(3.1);
        Assert.Single(_b.Agents.Answers);
    }

    // ---------- decision-card.countdown-pr ----------

    [Fact]
    [Trait("AC", "decision-card.countdown-pr")]
    public void 已合併_CountsDown_AndCanBeTakenBack()
    {
        _b.Dispose();
        _b = new DecisionBench("pr");
        _b.Hub.Apply(new PermissionRequested(PrCardAsk(S, "pr1"), _b.H.Time.GetUtcNow()));

        Pick(0);
        Assert.Equal("將送出：已合併，結案", _b.Countdown.Text);
        _b.Countdown.UndoCommand.Execute(null);
        _b.Pass(30);
        Assert.Empty(_b.Agents.Answers);

        Pick(0);
        _b.Pass(5.1);
        AssertSentOnce(PrQuestion, "已合併，結案");
    }

    [Fact]
    [Trait("AC", "decision-card.countdown-pr")]
    public void TheMergeSeenDuringTheCountdown_IsAnsweredOnce()
    {
        _b.Dispose();
        _b = new DecisionBench("pr");
        using var answerer = new MergeAnswerer(_b.Hub, _b.Agents, run => run(), _b.Desk);
        _b.Hub.Apply(new PermissionRequested(PrCardAsk(S, "pr1"), _b.H.Time.GetUtcNow()));
        Pick(0);
        Assert.NotNull(_b.Countdown);
        _b.Pass(2);

        _b.Hub.Apply(new MergesChecked(["w1"], _b.H.Time.GetUtcNow()));
        _b.Pass(30);

        AssertSentOnce(PrQuestion, "已合併，結案");
    }

    [Fact]
    [Trait("AC", "decision-card.countdown-pr")]
    public void ALocalMerge_AsksForItsConfirmation_WithoutACountdown()
    {
        _b.Dispose();
        _b = new DecisionBench("pr");
        _b.Hub.Apply(new PermissionRequested(Card(S, "m1", "Merge", "Merge feat/w1 into develop now?", "合併", "先不要"), _b.H.Time.GetUtcNow()));

        Pick(0);
        Assert.True(_b.Card.IsConfirming);
        Assert.Null(_b.Card.Countdown);
        Assert.Equal(new QuestionPick([0]), Assert.Contains("m1", _b.Hub.State.QuestionDrafts).Picks[0]);
        _b.Pass(30);
        Assert.Empty(_b.Agents.Answers);

        _b.Card.ConfirmCommand.Execute(null);
        AssertSentOnce("Merge feat/w1 into develop now?", "合併");
    }

    // ---------- decision-card.countdown-ends ----------

    [Fact]
    [Trait("AC", "decision-card.countdown-ends")]
    public void AWithdrawnQuestion_StopsTheCountdown_AndKeepsThePick()
    {
        _b.Ask("q", Scope);
        Pick(1);

        _b.Withdraw("q");
        _b.Pass(30);

        Assert.Empty(_b.Agents.Answers);
        Assert.Empty(_b.Page.AgentCards);
        var kept = Assert.Single(_b.Page.CancelledCards);
        Assert.Equal([("要更新哪些列？", "更新整份清單")], kept.Answers.Select(a => (a.Question, a.Answer)));
    }

    [Fact]
    [Trait("AC", "decision-card.countdown-ends")]
    public void ClosingTheApp_SendsNothing()
    {
        _b.Ask("q", Scope);
        Pick(1);
        Assert.NotNull(_b.Countdown);

        _b.Desk.Dispose();
        _b.Pass(30);

        Assert.Empty(_b.Agents.Answers);
    }

    [Fact]
    [Trait("AC", "decision-card.countdown-ends")]
    public void ASendThatFails_KeepsThePick_AndSaysSo()
    {
        _b.Ask("q", Scope);
        var card = Pick(1);
        _b.Agents.Refuses = true;

        _b.Pass(5.1);

        Assert.Empty(_b.Agents.Answers);
        Assert.Null(_b.Card.Countdown);
        Assert.True(card.Options[1].IsSelected);
        Assert.NotNull(_b.Card.SendErrorText);
        Assert.True(_b.Card.ShowsSend);

        _b.Agents.Refuses = false;
        _b.Card.SendCommand.Execute(null);
        AssertSentOnce("要更新哪些列？", "更新整份清單");
    }
}
