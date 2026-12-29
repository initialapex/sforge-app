using Sforge.App.Core.Chat;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What the lead hears once every manual case is judged, and what the developer sees when it does not.</summary>
public sealed class ManualChecksHandoffTests
{
    private readonly ChecksHarness _h = new("m1", "m2");

    private void Pass(ManualCheckCardViewModel card)
    {
        card.PassCommand.Execute(null);
        _h.WaitForTheUndo();
    }

    private static void Fail(ManualCheckCardViewModel card, string seen)
    {
        card.FailCommand.Execute(null);
        card.Seen = seen;
        card.SendFailCommand.Execute(null);
    }

    private ManualChecksViewModel JudgeBoth()
    {
        var checks = _h.Shown();
        Pass(checks.Cards[0]);
        Fail(checks.Cards[1], "The text is cut");
        return checks;
    }

    [Fact]
    [Trait("AC", "manual-check.notify-lead")]
    public void TheLastVerdict_TellsTheLeadEveryResult()
    {
        _h.Listed();
        var checks = _h.Shown();
        Pass(checks.Cards[0]);

        Assert.Empty(_h.Conversations.Sent);
        Assert.Equal(CheckHandoffState.Open, checks.HandoffState);
        Assert.Contains("還有 1 項", checks.HandoffText);

        Fail(checks.Cards[1], "The text is cut");
        var (workspace, text) = Assert.Single(_h.Conversations.Sent);
        Assert.Equal(ChecksHarness.Id, workspace);
        Assert.Contains("m1", text);
        Assert.Contains("PASS", text);
        Assert.Contains("m2", text);
        Assert.Contains("FAIL", text);
        Assert.Contains("The text is cut", text);
        Assert.Contains(ChecksHarness.A[..7], text);
        Assert.Equal(CheckHandoffState.Delivered, checks.HandoffState);
        Assert.Contains("已通知 lead", checks.HandoffText);
        Assert.Equal(CheckHandoff.None, _h.Handoffs.Read(ChecksHarness.Worktree));
    }

    [Fact]
    [Trait("AC", "manual-check.notify-failed")]
    public void AMessageThatIsNotSent_CanBeSentAgain_WithoutAnotherRecord()
    {
        _h.Listed();
        _h.Conversations.Result = false;
        var checks = JudgeBoth();

        Assert.Equal(CheckHandoffState.NotDelivered, checks.HandoffState);
        Assert.Contains("已記錄", checks.HandoffText);
        Assert.Contains("沒有收到", checks.HandoffText);
        Assert.Equal(ChecksHarness.A, _h.Handoffs.Read(ChecksHarness.Worktree).Head);

        _h.Conversations.Result = true;
        checks.RetryHandoffCommand.Execute(null);
        Assert.Equal(CheckHandoffState.Delivered, checks.HandoffState);
        Assert.Equal(2, _h.Recorder.Calls.Count);
        Assert.Equal(CheckHandoff.None, _h.Handoffs.Read(ChecksHarness.Worktree));
    }

    [Fact]
    [Trait("AC", "manual-check.no-session")]
    public void WithoutALead_NothingStartsByItself()
    {
        _h.Listed(lead: false);
        var checks = JudgeBoth();

        Assert.Equal(2, _h.Recorder.Calls.Count);
        Assert.Empty(_h.Conversations.Sent);
        Assert.Equal(CheckHandoffState.NoSession, checks.HandoffState);

        checks.StartAgentCommand.Execute(null);
        Assert.Contains("The text is cut", Assert.Single(_h.Conversations.Sent).Text);
        Assert.Equal(CheckHandoffState.Delivered, checks.HandoffState);
    }

    [Fact]
    [Trait("AC", "manual-check.terminal-lead")]
    public void ALeadInATerminal_GetsASentenceToCopy_AndNoSecondAgent()
    {
        _h.Listed(lead: false, terminal: AgentActivity.Waiting);
        var checks = JudgeBoth();

        Assert.Equal(2, _h.Recorder.Calls.Count);
        Assert.Equal(CheckHandoffState.Terminal, checks.HandoffState);
        Assert.Contains("終端機", checks.HandoffText);
        Assert.False(checks.StartAgentCommand.CanExecute(null));
        Assert.Equal(ChecksHarness.A, _h.Handoffs.Read(ChecksHarness.Worktree).Head);

        checks.CopyHandoffCommand.Execute(null);
        Assert.False(string.IsNullOrWhiteSpace(checks.HandoffMessage));
        Assert.Equal(checks.HandoffMessage, _h.Clipboard.Text);
        Assert.Equal(CheckHandoff.None, _h.Handoffs.Read(ChecksHarness.Worktree));
        Assert.Empty(_h.Conversations.Sent);
    }

