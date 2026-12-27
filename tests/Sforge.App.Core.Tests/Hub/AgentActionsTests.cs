using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>What the developer does about a quiet subagent of the app's lead (quiet-agent).</summary>
public sealed class AgentActionsTests
{
    private const string Terminal = "8e5a0000-1111-2222-3333-444455556666";

    private readonly FakeTimeProvider _time = new(Now);
    private readonly ForgeHub _hub = new(null);
    private readonly FakeSessionLauncher _launcher = new();
    private readonly AgentSessions _sessions;
    private readonly AgentActions _actions;

    public AgentActionsTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        List();
        _sessions = new AgentSessions(_hub, _launcher.Create, new FakePermissionEvents(), _time);
        _sessions.Use(@"C:\tools\sforge.exe");
        _actions = new AgentActions(_hub, _sessions, new ClaudeRoleStopper(new FakeProcessRunner(), "claude"), _sessions, new Localizer(AppLocale.TraditionalChinese), _time);
    }

    private void List(params ListedSession[] sessions) =>
        _hub.Apply(new WorkspacesListed([Ws("w1", "implement") with { Sessions = new ListedSessions(sessions) }], _time.GetUtcNow()));

    private StageAgent Agent => Assert.Single(AgentStage.Of(_hub.State, _hub.State.Workspaces.Single(), _time.GetUtcNow(), AgentStage.DefaultQuietAfter).Agents);

    // The lead of the app started one background subagent and did nothing more for 12.9 minutes.
    private async Task<FakeClaudeSession> Start()
    {
        await _sessions.SendAsync("w1", "go");
        var claude = Assert.Single(_launcher.Created);
        new AgentTalk(claude.SessionId, e => _hub.Apply(new ChatEventReceived(e, _time.GetUtcNow())), _time.GetUtcNow)
            .Start("a", "sforge:implementer", "匯出設定", background: true);
        _time.Advance(TimeSpan.FromMinutes(12.9));
        return claude;
    }

    [Fact]
    public async Task TheLeadIsAsked_WithTheNameTheTaskAndTheMinutes()
    {
        var claude = await Start();

        Assert.Null(await _actions.AskLeadAsync("w1", Agent));

        Assert.Equal("implementer「匯出設定」12 分鐘沒有新動作，請看一下它的狀況，需要時停掉重做。", claude.Sent[^1]);
    }

    [Fact]
    public async Task AStoppedSubagent_IsStoppedByTheDeveloper()
    {
        var claude = await Start();

        Assert.Null(await _actions.StopAsync("w1", Agent));

        Assert.Equal("task-a", Assert.Single(claude.StoppedTasks));
        Assert.Equal(StageAgentState.StoppedByDeveloper, Agent.State);
        Assert.Equal(["go"], claude.Sent);
    }

    [Fact]
    public async Task WhenClaudeRefuses_TheReasonComesBack_AndItStillRuns()
    {
        (await Start()).StopTaskError = "No task found";

        Assert.Contains("No task found", await _actions.StopAsync("w1", Agent), StringComparison.Ordinal);

        Assert.Equal(StageAgentState.Quiet, Agent.State);
    }

    [Fact]
    public async Task WithoutALeadOfTheApp_NothingIsSentAndNobodyIsStarted()
    {
        List(new ListedSession(Terminal, AgentActivity.Running, Now) { Role = "lead" });

        Assert.False(string.IsNullOrWhiteSpace(await _actions.AskLeadAsync("w1", Agent)));
        Assert.False(string.IsNullOrWhiteSpace(await _actions.StopAsync("w1", Agent)));

        Assert.Empty(_launcher.Created);
    }
}
