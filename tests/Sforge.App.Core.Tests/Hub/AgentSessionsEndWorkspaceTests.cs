using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>
/// Before 放棄 the app stops its own claude of the workspace, which holds the worktree as its folder
/// (abandon-running-agent).
/// </summary>
public sealed class AgentSessionsEndWorkspaceTests
{
    private const string E = @"C:\tools\sforge.exe";

    private static readonly Guid A = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid B = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

    private readonly FakeTimeProvider _time = new(Now);
    private readonly ForgeHub _hub = new(null);
    private readonly FakeSessionLauncher _launcher = new();
    private readonly AgentSessions _sessions;

    public AgentSessionsEndWorkspaceTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new WorkspacesListed([Ws("w1"), Ws("w2")], Now));
        _sessions = new AgentSessions(_hub, _launcher.Create, new FakePermissionEvents(), _time);
    }

    private Task Start(string workspaceId, Guid sessionId) =>
        _sessions.StartAsync(workspaceId, ClaudeSessionSpec.New(sessionId, workspaceId + "-lead", Ws(workspaceId).Path, E));

    [Fact]
    [Trait("AC", "agent-sessions.end-workspace")]
    public async Task RunningSession_IsStopped_OtherWorkspacesKeepTheirs()
    {
        await Start("w1", A);
        await Start("w2", B);

        await _sessions.EndWorkspaceSessionAsync("w1");

        Assert.Equal(1, _launcher.Created.Single(s => s.SessionId == A).Stops);
        Assert.Equal(0, _launcher.Created.Single(s => s.SessionId == B).Stops);
    }

    [Fact]
    [Trait("AC", "agent-sessions.end-workspace")]
    public async Task NoSession_DoesNothing()
    {
        await Start("w1", A);

        await _sessions.EndWorkspaceSessionAsync("w2");

        Assert.Equal(0, _launcher.Created.Single().Stops);
    }

    [Fact]
    [Trait("AC", "agent-sessions.end-workspace")]
    public async Task EndedSession_IsNotStoppedAgain()
    {
        await Start("w1", A);
        _launcher.Created[0].Raise(new SessionEnded(A, false, 0, string.Empty));

        await _sessions.EndWorkspaceSessionAsync("w1");

        Assert.Equal(0, _launcher.Created[0].Stops);
    }
}