    [Fact]
    [Trait("AC", "manual-check.idle-terminal-lead")]
    public void AnIdleLeadInATerminal_MayStillBeOpen_SoTheSentenceComesFirst()
    {
        _h.Listed(lead: false);
        _h.H.List(Ws(ChecksHarness.Id, "verify", AgentActivity.Idle, Now) with { Sessions = new ListedSessions([new ListedSession("terminal-1", AgentActivity.Idle, Now)]) });
        _h.Read();
        var checks = JudgeBoth();

        Assert.Equal(CheckHandoffState.TerminalIdle, checks.HandoffState);
        Assert.Contains("終端機", checks.HandoffText);
        Assert.Contains("可能還開著", checks.HandoffText);
        Assert.False(string.IsNullOrWhiteSpace(checks.HandoffMessage));
        Assert.True(checks.CopyHandoffCommand.CanExecute(null));
        Assert.Empty(_h.Conversations.Sent);

        Assert.Equal("終端機已關閉，改由 app 啟動", checks.StartAgentText);
        checks.StartAgentCommand.Execute(null);
        Assert.Contains("The text is cut", Assert.Single(_h.Conversations.Sent).Text);
    }

    [Fact]
    [Trait("AC", "manual-check.one-countdown")]
    public void PassingAnotherCase_WritesThePendingPassAtOnce()
    {
        _h.Listed();
        var checks = _h.Shown();
        checks.Cards[0].PassCommand.Execute(null);
        checks.Cards[1].PassCommand.Execute(null);

        Assert.Equal(("m1", CheckVerdict.Pass), (_h.Recorder.Calls.Single().CaseId, _h.Recorder.Calls.Single().Verdict));
        Assert.Equal(ManualCheckState.PassPending, checks.Cards[1].State);

        _h.WaitForTheUndo();
        Assert.Equal(["m1", "m2"], _h.Recorder.Calls.Select(c => c.CaseId));
    }

    [Fact]
    [Trait("AC", "manual-check.agent-dies")]
    public void ALeadThatDiesBeforeItAnswers_DidNotHearIt()
    {
        _h.Listed();
        var checks = JudgeBoth();
        _h.H.Hub.Apply(new MessageSent(ChecksHarness.Lead, _h.Conversations.Sent[^1].Text, Now));
        _h.H.Hub.Apply(new AgentSessionEnded(ChecksHarness.Lead, false, 1, "option needs a value", Now));

        Assert.Equal(CheckHandoffState.NotDelivered, checks.HandoffState);
        Assert.Contains("沒有收到", checks.HandoffText);
        Assert.Contains("option needs a value", checks.HandoffText);
        Assert.Equal(ChecksHarness.A, _h.Handoffs.Read(ChecksHarness.Worktree).Head);
        Assert.Single(_h.Conversations.Sent);

        _h.H.Hub.Apply(new AgentSessionOpened(ChecksHarness.Lead, ChecksHarness.Id, ChecksHarness.Id + "-lead", Now));
        checks.RetryHandoffCommand.Execute(null);
        Assert.Equal((2, 2), (_h.Conversations.Sent.Count, _h.Recorder.Calls.Count));
        Assert.Equal(CheckHandoffState.Delivered, checks.HandoffState);
        Assert.Equal(CheckHandoff.None, _h.Handoffs.Read(ChecksHarness.Worktree));
    }

    [Fact]
    [Trait("AC", "manual-check.agent-dies")]
    public void ALeadThatDiesWhileTheMessageIsSent_DidNotHearIt()
    {
        _h.Listed();
        _h.Conversations.SendGate = new TaskCompletionSource<bool>();
        var checks = JudgeBoth();
        Assert.Equal(CheckHandoffState.Sending, checks.HandoffState);

        _h.H.Hub.Apply(new AgentSessionEnded(ChecksHarness.Lead, false, 1, "option needs a value", Now));
        _h.H.Hub.Apply(new MessageSent(ChecksHarness.Lead, _h.Conversations.Sent[^1].Text, Now));
        _h.Conversations.SendGate.SetResult(true);

        Assert.Equal(CheckHandoffState.NotDelivered, checks.HandoffState);
        Assert.Equal(ChecksHarness.A, _h.Handoffs.Read(ChecksHarness.Worktree).Head);
    }

