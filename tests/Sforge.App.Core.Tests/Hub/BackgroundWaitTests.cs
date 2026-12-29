using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Chat;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>
/// A subagent or the lead that ended its turn to wait for its own background command, from claude's stream-json lines to
/// the state of the workspace. The lines are the ones claude 2.1.358 printed, trimmed.
/// </summary>
public sealed class BackgroundWaitTests : IAsyncLifetime
{
    private const string Agent = """{"task_id":"a1","run_id":"r1","task_type":"local_agent","subagent_type":"sforge:implementer","description":"Fix it","start_time":1798365892295,"accepts_messages":true,"wakes_on_message":true}""";
    private const string AgentShell = """{"task_id":"b1","run_id":"r2","task_type":"local_bash","description":"Run the tests","start_time":1798365893926,"parent_task_id":"a1"}""";
    private const string LeadShell = """{"task_id":"b2","run_id":"r3","task_type":"local_bash","description":"Build the app","start_time":1798366279715}""";

    private const string Init = """{"type":"system","subtype":"init","session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697","model":"claude-haiku-5-5"}""";
    private const string AgentStarted = """{"type":"system","subtype":"task_started","task_id":"a1","run_id":"r1","tool_use_id":"toolu_A","description":"Fix it","subagent_type":"sforge:implementer","is_backgrounded":true,"spawn_depth":1,"task_type":"local_agent"}""";
    private const string AgentShellStarted = """{"type":"system","subtype":"task_started","task_id":"b1","run_id":"r2","owned_by_subagent":true,"tool_use_id":"toolu_B","description":"Run the tests","is_backgrounded":true,"parent_task_id":"a1","task_type":"local_bash"}""";
    private const string AgentNotified = """{"type":"system","subtype":"task_notification","task_id":"a1","run_id":"r1","tool_use_id":"toolu_A","status":"completed","summary":"WAITING"}""";
    private const string AgentShellNotified = """{"type":"system","subtype":"task_notification","task_id":"b1","run_id":"r2","owned_by_subagent":true,"tool_use_id":"toolu_B","status":"completed","summary":"Run the tests"}""";
    private const string LeadShellStarted = """{"type":"system","subtype":"task_started","task_id":"b2","run_id":"r3","tool_use_id":"toolu_L","description":"Build the app","is_backgrounded":true,"task_type":"local_bash"}""";
    private const string Marker = """{"type":"user","message":{"role":"user","content":[{"tool_use_id":"toolu_marker","type":"tool_result","content":"marker"}]},"parent_tool_use_id":null}""";

    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly FakePermissionRegistry _permissions = new("sforge-app-permission-780");
    private readonly FakeEnvironmentSource _environment = new(
        ClaudeProcessEnvironmentTests.DesktopEnvironment(insideClaudeCode: true), ClaudeProcessEnvironmentTests.RegistryNames);
    private readonly ForgeHub _hub = new(null);
    private readonly SessionHistory _history;
    private readonly FakeInteractiveProcessStarter _starter = new();
    private readonly EventLog<ChatEvent> _log = new();
    private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // What the workspace showed after every single event, so that a state of a few milliseconds is seen too.
    private readonly List<SessionActivity> _seen = [];
    private int _markers;

