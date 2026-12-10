using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>AgentSessions over a fake launcher and a fake broker (agent-sessions-service decision).</summary>
public sealed class AgentSessionsTests
{
    private const string Name = "20261211-x-lead";
    private const string W = @"C:\work\repo\.claude\worktrees\20261211-x";
    private const string E = @"C:\tools\sforge.exe";

    private static readonly Guid S = Guid.Parse("e350fa78-393d-48a7-9663-b1041e57eb25");

    private readonly FakeTimeProvider _time = new(Now);
    private readonly ForgeHub _hub = new(null);
    private readonly FakeSessionLauncher _launcher = new();
    private readonly FakePermissionEvents _broker = new();
    private readonly List<HubChange> _changes = [];
    private readonly AgentSessions _sessions;

    public AgentSessionsTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new WorkspacesListed([Ws("w1")], Now));
        _hub.Changed += (_, e) => _changes.AddRange(e.Changes);
        _sessions = new AgentSessions(_hub, _launcher.Create, _broker, _time);
    }

    [Fact]
    [Trait("AC", "inbox.agent-sessions")]
    public async Task Start_CreatesAndStartsTheSession_AndTheHubSeesItOpen()
    {
        var spec = ClaudeSessionSpec.New(S, Name, W, E);

        await _sessions.StartAsync("w1", spec);

        var created = Assert.Single(_launcher.Created);
        Assert.Same(spec, created.Spec);
        Assert.True(created.Started);
        var session = Assert.Single(_hub.State.Sessions);
        Assert.Equal((S, "w1", Name, AgentSessionState.Running), (session.SessionId, session.WorkspaceId, session.Name, session.State));
    }

    [Fact]
    [Trait("AC", "inbox.agent-sessions")]
    public async Task SessionEnded_TellsTheHub()
    {
        await _sessions.StartAsync("w1", ClaudeSessionSpec.New(S, Name, W, E));
        var created = _launcher.Created[0];

        created.Raise(new TurnCompleted(S, "success", false, "done", 0.12m, 0.12m));
        created.Raise(new SessionEnded(S, false, 1, "boom"));

        var session = Assert.Single(_hub.State.Sessions);
        Assert.Equal((AgentSessionState.Failed, (int?)1, "boom"), (session.State, session.ExitCode, session.StdErrTail));
    }

    [Fact]
    [Trait("AC", "inbox.agent-sessions")]
    public async Task Restart_ResumesWithTheSameNameFolderExe_AndTheLastTotal()
    {
        await _sessions.StartAsync("w1", ClaudeSessionSpec.New(S, Name, W, E));
        _launcher.Created[0].Raise(new TurnCompleted(S, "success", false, "done", 0.12m, 0.12m));
        _launcher.Created[0].Raise(new SessionEnded(S, false, 1, "boom"));

        await _sessions.RestartAsync(S);

        Assert.Equal(2, _launcher.Created.Count);
        var resumed = _launcher.Created[1];
        Assert.Equal(
            (S, Name, W, E, true, (decimal?)0.12m),
            (resumed.Spec.SessionId, resumed.Spec.Name, resumed.Spec.WorkingDirectory, resumed.Spec.SforgeExe, resumed.Spec.Resume, resumed.Spec.LastTotalCostUsd));
        Assert.True(resumed.Started);
        var session = Assert.Single(_hub.State.Sessions);
        Assert.Equal((S, "w1", Name, AgentSessionState.Running), (session.SessionId, session.WorkspaceId, session.Name, session.State));
    }

    [Fact]
    [Trait("AC", "inbox.agent-sessions")]
    public void BrokerPrompts_ReachTheHub_AskedThenWithdrawn()
    {
        var p1 = Ask(S, "p1", "git push origin develop", PermissionRisk.Risky);

        _broker.Ask(p1);
        Assert.Equal(["p1"], _hub.State.Permissions.Select(p => p.Ask.RequestId));
        _broker.Withdraw(new PermissionWithdrawn(S, "p1"));

        Assert.Empty(_hub.State.Permissions);
        Assert.Equal(["p1", "p1"], _changes.Select(c => c switch
        {
            PermissionAdded added => added.Permission.Ask.RequestId,
            PermissionRemoved removed => removed.Permission.Ask.RequestId,
            _ => "other",
        }));
        Assert.IsType<PermissionAdded>(_changes[0]);
        Assert.IsType<PermissionRemoved>(_changes[1]);
    }

    [Fact]
    [Trait("AC", "inbox.agent-sessions")]
    public void AnswerPermission_AnswersTheBroker_AndResolvesTheItem()
    {
        _broker.Ask(Ask(S, "p2", "git push --force", PermissionRisk.Risky));

        _sessions.AnswerPermission("p2", PermissionAnswer.Deny("use git status"));

        Assert.Equal([("p2", PermissionAnswer.Deny("use git status"))], _broker.Answers);
        Assert.Empty(_hub.State.Permissions);
    }
}