    [Fact]
    [Trait("AC", "manual-check.agent-dies")]
    public void ALeadThatAnsweredBeforeItDied_HeardIt()
    {
        _h.Listed();
        var checks = JudgeBoth();
        _h.H.Hub.Apply(new MessageSent(ChecksHarness.Lead, _h.Conversations.Sent[^1].Text, Now));
        _h.H.Hub.Apply(new ChatEventReceived(new AssistantText(ChecksHarness.Lead, "Going on"), Now));
        _h.H.Hub.Apply(new AgentSessionEnded(ChecksHarness.Lead, false, 1, "crash", Now));

        Assert.Equal(CheckHandoffState.Delivered, checks.HandoffState);
        Assert.Equal(CheckHandoff.None, _h.Handoffs.Read(ChecksHarness.Worktree));
    }

    [Fact]
    [Trait("AC", "manual-check.rejudge")]
    public void AJudgedCase_CanBeJudgedAgain_AndTheLeadHearsIt()
    {
        _h.Listed();
        var checks = _h.Shown();
        Pass(checks.Cards[0]);
        Pass(checks.Cards[1]);
        Assert.Single(_h.Conversations.Sent);

        var card = checks.Cards[0];
        card.RejudgeCommand.Execute(null);
        Assert.Equal(ManualCheckState.Rejudging, card.State);
        card.CancelRejudgeCommand.Execute(null);
        Assert.Equal(ManualCheckState.Passed, card.State);
        Assert.Equal(2, _h.Recorder.Calls.Count);

        card.RejudgeCommand.Execute(null);
        Fail(card, "It broke on the second try");
        Assert.Equal((ManualCheckState.Failed, "不通過"), (card.State, card.ResultText));
        Assert.Equal((3, CheckVerdict.Fail), (_h.Recorder.Calls.Count, _h.Recorder.Calls[^1].Verdict));
        Assert.Equal(2, _h.Conversations.Sent.Count);
        Assert.Contains("It broke on the second try", _h.Conversations.Sent[^1].Text);
    }

    [Fact]
    [Trait("AC", "manual-check.no-pass-all")]
    public void NoActionOfTheTab_JudgesACase()
    {
        _h.Listed();
        var checks = _h.Shown();

        foreach (var command in new System.Windows.Input.ICommand[] { checks.RetryHandoffCommand, checks.StartAgentCommand, checks.CopyHandoffCommand })
        {
            command.Execute(null);
        }

        _h.WaitForTheUndo();
        Assert.Empty(_h.Recorder.Calls);
        Assert.All(checks.Cards, c => Assert.Equal(ManualCheckState.Waiting, c.State));

        Pass(checks.Cards[0]);
        Assert.Equal("m1", Assert.Single(_h.Recorder.Calls).CaseId);
        Assert.Equal(ManualCheckState.Waiting, checks.Cards[1].State);
    }

    [Fact]
    [Trait("AC", "stage.go-targets")]
    public void TheButtonAbove_LeadsToTheFirstCheckThatIsOpen()
    {
        _h.Listed();
        var page = _h.Page();
        page.SelectTabCommand.Execute(DetailTab.Summary);
        List<string?> focused = [];
        page.FocusCheckRequested += (_, card) => focused.Add(card?.Id);

        _h.H.Stage(page).Go();

        Assert.Equal(DetailTab.Checks, page.SelectedTab);
        Assert.Equal(["m1"], focused);
    }

    [Fact]
    [Trait("AC", "manual-check.undelivered-waits")]
    [Trait("AC", "stage.go-targets")]
    [Trait("AC", "stage.says-what-waits")]
    public void TheBannerSaysThatTheLeadDoesNotKnow_AlsoAfterARestart_UntilItIsTold()
    {
        _h.Listed();
        _h.Conversations.Result = false;
        var left = JudgeBoth();
        CaseResults();
        var page = _h.Page();
        var stage = _h.H.Stage(page);

        Assert.Equal(BannerState.Waiting, page.Banner!.State);
        Assert.Contains("lead 還沒收到", stage.Text);
        page.SelectTabCommand.Execute(DetailTab.Summary);
        List<string?> focused = [];
        page.FocusCheckRequested += (_, card) => focused.Add(card?.Id);
        stage.Go();
        Assert.Equal(DetailTab.Checks, page.SelectedTab);
        Assert.Equal([null], focused);

        var restarted = _h.NewDesk().For(null, ChecksHarness.Id);
        restarted.Enter();
        Assert.Equal(CheckHandoffState.NotDelivered, restarted.HandoffState);

        _h.Conversations.Result = true;
        left.RetryHandoffCommand.Execute(null);
        CaseResults();
        Assert.DoesNotContain("lead 還沒收到", stage.Text);

        void CaseResults() => _h.Read(
            results: [Result("m1", "PASS", "manual", "developer"), Result("m2", "FAIL", "manual", "developer", note: "The text is cut")]);
    }
}
