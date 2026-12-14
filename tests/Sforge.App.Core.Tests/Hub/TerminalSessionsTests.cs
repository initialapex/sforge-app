using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>Whose state a workspace shows when the list names its sessions (by-session, own-ids, both-active decisions).</summary>
public sealed class TerminalSessionsTests
{
    private const string Terminal = "9ea63db2-0000-0000-0000-000000000000";
    private const string Other = "3f4995be-0000-0000-0000-000000000000";

    // The id claude goes on under after /clear.
    private const string Cleared = "64be9750-0000-0000-0000-000000000000";

    private readonly ForgeHub _hub = new(null);

    public TerminalSessionsTests() => _hub.Apply(new RepositoryOpened(Repo, Now));

    private WorkspaceStatus Status => WorkspaceStatus.Of(_hub.State, _hub.State.Workspaces[0]);

    private bool Warns => WorkspaceSessions.IsTerminalAgentActive(_hub.State, "a");

    private IEnumerable<string?> TerminalWaits =>
        InboxBuilder.Build(_hub.State).Sections.SelectMany(s => s.Items).OfType<TerminalWaitItem>().Select(i => i.WorkspaceId);

    private static DateTimeOffset At(int minutes) => Now.AddMinutes(minutes);

    private static ListedSession Idle(string id, int minutes) => new(id, AgentActivity.Idle, At(minutes));

    private static ListedSession Running(string id, int minutes) => new(id, AgentActivity.Running, At(minutes));

    private static ListedSession Waiting(string id, int minutes) => new(id, AgentActivity.Waiting, At(minutes));

    // The workspace's own state and time are what the CLI merges: waiting, then running; the newest time of all.
    private void List(params ListedSession[] sessions)
    {
        var merged = sessions.Any(s => s.Activity == AgentActivity.Waiting) ? AgentActivity.Waiting
            : sessions.Any(s => s.Activity == AgentActivity.Running) ? AgentActivity.Running
            : AgentActivity.Idle;
        var workspace = Ws("a", activity: merged, updated: sessions.Max(s => s.UpdatedAt)) with { Sessions = new ListedSessions(sessions) };
        _hub.Apply(new WorkspacesListed([workspace], Now));
        _hub.Apply(new DetailsRead("a", Req([]), Verify(), Now));
    }

    private void StartTurn()
    {
        _hub.Apply(new AgentSessionOpened(S1, "a", "a-lead", Now));
        _hub.Apply(new MessageSent(S1, "go", Now));
    }

    private void EndTurn(int minutes) =>
        _hub.Apply(new ChatEventReceived(new TurnCompleted(S1, "success", false, "ok", 0.1m, 0.1m), At(minutes)));

    [Fact]
    [Trait("AC", "agent-state.terminal-sessions")]
    public void TerminalWaitingSinceBeforeTheAppsTurn_IsStillShown()
    {
        StartTurn();
        EndTurn(5);

        List(Idle(S1.ToString(), 5), Waiting(Terminal, 2));

        Assert.Equal(new WorkspaceStatus(SessionActivity.Waiting, true, At(2)), Status);
        Assert.Equal(["a"], TerminalWaits);
        Assert.True(Warns);
    }

    [Fact]
    [Trait("AC", "agent-state.terminal-sessions")]
    public void TerminalWorkingSinceBeforeTheAppsTurn_IsStillShown()
    {
        StartTurn();
        EndTurn(5);

        List(Idle(S1.ToString(), 5), Running(Terminal, 2));

        Assert.Equal(new WorkspaceStatus(SessionActivity.Working, true, At(2)), Status);
        Assert.Empty(TerminalWaits);
        Assert.True(Warns);
    }

    // The merged row says running with the time of the idle terminal's: only the sessions tell that the app's own is meant.
    [Fact]
    [Trait("AC", "agent-state.terminal-sessions")]
    public void TheAppsOwnLeftover_IsNotATerminalAtWork()
    {
        StartTurn();
        EndTurn(5);

        List(Idle(Terminal, 7), Running(S1.ToString(), 1));

        Assert.Equal(new WorkspaceStatus(SessionActivity.Idle, true, At(7)), Status);
        Assert.Empty(TerminalWaits);
        Assert.False(Warns);
    }