    public BackgroundWaitTests()
    {
        _history = new SessionHistory(_hub, _data, new FakeTimeProvider(Now));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        // The files are written before they are deleted, also after a failed assertion.
        await _history.FlushAsync();
        _history.Dispose();
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    // background_tasks_changed; waiting null leaves the field out, as claude does when no subagent waits.
    private static string Tasks(string? waiting, params string[] tasks) =>
        $$"""{"type":"system","subtype":"background_tasks_changed","tasks":[{{string.Join(",", tasks)}}]{{(waiting is null ? string.Empty : $",\"waiting_task_ids\":[\"{waiting}\"]")}}}""";

    private static string Call(string id, string name, string input) =>
        $$"""{"type":"assistant","message":{"role":"assistant","content":[{"type":"tool_use","id":"{{id}}","name":"{{name}}","input":{{input}}}]},"parent_tool_use_id":null}""";

    private static string Launched(string id) =>
        $$"""{"type":"user","message":{"role":"user","content":[{"tool_use_id":"{{id}}","type":"tool_result","content":"Launched in the background."}]},"parent_tool_use_id":null}""";

    private static string Result(string text) =>
        $$"""{"type":"result","subtype":"success","is_error":false,"num_turns":2,"result":"{{text}}","total_cost_usd":0.01}""";

    private static string LeadShellNotified(string status) =>
        $$"""{"type":"system","subtype":"task_notification","task_id":"b2","run_id":"r3","tool_use_id":"toolu_L","status":"{{status}}","summary":"Build the app"}""";

    private static readonly string[] AgentRuns =
        [Init, Call("toolu_A", "Agent", """{"description":"Fix it","run_in_background":true}"""), Tasks(null, Agent), AgentStarted, Launched("toolu_A"), Result("LAUNCHED")];

    private static readonly string[] AgentWaits =
        [Tasks(null, Agent, AgentShell), AgentShellStarted, AgentNotified, Tasks("a1", AgentShell), Init, Result("OK")];

    private static readonly string[] AgentWakes =
        [AgentShellNotified, Tasks("a1"), Tasks(null, Agent), AgentStarted];

    private static readonly string[] LeadWaits =
        [Init, Call("toolu_L", "Bash", """{"command":"dotnet build","run_in_background":true}"""), Tasks(null, LeadShell), LeadShellStarted, Launched("toolu_L"), Result("WAITING")];

    private async Task Start()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new WorkspacesListed([Ws("a")], Now));
        var launcher = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", @"C:\apps\sforge-app\sforge-app.exe", Path.Combine(_data, "launch")), _starter, _environment, _permissions, TimeProvider.System);
        var session = launcher.Create(ClaudeSessionSpec.New(S1, "a-lead", @"C:\work\repo\.claude\worktrees\a", @"C:\tools\sforge.exe"));
        session.EventReceived += (_, e) =>
        {
            _hub.Apply(e is SessionEnded end
                ? new AgentSessionEnded(end.SessionId, end.Stopped, end.ExitCode, end.StdErrTail, Now)
                : new ChatEventReceived(e, Now));
            _seen.Add(Status.Activity);
            _log.Add(e);
            if (e is SessionEnded)
            {
                _ended.TrySetResult();
            }
        };
        _hub.Apply(new AgentSessionOpened(S1, "a", "a-lead", Now));
        await session.StartAsync();
        _hub.Apply(new MessageSent(S1, "go", Now));
    }

    // Returns when every line was read; what was seen before is forgotten.
    private async Task Feed(params string[] lines)
    {
        _seen.Clear();
        foreach (var line in lines)
        {
            _starter.Last.Emit(line);
        }

        // The result of a call that no entry has changes nothing.
        var marker = $"toolu_marker_{++_markers}";
        _starter.Last.Emit(Marker.Replace("toolu_marker", marker, StringComparison.Ordinal));
        await _log.WaitForAsync<ToolResult>(r => r.ToolUseId == marker);
    }

    private async Task Exit()
    {
        _starter.Last.Exit(0);
        await _ended.Task;
        await _history.FlushAsync();
    }

    private WorkspaceStatus Status => WorkspaceStatus.Of(_hub.State, _hub.State.Workspaces.Single());

    private ToolCallState Row(string toolUseId) =>
        _hub.State.Transcripts[S1].Entries.OfType<ToolCallEntry>().Single(t => t.ToolUseId == toolUseId).State;

    // ---- background-wait.subagent-waits ----

    [Fact]
    [Trait("AC", "background-wait.subagent-waits")]
    public async Task ASubagentThatWaits_KeepsTheWorkspaceWorking_AndSaysForWhat()
    {
        await Start();

        await Feed([.. AgentRuns, .. AgentWaits]);

        Assert.Equal(SessionActivity.Working, Status.Activity);
        var subagent = Assert.Single(Status.Subagents);
        Assert.Equal(("a1", "sforge:implementer", "Run the tests"), (subagent.Id, subagent.Name, subagent.WaitsFor));
        Assert.Equal(ToolCallState.Running, Row("toolu_A"));
        Assert.Empty(Status.Commands);
        await Exit();
    }

    [Fact]
    [Trait("AC", "background-wait.subagent-waits")]
    public async Task TheCommandEnds_AndTheSubagentGoesOn_WithoutAnIdleMoment()
    {
        await Start();
        await Feed([.. AgentRuns, .. AgentWaits]);

        await Feed(AgentWakes);

        Assert.DoesNotContain(SessionActivity.Idle, _seen);
        Assert.Null(Assert.Single(Status.Subagents).WaitsFor);
        Assert.Equal(ToolCallState.Running, Row("toolu_A"));
        await Exit();
    }

    [Fact]
    [Trait("AC", "background-wait.subagent-waits")]
    public async Task TheSubagentIsDone_OnlyWhenItEndsWithoutACommand()
    {
        await Start();
        await Feed([.. AgentRuns, .. AgentWaits]);
        Assert.Equal(ToolCallState.Running, Row("toolu_A"));

        await Feed([.. AgentWakes, AgentNotified, Tasks(null), Init, Result("OK")]);

        Assert.Equal(ToolCallState.Done, Row("toolu_A"));
        Assert.Empty(Status.Subagents);
        Assert.Equal(SessionActivity.Idle, Status.Activity);
        await Exit();
    }

    // ---- background-wait.subagent-stopped ----

    [Fact]
    [Trait("AC", "background-wait.subagent-stopped")]
    public async Task AWaitingSubagentThatIsStopped_Fails()
    {
        await Start();
        await Feed([.. AgentRuns, .. AgentWaits]);

        // claude sends no second task_notification for it: it only leaves waiting_task_ids.
        await Feed(
            Init,
            Tasks(null, AgentShell),
            """{"type":"system","subtype":"task_updated","task_id":"a1","run_id":"r1","patch":{"status":"killed","end_time":1798366408159}}""",
            """{"type":"system","subtype":"task_updated","task_id":"b1","run_id":"r2","patch":{"status":"killed","end_time":1798366408164}}""",
            AgentShellNotified.Replace("completed", "stopped", StringComparison.Ordinal),
            Tasks(null),
            Result("STOPPED"));

        Assert.Equal(ToolCallState.Failed, Row("toolu_A"));
        Assert.Empty(Status.Subagents);
        Assert.Equal(SessionActivity.Idle, Status.Activity);
        await Exit();
    }

    [Fact]
    [Trait("AC", "background-wait.subagent-stopped")]
    public async Task ClaudeEndsWhileASubagentWaits_NothingWorksAnyMore()
    {
        await Start();
        await Feed([.. AgentRuns, .. AgentWaits]);
        Assert.Equal(SessionActivity.Working, Status.Activity);

        await Exit();

        Assert.Empty(Status.Subagents);
        Assert.NotEqual(SessionActivity.Working, Status.Activity);
        Assert.Equal(ToolCallState.Failed, Row("toolu_A"));
    }

    // ---- background-wait.old-claude ----

    [Fact]
    [Trait("AC", "background-wait.old-claude")]
    public async Task WithoutTheWaitingIds_TheCommandsParentTellsWhoWaits()
    {
        await Start();

        await Feed([.. AgentRuns, Tasks(null, Agent, AgentShell), AgentShellStarted, AgentNotified, Tasks(null, AgentShell), Init, Result("OK")]);

        Assert.Equal(SessionActivity.Working, Status.Activity);
        Assert.Equal("Run the tests", Assert.Single(Status.Subagents).WaitsFor);
        Assert.Equal(ToolCallState.Running, Row("toolu_A"));
        await Exit();
    }

    // ---- background-wait.lead-waits ----

    [Fact]
    [Trait("AC", "background-wait.lead-waits")]
    public async Task ALeadThatWaits_KeepsTheWorkspaceWorking_AndSaysForWhat()
    {
        await Start();

        await Feed(LeadWaits);

        Assert.Equal(SessionActivity.Working, Status.Activity);
        Assert.Equal("Build the app", Assert.Single(Status.Commands).Description);
        Assert.Empty(Status.Subagents);
        await Exit();
    }

    [Fact]
    [Trait("AC", "background-wait.lead-waits")]
    public async Task TheLeadsCommandEnds_AndTheLeadGoesOn_WithoutAnIdleMoment()
    {
        await Start();
        await Feed(LeadWaits);
        Assert.Equal(SessionActivity.Working, Status.Activity);

        await Feed(LeadShellNotified("completed"), Tasks(null), Init);

        Assert.DoesNotContain(SessionActivity.Idle, _seen);

        await Feed(Result("OK"));

        Assert.Empty(Status.Commands);
        Assert.Equal(SessionActivity.Idle, Status.Activity);
        await Exit();
    }

    [Fact]
    [Trait("AC", "background-wait.lead-waits")]
    public async Task ACommandThatEndsInTheLeadsTurn_LeavesNothingBehind()
    {
        await Start();
        await Feed(LeadWaits[..^1]);
        Assert.Single(_hub.State.Transcripts[S1].Commands);

        await Feed(LeadShellNotified("stopped"), Tasks(null), Result("STOPPED"));

        Assert.Empty(_hub.State.Transcripts[S1].Commands);
        Assert.Equal(SessionActivity.Idle, Status.Activity);
        await Exit();
    }

    // ---- background-wait.lead-command-row ----

    [Theory]
    [Trait("AC", "background-wait.lead-command-row")]
    [InlineData("completed", ToolCallState.Done)]
    [InlineData("failed", ToolCallState.Failed)]
    [InlineData("stopped", ToolCallState.Failed)]
    public async Task TheRowOfTheLeadsCommand_RunsUntilTheCommandEnds(string status, ToolCallState expected)
    {
        await Start();
        await Feed(LeadWaits);
        Assert.Equal(ToolCallState.Running, Row("toolu_L"));

        await Feed(LeadShellNotified(status), Tasks(null));

        Assert.Equal(expected, Row("toolu_L"));
        await Exit();
    }

    [Fact]
    [Trait("AC", "background-wait.lead-command-row")]
    public async Task ClaudeEndsBeforeTheCommand_ItsRowFails()
    {
        await Start();
        await Feed(LeadWaits);

        await Exit();

        Assert.Equal(ToolCallState.Failed, Row("toolu_L"));
    }

    // ---- background-wait.resumed-agent ----

    [Fact]
    [Trait("AC", "background-wait.resumed-agent")]
    public async Task ASubagentThatAMessageWokeUp_RunsOnTheRowOfThatMessage_AlsoWhileItWaits()
    {
        var resumed = AgentStarted.Replace("toolu_A", "toolu_S", StringComparison.Ordinal);
        var notified = AgentNotified.Replace("toolu_A", "toolu_S", StringComparison.Ordinal);
        await Start();
        await Feed([.. AgentRuns, AgentNotified, Tasks(null)]);

        await Feed(Init, Call("toolu_S", "SendMessage", """{"to":"a1","message":"go on"}"""), Tasks(null, Agent), resumed, Launched("toolu_S"), Result("RESUMED"));
        Assert.Equal((SessionActivity.Working, ToolCallState.Running, ToolCallState.Done), (Status.Activity, Row("toolu_S"), Row("toolu_A")));

        await Feed(Tasks(null, Agent, AgentShell), AgentShellStarted, notified, Tasks("a1", AgentShell));
        Assert.Equal((SessionActivity.Working, ToolCallState.Running, ToolCallState.Done), (Status.Activity, Row("toolu_S"), Row("toolu_A")));

        await Feed(AgentShellNotified, Tasks("a1"), Tasks(null, Agent), resumed, notified, Tasks(null), Init, Result("OK"));
        Assert.Equal((SessionActivity.Idle, ToolCallState.Done, ToolCallState.Done), (Status.Activity, Row("toolu_S"), Row("toolu_A")));
        await Exit();
    }
}
