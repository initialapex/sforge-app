using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>
/// Whose state a workspace shows when the app's agent and a terminal's can both be there (both-agents), and what the
/// app's own claude left behind in the list (who-wrote-the-list).
/// </summary>
public sealed class WorkspaceStatusTests
{
    private static readonly DateTimeOffset Later = Now.AddMinutes(5);

    private readonly ForgeHub _hub = new(null);

    public WorkspaceStatusTests() => _hub.Apply(new RepositoryOpened(Repo, Now));

    private WorkspaceStatus Status => WorkspaceStatus.Of(_hub.State, _hub.State.Workspaces[0]);

    private bool Warns => WorkspaceSessions.IsTerminalAgentActive(_hub.State, "a");

    private void List(AgentActivity activity, DateTimeOffset? updated)
    {
        var workspace = Ws("a", activity: activity, updated: updated);
        _hub.Apply(new WorkspacesListed([workspace], Now));
        _hub.Apply(new DetailsRead("a", Req([]), Verify(), Now));
    }

    private void StartTurn()
    {
        _hub.Apply(new AgentSessionOpened(S1, "a", "a-lead", Now));
        _hub.Apply(new MessageSent(S1, "go", Now));
    }

    private void EndTurn(DateTimeOffset at, bool interrupted = false) =>
        _hub.Apply(new ChatEventReceived(new TurnCompleted(S1, "success", false, "ok", 0.1m, 0.1m) { Interrupted = interrupted }, at));

    private static IEnumerable<string?> TerminalWaits(HubState state) =>
        InboxBuilder.Build(state).Sections.SelectMany(s => s.Items).OfType<TerminalWaitItem>().Select(i => i.WorkspaceId);

    [Theory]
    [InlineData(AgentActivity.Running, SessionActivity.Working)]
    [InlineData(AgentActivity.Waiting, SessionActivity.Waiting)]
    [InlineData(AgentActivity.Idle, SessionActivity.Idle)]
    [Trait("AC", "agent-state.both-agents")]
    public void WithoutAnAppSession_TheListSpeaksForTheTerminal(AgentActivity listed, SessionActivity expected)
    {
        List(listed, Now);

        Assert.Equal(new WorkspaceStatus(expected, true, Now), Status);
    }

    [Fact]
    [Trait("AC", "agent-state.both-agents")]
    public void NoAgentEverRan_IsIdle_AndNobodys()
    {
        List(AgentActivity.Idle, null);

        Assert.Equal(new WorkspaceStatus(SessionActivity.Idle, false, null), Status);
    }

    [Fact]
    [Trait("AC", "agent-state.both-agents")]
    public void AppAgentAtWork_WaitingOrFailed_ComesBeforeANewerTerminal()
    {
        List(AgentActivity.Waiting, Later);
        StartTurn();
        Assert.Equal(new WorkspaceStatus(SessionActivity.Working, false, Now), Status);

        _hub.Apply(new PermissionRequested(Ask(S1, "p", "git push", PermissionRisk.Normal), Now));
        List(AgentActivity.Running, Later);
        Assert.Equal(new WorkspaceStatus(SessionActivity.Waiting, false, Now), Status);

        _hub.Apply(new AgentSessionEnded(S1, false, 1, "boom", Now.AddMinutes(1)));
        Assert.Equal(new WorkspaceStatus(SessionActivity.Failed, false, Now.AddMinutes(1)), Status);
    }

    [Theory]
    [InlineData(AgentActivity.Running, SessionActivity.Working)]
    [InlineData(AgentActivity.Waiting, SessionActivity.Waiting)]
    [Trait("AC", "agent-state.both-agents")]
    public void IdleAppAgent_DoesNotHideANewerTerminal_AndTheComposerWarns(AgentActivity listed, SessionActivity expected)
    {
        List(AgentActivity.Idle, null);
        StartTurn();
        EndTurn(Now.AddMinutes(1));
        Assert.False(Warns);

        List(listed, Later);

        Assert.Equal(new WorkspaceStatus(expected, true, Later), Status);
        Assert.True(Warns);
    }

    [Fact]
    [Trait("AC", "agent-state.both-agents")]
    public void TerminalWaitingBesideAnIdleAppAgent_IsInTheInbox()
    {
        List(AgentActivity.Idle, null);
        StartTurn();
        List(AgentActivity.Waiting, Later);
        Assert.Empty(TerminalWaits(_hub.State));

        EndTurn(Now.AddMinutes(1));

        Assert.Equal(["a"], TerminalWaits(_hub.State));
    }

    // Neither an interrupt nor the end of claude runs its Stop hook: the list says running since the turn's start.
    [Fact]
    [Trait("AC", "agent-state.leftover")]
    public void InterruptedTurn_IsIdle_WhileTheListStillSaysRunning()
    {
        StartTurn();
        List(AgentActivity.Running, Now.AddSeconds(1));

        EndTurn(Now.AddMinutes(1), interrupted: true);

        Assert.Equal(new WorkspaceStatus(SessionActivity.Idle, false, Now.AddMinutes(1)), Status);
        Assert.False(Warns);
    }

    [Fact]
    [Trait("AC", "agent-state.leftover")]
    public void InterruptedTurn_IsStillIdle_AfterAnAppRestart()
    {
        List(AgentActivity.Running, Now.AddSeconds(1));
        _hub.Apply(new SessionRestored(
            S1,
            "a",
            "a-lead",
            [
                new AgentSessionOpened(S1, "a", "a-lead", Now),
                new MessageSent(S1, "go", Now),
                new ChatEventReceived(new TurnCompleted(S1, "error_during_execution", true, null, 0.1m, 0.1m) { Interrupted = true }, Now.AddMinutes(1)),
                new AgentSessionEnded(S1, true, 0, null, Now.AddMinutes(2)),
            ],
            Now.AddMinutes(2)));

        Assert.Equal(new WorkspaceStatus(SessionActivity.Idle, false, Now.AddMinutes(2)), Status);
        Assert.Empty(TerminalWaits(_hub.State));
    }

    [Fact]
    [Trait("AC", "agent-state.leftover")]
    public void FailedClaudesLeftover_DoesNotWarn_AndANewerTerminalDoes()
    {
        StartTurn();
        List(AgentActivity.Running, Now.AddSeconds(1));
        _hub.Apply(new AgentSessionEnded(S1, false, 1, "boom", Now.AddMinutes(1)));
        Assert.Equal(SessionActivity.Failed, Status.Activity);
        Assert.False(Warns);

        List(AgentActivity.Running, Later);

        Assert.Equal(SessionActivity.Failed, Status.Activity);
        Assert.True(Warns);
    }
}
