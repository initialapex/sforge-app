using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The app's chat of workspace c works in workspace d, whose list names its session (visiting-agent-label).</summary>
public sealed class VisitingChatTests
{
    private const string Terminal = "9ea63db2-0000-0000-0000-000000000000";

    private readonly ForgeHub _hub = new(null);

    public VisitingChatTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new AgentSessionOpened(S1, "c", "chat-1", Now) { IsChat = true, WorkingDirectory = Repo });
        _hub.Apply(new MessageSent(S1, "go", Now));
    }

    private static DateTimeOffset At(int minutes) => Now.AddMinutes(minutes);

    private WorkspaceInfo Workspace(string id) => _hub.State.Workspaces.Single(w => w.Id == id);

    private WorkspaceStatus Status(string id) => WorkspaceStatus.Of(_hub.State, Workspace(id));

    private (SessionActivity Activity, bool IsTerminal, Guid? Visitor) Shown(string id) =>
        (Status(id).Activity, Status(id).IsTerminal, Status(id).VisitorId);

    private static WorkspaceInfo Listed(string id, params ListedSession[] sessions) =>
        Ws(id, activity: sessions.Select(s => s.Activity).DefaultIfEmpty(AgentActivity.Idle).Max(), updated: sessions.Max(s => s.UpdatedAt)) with
        {
            Sessions = new ListedSessions(sessions),
        };

    private void List(ListedSession[] c, ListedSession[] d) =>
        _hub.Apply(new WorkspacesListed([Listed("c", c), Listed("d", d)], Now));

    private static ListedSession Chat(AgentActivity activity, int minutes) => new(S1.ToString(), activity, At(minutes));

    private void EndTurn(int minutes) =>
        _hub.Apply(new ChatEventReceived(new TurnCompleted(S1, "success", false, "ok", 0.1m, 0.1m), At(minutes)));

    [Fact]
    [Trait("AC", "agent-state.visiting-chat")]
    public void AChatAtWorkHere_IsShownWorking_NotAsATerminals()
    {
        List([], [Chat(AgentActivity.Running, 1)]);

        Assert.Equal((SessionActivity.Working, false, S1), Shown("d"));
        Assert.Equal(S1, WorkspaceSessions.VisitorOf(_hub.State, Workspace("d"))?.SessionId);
        Assert.Equal(OtherAgent.AppChat, WorkspaceSessions.OtherAgentActiveIn(_hub.State, "d"));
    }

    [Fact]
    [Trait("AC", "agent-state.visiting-chat")]
    public void AChatThatAsksHere_IsShownWaiting_WithoutATerminalItemInTheInbox()
    {
        _hub.Apply(new PermissionRequested(Ask(S1, "p", "git push", PermissionRisk.Normal), At(2)));
        List([], [Chat(AgentActivity.Waiting, 2)]);
        _hub.Apply(new DetailsRead("d", Req([]), Verify(), Now));

        Assert.Equal((SessionActivity.Waiting, false, S1), Shown("d"));
        Assert.Empty(InboxBuilder.Build(_hub.State).Sections.SelectMany(s => s.Items).OfType<TerminalWaitItem>());
    }

    [Fact]
    [Trait("AC", "agent-state.visiting-chat")]
    public void AChatThatIsIdleHere_LeavesNoTerminalMark_AndNoWarning()
    {
        EndTurn(5);
        List([], [Chat(AgentActivity.Idle, 6)]);

        Assert.Equal((SessionActivity.Idle, false), (Status("d").Activity, Status("d").IsTerminal));
        Assert.Equal(S1, WorkspaceSessions.VisitorOf(_hub.State, Workspace("d"))?.SessionId);
        Assert.Equal(OtherAgent.None, WorkspaceSessions.OtherAgentActiveIn(_hub.State, "d"));
    }

    // The hooks write only where the chat is: the file it left behind here still says running.
    [Fact]
    [Trait("AC", "agent-state.visiting-chat")]
    public void AChatThatWentOnToAnotherWorkspace_IsNoLongerHere()
    {
        List([Chat(AgentActivity.Running, 3)], [Chat(AgentActivity.Running, 1)]);

        Assert.Equal((SessionActivity.Idle, false, null), Shown("d"));
        Assert.Null(WorkspaceSessions.VisitorOf(_hub.State, Workspace("d")));
        Assert.Equal((SessionActivity.Working, false, null), Shown("c"));
    }

    [Fact]
    [Trait("AC", "agent-state.visiting-chat")]
    public void ATerminalThatWaitsHere_ComesBeforeTheVisitingChat()
    {
        List([], [Chat(AgentActivity.Running, 2), new(Terminal, AgentActivity.Waiting, At(1))]);

        Assert.Equal((SessionActivity.Waiting, true, null), Shown("d"));
        Assert.Equal(OtherAgent.Terminal, WorkspaceSessions.OtherAgentActiveIn(_hub.State, "d"));
    }

    [Fact]
    [Trait("AC", "agent-state.real-terminal-kept")]
    public void ASessionTheAppDidNotStart_IsStillATerminals()
    {
        List([], [new(Terminal, AgentActivity.Running, At(1))]);

        Assert.Equal((SessionActivity.Working, true, null), Shown("d"));
        Assert.Null(WorkspaceSessions.VisitorOf(_hub.State, Workspace("d")));
        Assert.Equal(OtherAgent.Terminal, WorkspaceSessions.OtherAgentActiveIn(_hub.State, "d"));
    }

    [Fact]
    [Trait("AC", "agent-state.real-terminal-kept")]
    public void TheChatResumedInATerminalHere_IsStillATerminals()
    {
        EndTurn(5);
        _hub.Apply(new AgentSessionEnded(S1, true, 0, null, At(6)));
        List([], [Chat(AgentActivity.Running, 8)]);

        Assert.Equal((SessionActivity.Working, true, null), Shown("d"));
        Assert.Null(WorkspaceSessions.VisitorOf(_hub.State, Workspace("d")));
        Assert.Equal(OtherAgent.Terminal, WorkspaceSessions.OtherAgentActiveIn(_hub.State, "d"));
    }
}