    [Fact]
    [Trait("AC", "agent-state.terminal-sessions")]
    public void SeveralTerminalSessions_WaitingComesFirst_WithItsOwnTime()
    {
        List(Idle(Other, 9), Running("a1b2c3d4-0000-0000-0000-000000000000", 8), Waiting(Terminal, 3));

        Assert.Equal(new WorkspaceStatus(SessionActivity.Waiting, true, At(3)), Status);
    }

    [Fact]
    [Trait("AC", "agent-state.terminal-sessions")]
    public void AllIdle_TheLastOneActiveIsShown()
    {
        StartTurn();
        EndTurn(5);

        List(Idle(Terminal, 7), Idle(S1.ToString(), 5));
        Assert.Equal(new WorkspaceStatus(SessionActivity.Idle, true, At(7)), Status);

        // The app's claude writes its idle after the last thing the app heard of it.
        List(Idle(S1.ToString(), 6), Idle(Terminal, 2));
        Assert.Equal(new WorkspaceStatus(SessionActivity.Idle, false, At(5)), Status);
    }

    [Fact]
    [Trait("AC", "agent-state.own-ids")]
    public void TheIdAfterClear_IsTheAppsOwn()
    {
        StartTurn();
        _hub.Apply(new ChatEventReceived(new SessionInitialized(S1, Cleared, "haiku"), At(1)));
        EndTurn(5);

        List(Idle(Terminal, 7), Running(Cleared, 2));

        Assert.Equal(new WorkspaceStatus(SessionActivity.Idle, true, At(7)), Status);
        Assert.False(Warns);

        List(Idle(Cleared, 8), Idle(Terminal, 2));

        Assert.Equal(new WorkspaceStatus(SessionActivity.Idle, false, At(5)), Status);
    }

    [Fact]
    [Trait("AC", "agent-state.own-ids")]
    public void TheIdAfterClear_IsStillTheAppsOwn_AfterARestart()
    {
        List(Idle(Terminal, 7), Running(Cleared, 2));
        _hub.Apply(new SessionRestored(
            S1,
            "a",
            "a-lead",
            [
                new AgentSessionOpened(S1, "a", "a-lead", Now),
                new MessageSent(S1, "/clear", Now),
                new ChatEventReceived(new SessionInitialized(S1, Cleared, "haiku"), At(1)),
                new ChatEventReceived(new TurnCompleted(S1, "success", false, "ok", 0.1m, 0.1m), At(5)),
                new AgentSessionEnded(S1, true, 0, null, At(6)),
            ],
            At(6)));

        Assert.Equal(new WorkspaceStatus(SessionActivity.Idle, true, At(7)), Status);

        List(Idle(Cleared, 8), Idle(Terminal, 2));

        Assert.Equal(new WorkspaceStatus(SessionActivity.Idle, false, At(6)), Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("AC", "agent-state.resumed-in-terminal")]
    public void TheAppsSessionResumedInATerminal_IsATerminals(bool stopped)
    {
        StartTurn();
        EndTurn(5);
        if (stopped)
        {
            _hub.Apply(new AgentSessionEnded(S1, true, 0, null, At(6)));
        }

        List(Idle(Other, 9), Running(S1.ToString(), 8));

        Assert.Equal(new WorkspaceStatus(SessionActivity.Working, true, At(8)), Status);
        Assert.True(Warns);
    }

    [Fact]
    [Trait("AC", "agent-state.both-active")]
    public void BothActive_ATerminalsWaitComesBeforeTheAppsWork_AndNothingElseDoes()
    {
        StartTurn();

        List(Waiting(Terminal, 2), Running(S1.ToString(), 1));
        Assert.Equal(new WorkspaceStatus(SessionActivity.Waiting, true, At(2)), Status);
        Assert.Equal(["a"], TerminalWaits);
        Assert.False(Warns);

        List(Running(Terminal, 2), Running(S1.ToString(), 1));
        Assert.Equal(new WorkspaceStatus(SessionActivity.Working, false, Now), Status);

        List(Waiting(Terminal, 2), Running(S1.ToString(), 1));
        _hub.Apply(new PermissionRequested(Ask(S1, "p", "git push", PermissionRisk.Normal), At(3)));
        Assert.Equal(new WorkspaceStatus(SessionActivity.Waiting, false, At(3)), Status);

        _hub.Apply(new AgentSessionEnded(S1, false, 1, "boom", At(4)));
        Assert.Equal(new WorkspaceStatus(SessionActivity.Failed, false, At(4)), Status);
    }
}
