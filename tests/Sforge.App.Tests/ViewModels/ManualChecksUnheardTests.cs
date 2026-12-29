using System.Text.Json;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>A lead that took the results and failed before it said anything (agent-dies decision), with what may happen around it.</summary>
public sealed class ManualChecksUnheardTests
{
    private readonly ChecksHarness _h = new("m1");

    private ManualChecksViewModel Told()
    {
        _h.Listed();
        var checks = _h.Shown();
        checks.Cards.Single().PassCommand.Execute(null);
        _h.WaitForTheUndo();
        Arrives();
        Assert.Equal(CheckHandoffState.Delivered, checks.HandoffState);
        return checks;
    }

    private void Arrives(string? text = null) => _h.H.Hub.Apply(new MessageSent(ChecksHarness.Lead, text ?? _h.Conversations.Sent[^1].Text, Now));

    private void Fails() => _h.H.Hub.Apply(new AgentSessionEnded(ChecksHarness.Lead, false, 1, "crash", Now));

    private void Opens() => _h.H.Hub.Apply(new AgentSessionOpened(ChecksHarness.Lead, ChecksHarness.Id, ChecksHarness.Id + "-lead", Now));

    private void Says(ChatEvent e) => _h.H.Hub.Apply(new ChatEventReceived(e, Now));

    private void AssertWaits(ManualChecksViewModel checks, int sent = 1)
    {
        Assert.Equal(CheckHandoffState.NotDelivered, checks.HandoffState);
        Assert.Equal(ChecksHarness.A, _h.Handoffs.Read(ChecksHarness.Worktree).Head);
        Assert.Equal(sent, _h.Conversations.Sent.Count);
    }

    [Fact]
    public void TheOpenPage_ShowsTheFailure_AndThenThatTheLeadDoesNotKnow()
    {
        Told();
        _h.Read(results: Result("m1", "PASS", "manual", "developer"));
        var page = _h.Page();
        var stage = _h.H.Stage(page);
        Assert.DoesNotContain("lead 還沒收到", stage.Text);

        Fails();
        Assert.Equal(BannerState.Failed, page.Banner!.State);
        _h.H.Hub.Apply(new AgentFailureDismissed(ChecksHarness.Lead, Now));
        Assert.Equal(BannerState.Waiting, page.Banner!.State);
        Assert.Contains("lead 還沒收到", stage.Text);
    }

    [Fact]
    public void AnotherMessageOfTheDeveloper_IsNoAnswerOfTheLead()
    {
        var checks = Told();
        Arrives("Are you there?");
        Fails();
        AssertWaits(checks);

        // The next claude answers that message only; the results still wait for the developer.
        Opens();
        Arrives("Are you there?");
        Says(new AssistantText(ChecksHarness.Lead, "Yes"));
        AssertWaits(checks);
    }

    [Fact]
    public void AToolCall_IsAnAnswer()
    {
        var checks = Told();
        Says(new ToolCalled(ChecksHarness.Lead, "t1", "Bash", JsonDocument.Parse("{}").RootElement));
        Fails();
        Assert.Equal(CheckHandoffState.Delivered, checks.HandoffState);
    }

    [Fact]
    public void TheDismissedFailure_LeavesTheHandoff()
    {
        var checks = Told();
        Fails();
        _h.H.Hub.Apply(new AgentFailureDismissed(ChecksHarness.Lead, Now));
        AssertWaits(checks);
    }

    [Fact]
    public void ToldTwice_TheLastMessageCounts_AndNothingIsSentByItself()
    {
        var checks = Told();
        Fails();
        for (var sent = 2; sent < 4; sent++)
        {
            Opens();
            checks.RetryHandoffCommand.Execute(null);
            Arrives();
            Assert.Equal(CheckHandoffState.Delivered, checks.HandoffState);
            Fails();
            AssertWaits(checks, sent);
        }

        Opens();
        checks.RetryHandoffCommand.Execute(null);
        Arrives();
        Says(new AssistantText(ChecksHarness.Lead, "Going on"));
        Fails();
        Assert.Equal(CheckHandoffState.Delivered, checks.HandoffState);
    }

    [Fact]
    public void WhileACaseIsJudgedAgain_TheHandoffIsKept_AndTheNewVerdictIsSentOnce()
    {
        var checks = Told();
        var card = checks.Cards.Single();
        card.RejudgeCommand.Execute(null);
        Fails();
        Assert.Equal(ChecksHarness.A, _h.Handoffs.Read(ChecksHarness.Worktree).Head);
        Assert.Single(_h.Conversations.Sent);

        card.CancelRejudgeCommand.Execute(null);
        AssertWaits(checks);

        _h.Conversations.SendGate = new TaskCompletionSource<bool>();
        card.RejudgeCommand.Execute(null);
        card.PassCommand.Execute(null);
        _h.WaitForTheUndo();
        Opens();
        Arrives();
        _h.Conversations.SendGate.SetResult(true);
        Assert.Equal(2, _h.Conversations.Sent.Count);
        Assert.Equal(CheckHandoffState.Delivered, checks.HandoffState);
    }

    [Fact]
    public void ACopiedSentence_DoesNotComeBack()
    {
        var checks = Told();
        Fails();
        _h.H.List(Ws(ChecksHarness.Id, "verify", AgentActivity.Waiting, Now) with { Sessions = new ListedSessions([new ListedSession("terminal-1", AgentActivity.Waiting, Now)]) });
        Assert.Equal(CheckHandoffState.Terminal, checks.HandoffState);

        checks.CopyHandoffCommand.Execute(null);
        Opens();
        Fails();
        Assert.Equal(CheckHandoff.None, _h.Handoffs.Read(ChecksHarness.Worktree));
        Assert.Equal(CheckHandoffState.Terminal, checks.HandoffState);
    }

    [Fact]
    public void ALeadOfARepositoryTheDeveloperLeft_IsFollowedToo()
    {
        _h.H.Hub.Apply(new RepositoryOpened(@"C:\one", Now));
        var checks = Told();
        _h.H.Hub.Apply(new GroupOpened([@"C:\one", @"C:\two"], Now));
        _h.H.Hub.Apply(new RepositoryOpened(@"C:\two", Now));

        // The same id in the other repository is another workspace.
        var other = Guid.NewGuid();
        _h.H.Hub.Apply(new AgentSessionOpened(other, ChecksHarness.Id, "other-lead", Now));
        _h.H.Hub.Apply(new MessageSent(other, _h.Conversations.Sent[^1].Text, Now));
        _h.H.Hub.Apply(new AgentSessionEnded(other, false, 1, "crash", Now));
        Assert.Equal(CheckHandoff.None, _h.Handoffs.Read(ChecksHarness.Worktree));

        Fails();
        AssertWaits(checks);
    }

    [Fact]
    public void AnEndedWorkspace_GetsNoFileAgain()
    {
        Told();
        _h.H.List();
        Fails();
        Assert.Equal(CheckHandoff.None, _h.Handoffs.Read(ChecksHarness.Worktree));
    }
}
