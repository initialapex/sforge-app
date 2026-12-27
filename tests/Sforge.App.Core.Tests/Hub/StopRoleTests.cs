using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>Stopping a role of the meeting room, which claude tells nobody about (role-stop-lead, stopped-role-state).</summary>
public sealed class StopRoleTests
{
    private const string Ui = "7e5a0000-1111-2222-3333-444455556666";
    private const string Exe = "claude";

    private readonly FakeTimeProvider _time = new(Now);
    private readonly ForgeHub _hub = new(null);
    private readonly FakeSessionLauncher _launcher = new();
    private readonly FakeProcessRunner _runner = new();
    private readonly AgentSessions _sessions;
    private readonly AgentActions _actions;

    public StopRoleTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        List(AgentActivity.Running, Now.AddMinutes(-12));
        _sessions = new AgentSessions(_hub, _launcher.Create, new FakePermissionEvents(), _time);
        _sessions.Use(@"C:\tools\sforge.exe");
        _actions = new AgentActions(_hub, _sessions, new ClaudeRoleStopper(_runner, Exe), _sessions, new Localizer(AppLocale.TraditionalChinese), _time);
    }

    private void List(AgentActivity activity, DateTimeOffset updated) => _hub.Apply(new WorkspacesListed(
        [Ws("w1", "implement") with { Sessions = new ListedSessions([new ListedSession(Ui, activity, updated) { Role = "ui-ux" }]) }], _time.GetUtcNow()));

    private StageAgent Role => Assert.Single(AgentStage.Of(_hub.State, _hub.State.Workspaces.Single(), _time.GetUtcNow(), AgentStage.DefaultQuietAfter).Agents);

    private void ClaudeAnswers(int exitCode, string error = "") => _runner.On(r => r.FileName == Exe, FakeProcessRunner.Exited(exitCode, string.Empty, error));

    [Fact]
    [Trait("AC", "quiet.stop-role")]
    public async Task AStoppedRole_IsStoppedByClaude_AndTheAppsLeadHearsIt()
    {
        ClaudeAnswers(0);
        await _sessions.SendAsync("w1", "go");

        Assert.Null(await _actions.StopAsync("w1", Role));

        Assert.Equal(["stop", "7e5a0000"], Assert.Single(_runner.Requests, r => r.FileName == Exe).Arguments);
        var sent = Assert.Single(_launcher.Created).Sent;
        Assert.Equal(2, sent.Count);
        Assert.Contains("ui-ux", sent[1], StringComparison.Ordinal);
        Assert.Contains("停止", sent[1], StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "quiet.stop-role")]
    public async Task WithoutALeadOfTheApp_NobodyIsStartedToHearIt()
    {
        ClaudeAnswers(0);

        Assert.Null(await _actions.StopAsync("w1", Role));

        Assert.Single(_runner.Requests, r => r.FileName == Exe);
        Assert.Empty(_launcher.Created);
        Assert.False(Role.IsRunning);
    }

    [Fact]
    [Trait("AC", "quiet.stop-role")]
    public async Task ItStaysStopped_UntilItsStateIsWrittenAgain()
    {
        ClaudeAnswers(0);
        await _actions.StopAsync("w1", Role);
        Assert.Equal(StageAgentState.StoppedByDeveloper, Role.State);

        _time.Advance(TimeSpan.FromMinutes(1));
        List(AgentActivity.Running, Now.AddMinutes(-12));
        Assert.Equal(StageAgentState.StoppedByDeveloper, Role.State);

        List(AgentActivity.Running, _time.GetUtcNow());
        Assert.Equal(StageAgentState.Working, Role.State);
    }

    [Fact]
    [Trait("AC", "quiet.stop-role")]
    public async Task WhenClaudeCannotStopIt_TheReasonComesBack_AndTheLeadHearsNothing()
    {
        ClaudeAnswers(1, "No session matches 7e5a0000");
        await _sessions.SendAsync("w1", "go");

        var error = await _actions.StopAsync("w1", Role);

        Assert.Contains("No session matches 7e5a0000", error, StringComparison.Ordinal);
        Assert.Equal(["go"], Assert.Single(_launcher.Created).Sent);
        Assert.True(Role.IsRunning);
    }

    [Fact]
    [Trait("AC", "quiet.stop-role")]
    public async Task WithoutClaude_ThatIsTheReason()
    {
        // No rule of the runner: claude could not be started.
        Assert.False(string.IsNullOrWhiteSpace(await _actions.StopAsync("w1", Role)));
        Assert.True(Role.IsRunning);
    }
}
