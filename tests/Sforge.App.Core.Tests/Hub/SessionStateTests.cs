using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>What the app says the workspace's agent is doing (session-state, queued-message).</summary>
public sealed class SessionStateTests
{
    private readonly ForgeHub _hub = new(null);

    private SessionActivity Activity => WorkspaceSessions.ActivityOf(_hub.State, "a");

    private void List(AgentActivity activity) => _hub.Apply(new WorkspacesListed([Ws("a", activity: activity, updated: Now)], Now));

    private void Open() => _hub.Apply(new AgentSessionOpened(S1, "a", "a-lead", Now));

    private void Init() => _hub.Apply(new ChatEventReceived(new SessionInitialized(S1, S1.ToString(), "haiku"), Now));

    private void Send(string text) => _hub.Apply(new MessageSent(S1, text, Now));

    private void EndTurn(bool interrupted = false) =>
        _hub.Apply(new ChatEventReceived(new TurnCompleted(S1, "success", false, "ok", 0.1m, 0.1m) { Interrupted = interrupted }, Now));

    [Fact]
    [Trait("AC", "transcript.state")]
    public void NoSession_IsNone_AndAStartedOne_IsIdle()
    {
        Assert.Equal(SessionActivity.None, Activity);

        Open();

        Assert.Equal(SessionActivity.Idle, Activity);
    }

    [Fact]
    [Trait("AC", "transcript.state")]
    public void Turn_WorksUntilItsResult_AndWaitsWhileAPromptIsOpen()
    {
        Open();
        Send("hi");
        Assert.Equal(SessionActivity.Working, Activity);

        _hub.Apply(new PermissionRequested(Ask(S1, "p", "git push", PermissionRisk.Normal), Now));
        Assert.Equal(SessionActivity.Waiting, Activity);

        _hub.Apply(new PermissionResolved("p", Now) { Answer = PermissionAnswer.AllowOnce });
        Assert.Equal(SessionActivity.Working, Activity);

        EndTurn();
        Assert.Equal(SessionActivity.Idle, Activity);
    }

    [Fact]
    [Trait("AC", "transcript.state")]
    public void TwoMessagesInOneTurn_OneResult_IsIdle()
    {
        Open();
        Send("one");
        Init();
        Send("two");

        EndTurn();

        Assert.Equal(SessionActivity.Idle, Activity);
    }

    [Fact]
    [Trait("AC", "transcript.state")]
    public void QueuedMessageAnsweredInItsOwnTurn_WorksAgainFromItsInit()
    {
        Open();
        Send("one");
        Init();
        Send("two");
        EndTurn();

        Init();
        Assert.Equal(SessionActivity.Working, Activity);

        EndTurn();
        Assert.Equal(SessionActivity.Idle, Activity);
    }

    [Fact]
    [Trait("AC", "transcript.state")]
    public void InterruptedTurn_IsIdle()
    {
        Open();
        Send("one");

        EndTurn(interrupted: true);

        Assert.Equal(SessionActivity.Idle, Activity);
    }

    [Fact]
    [Trait("AC", "transcript.state")]
    public void ClaudeThatEndedOnItsOwn_IsFailed_AndOneTheAppStopped_IsIdle()
    {
        Open();
        Send("one");
        _hub.Apply(new AgentSessionEnded(S1, false, 1, "boom", Now));
        Assert.Equal(SessionActivity.Failed, Activity);

        Open();
        Assert.Equal(SessionActivity.Idle, Activity);

        Send("two");
        _hub.Apply(new AgentSessionEnded(S1, true, 0, null, Now));
        Assert.Equal(SessionActivity.Idle, Activity);
    }

    [Fact]
    [Trait("AC", "transcript.state")]
    public void TheWorkspacesSession_IsTheLatestOne()
    {
        Open();
        _hub.Apply(new AgentSessionEnded(S1, false, 1, "boom", Now));
        _hub.Apply(new AgentSessionOpened(S2, "a", "a-lead", Now.AddMinutes(1)));

        Assert.Equal(S2, WorkspaceSessions.Find(_hub.State, "a")?.SessionId);
        Assert.Equal(SessionActivity.Idle, Activity);
        Assert.Null(WorkspaceSessions.Find(_hub.State, "b"));
    }

    [Theory]
    [InlineData(AgentActivity.Running, true)]
    [InlineData(AgentActivity.Waiting, true)]
    [InlineData(AgentActivity.Idle, false)]
    [Trait("AC", "chat.start")]
    public void TerminalAgent_IsActive_OnlyWhenTheListSaysSo_AndTheAppHasNoSession(AgentActivity activity, bool expected)
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        List(activity);
        Assert.Equal(expected, WorkspaceSessions.IsTerminalAgentActive(_hub.State, "a"));

        Open();

        Assert.False(WorkspaceSessions.IsTerminalAgentActive(_hub.State, "a"));
    }
}
