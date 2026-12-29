using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Chat;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>
/// The thread of a background subagent, from claude's stream-json lines to the transcript: one 這一輪結束 per real
/// turn (empty-turn) and an Agent row that runs until the subagent's notification (row-state, row-stopped). The lines
/// are the ones claude 2.1.348 printed for the reproduction of 20261218-subagent-turn-end, trimmed.
/// </summary>
public sealed class BackgroundAgentThreadTests : IDisposable
{
    private const string Worktree = @"C:\work\repo\.claude\worktrees\20261218-demo";
    private const string Pipe = "sforge-app-permission-779";

    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly List<SessionHistory> _open = [];
    private readonly Dictionary<ForgeHub, SessionHistory> _histories = [];
    private readonly FakePermissionRegistry _permissions = new(Pipe);
    private readonly FakeEnvironmentSource _environment = new(
        ClaudeProcessEnvironmentTests.DesktopEnvironment(insideClaudeCode: true), ClaudeProcessEnvironmentTests.RegistryNames);

    public void Dispose()
    {
        _open.ForEach(h => h.Dispose());
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    private const string Init = """{"type":"system","subtype":"init","cwd":"C:\\work","session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697","model":"claude-haiku-5-5","permissionMode":"auto"}""";
    private const string AgentCall = """{"type":"assistant","message":{"model":"claude-haiku-5-5","id":"msg_1","type":"message","role":"assistant","content":[{"type":"tool_use","id":"toolu_A","name":"Agent","input":{"description":"Child probe","subagent_type":"general-purpose","run_in_background":true,"prompt":"Run sleep 30, then reply CHILD-DONE."}}]},"parent_tool_use_id":null,"session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
    private const string TasksOne = """{"type":"system","subtype":"background_tasks_changed","tasks":[{"task_id":"a69","run_id":"0mxsawdvk-6501d484","task_type":"local_agent","subagent_type":"general-purpose","description":"Child probe","start_time":1797556787264,"accepts_messages":true}],"session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
    private const string TaskStarted = """{"type":"system","subtype":"task_started","task_id":"a69","run_id":"0mxsawdvk-6501d484","tool_use_id":"toolu_A","description":"Child probe","subagent_type":"general-purpose","is_backgrounded":true,"spawn_depth":1,"task_type":"local_agent","accepts_messages":true,"session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
    private const string Launched = """{"type":"user","message":{"role":"user","content":[{"tool_use_id":"toolu_A","type":"tool_result","content":[{"type":"text","text":"Async agent launched successfully."}]}]},"parent_tool_use_id":null,"session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
    private const string MainLaunched = """{"type":"assistant","message":{"model":"claude-haiku-5-5","id":"msg_2","type":"message","role":"assistant","content":[{"type":"text","text":"MAIN-LAUNCHED"}]},"parent_tool_use_id":null,"session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
    private const string FirstResult = """{"type":"result","subtype":"success","is_error":false,"num_turns":2,"stop_reason":"end_turn","result":"MAIN-LAUNCHED","total_cost_usd":0.00864464,"duration_ms":2534,"session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
    private const string ChildBash = """{"type":"assistant","message":{"model":"claude-haiku-5-5","id":"msg_3","type":"message","role":"assistant","content":[{"type":"tool_use","id":"toolu_B","name":"Bash","input":{"command":"sleep 30","description":"Sleep for 30 seconds"}}]},"parent_tool_use_id":"toolu_A","agent_id":"a69","session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
    private const string ChildBashStarted = """{"type":"system","subtype":"task_started","task_id":"bt3","run_id":"0mxsawhy1-71c06790","owned_by_subagent":true,"tool_use_id":"toolu_B","description":"Sleep for 30 seconds","is_backgrounded":false,"parent_task_id":"a69","task_type":"local_bash","session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
    private const string ChildBashNotified = """{"type":"system","subtype":"task_notification","task_id":"bt3","run_id":"0mxsawhy1-71c06790","owned_by_subagent":true,"tool_use_id":"toolu_B","status":"completed","summary":"Sleep for 30 seconds","session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
    private const string ChildBashResult = """{"type":"user","message":{"role":"user","content":[{"tool_use_id":"toolu_B","type":"tool_result","content":"(Bash completed with no output)","is_error":false}]},"parent_tool_use_id":"toolu_A","agent_id":"a69","session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
    private const string TaskUpdated = """{"type":"system","subtype":"task_updated","task_id":"a69","run_id":"0mxsawdvk-6501d484","patch":{"status":"{STATUS}","end_time":1797556821040},"session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
    private const string TaskNotified = """{"type":"system","subtype":"task_notification","task_id":"a69","run_id":"0mxsawdvk-6501d484","description":"Child probe","tool_use_id":"toolu_A","status":"{STATUS}","summary":"done","session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
    private const string TasksNone = """{"type":"system","subtype":"background_tasks_changed","tasks":[],"session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
    private const string MainFinished = """{"type":"assistant","message":{"model":"claude-haiku-5-5","id":"msg_4","type":"message","role":"assistant","content":[{"type":"text","text":"MAIN-FINISHED"}]},"parent_tool_use_id":null,"session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
    private const string FollowUpResult = """{"type":"result","subtype":"success","is_error":false,"num_turns":1,"stop_reason":"end_turn","result":"MAIN-FINISHED","total_cost_usd":0.01397869,"origin":{"kind":"peer","handback":true},"duration_ms":848,"session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
    private const string EmptyResult = """{"type":"result","subtype":"success","is_error":false,"num_turns":0,"stop_reason":null,"result":"","total_cost_usd":0.01397869,"origin":{"kind":"task-notification","producer":"session-task","runId":"0mxsawdvk-6501d484"},"duration_ms":4,"session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";

    // A follow-up that answers the notification with a model call, as when the subagent ends without a hand-back.
    private const string NotificationResult = """{"type":"result","subtype":"success","is_error":false,"num_turns":1,"stop_reason":"end_turn","result":"MAIN-FINISHED","total_cost_usd":0.01397869,"origin":{"kind":"task-notification","producer":"session-task","runId":"0mxsawdvk-6501d484"},"duration_ms":1972,"session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";

    private const string Marker = """{"type":"user","message":{"role":"user","content":[{"tool_use_id":"toolu_marker","type":"tool_result","content":"marker"}]},"parent_tool_use_id":null,"session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";

    private static readonly string[] Launch = [Init, AgentCall, TasksOne, TaskStarted, Launched, MainLaunched, FirstResult];
    private static readonly string[] ChildWorks = [ChildBash, ChildBashStarted, ChildBashNotified, ChildBashResult];

    private static string[] Ends(string status) =>
        [TaskUpdated.Replace("{STATUS}", status, StringComparison.Ordinal), TaskNotified.Replace("{STATUS}", status, StringComparison.Ordinal), TasksNone];

    private static readonly string[] FollowUp = [Init, MainFinished, FollowUpResult, Init, EmptyResult];

    private (ForgeHub Hub, SessionHistory History) StartApp()
    {
        var hub = new ForgeHub(null);
        var history = new SessionHistory(hub, _data, new FakeTimeProvider(Now));
        _open.Add(history);
        _histories[hub] = history;
        hub.Apply(new RepositoryOpened(Repo, Now));
        hub.Apply(new WorkspacesListed([Ws("a")], Now));
        return (hub, history);
    }

    // Runs the lines through a session of S1 into the hub as AgentSessions does; claude exits after them when asked.
    private async Task Feed(ForgeHub hub, IEnumerable<string> lines, bool exit = false)
    {
        var starter = new FakeInteractiveProcessStarter();
        var launcher = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", @"C:\apps\sforge-app\sforge-app.exe", Path.Combine(_data, "launch")), starter, _environment, _permissions, TimeProvider.System);
        var session = launcher.Create(ClaudeSessionSpec.New(S1, "a-lead", Worktree, @"C:\tools\sforge.exe"));
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var log = new EventLog<ChatEvent>();
        session.EventReceived += (_, e) =>
        {
            log.Add(e);
            if (e is SessionEnded end)
            {
                hub.Apply(new AgentSessionEnded(end.SessionId, end.Stopped, end.ExitCode, end.StdErrTail, Now));
                ended.TrySetResult();
            }
            else
            {
                hub.Apply(new ChatEventReceived(e, Now));
            }
        };

        hub.Apply(new AgentSessionOpened(S1, "a", "a-lead", Now));
        await session.StartAsync();
        hub.Apply(new MessageSent(S1, "go", Now));
        foreach (var line in lines)
        {
            starter.Last.Emit(line);
        }

        // A marker line proves every line before it was read: the result of a call no entry has changes nothing.
        starter.Last.Emit(Marker);
        await log.WaitForAsync<ToolResult>(r => r.ToolUseId == "toolu_marker");
        if (exit)
        {
            starter.Last.Exit(0);
            await ended.Task;
        }

        // The files are written before the test ends, so Dispose can delete them.
        await _histories[hub].FlushAsync();
    }

    // What an agent did is in its own conversation, after what it was asked.
    private static string StepsOf(ForgeHub hub, ToolCallEntry call, Func<ToolCallEntry, string> show) =>
        string.Join(" | ", (hub.State.Transcripts[S1].Agents.Find(a => a.ToolUseId == call.ToolUseId)?.Conversation.Entries ?? [])
            .Where(e => e is not DeveloperMessage).Select(e => e is ToolCallEntry t ? show(t) : Assert.IsType<AgentMessage>(e).Text));

    private static List<string> Shown(ForgeHub hub) => [.. hub.State.Transcripts[S1].Entries.Select(e => e switch
    {
        DeveloperMessage m => $"me {m.Text}",
        AgentMessage m => $"agent {m.Text}",
        ToolCallEntry t => $"tool {t.Name} {t.State} [{StepsOf(hub, t, s => $"{s.Name} {s.State}")}]",
        TurnEndEntry => "end",
        _ => e.ToString(),
    })];

    private static ToolCallEntry AgentRow(ForgeHub hub) =>
        hub.State.Transcripts[S1].Entries.OfType<ToolCallEntry>().Single(t => t.ToolUseId == "toolu_A");

    [Fact]
    [Trait("AC", "thread.empty-turn")]
    public async Task EmptyNotificationTurn_AddsNoSecondTurnEnd()
    {
        var (hub, _) = StartApp();

        await Feed(hub, [.. Launch, .. ChildWorks, .. Ends("completed"), .. FollowUp]);

        var shown = Shown(hub);
        Assert.Equal(["agent MAIN-FINISHED", "end"], shown[^2..]);
        Assert.Single(shown, s => s == "agent MAIN-FINISHED");
        Assert.Equal(2, shown.Count(s => s == "end"));
        Assert.Equal(0.01397869m, hub.State.Transcripts[S1].LastTotalCostUsd);
    }

    [Fact]
    [Trait("AC", "thread.empty-turn")]
    public async Task EmptyNotificationTurn_LeavesTheSessionIdle()
    {
        var (hub, _) = StartApp();

        await Feed(hub, [.. Launch, .. ChildWorks, .. Ends("completed"), .. FollowUp]);

        Assert.False(hub.State.Transcripts[S1].TurnRunning);
        Assert.Equal(2, Shown(hub).Count(s => s == "end"));
    }

    [Fact]
    [Trait("AC", "thread.empty-turn")]
    public async Task NotificationTurnWithAModelCall_KeepsItsTurnEnd()
    {
        var (hub, _) = StartApp();

        await Feed(hub, [.. Launch, .. ChildWorks, .. Ends("completed"), Init, MainFinished, NotificationResult]);

        var shown = Shown(hub);
        Assert.Equal(["agent MAIN-FINISHED", "end"], shown[^2..]);
        Assert.Equal(2, shown.Count(s => s == "end"));
    }

    [Fact]
    [Trait("AC", "thread.agent-running")]
    [Trait("AC", "agent-chat.steps-in-own")]
    public async Task BackgroundAgentRow_RunsAcrossTheLeadsTurnEnd()
    {
        var (hub, _) = StartApp();

        await Feed(hub, [.. Launch, .. ChildWorks]);

        var row = AgentRow(hub);
        Assert.Equal(ToolCallState.Running, row.State);
        Assert.Equal("Async agent launched successfully.", row.Output);
        Assert.Equal(["me go", "tool Agent Running [Bash Done]", "agent MAIN-LAUNCHED", "end"], Shown(hub));
    }

    [Theory]
    [Trait("AC", "thread.agent-running")]
    [InlineData("completed", ToolCallState.Done)]
    [InlineData("failed", ToolCallState.Failed)]
    [InlineData("stopped", ToolCallState.Failed)]
    [InlineData("killed", ToolCallState.Failed)]
    public async Task TheSubagentsNotification_EndsItsRow(string status, ToolCallState expected)
    {
        var (hub, _) = StartApp();

        await Feed(hub, [.. Launch, .. ChildWorks, .. Ends(status)]);

        Assert.Equal(expected, AgentRow(hub).State);
    }

    [Fact]
    [Trait("AC", "thread.agent-running")]
    public async Task ClaudeEndsBeforeTheNotification_TheRowFails()
    {
        var (hub, _) = StartApp();

        await Feed(hub, [.. Launch, .. ChildWorks], exit: true);

        Assert.Equal(ToolCallState.Failed, AgentRow(hub).State);
    }

    [Fact]
    [Trait("AC", "thread.agent-running")]
    public async Task ForegroundAgentAndBash_EndAtTheirResultAsBefore()
    {
        const string ForegroundCall = """{"type":"assistant","message":{"model":"claude-haiku-5-5","id":"msg_5","type":"message","role":"assistant","content":[{"type":"tool_use","id":"toolu_F","name":"Agent","input":{"description":"Foreground probe","subagent_type":"general-purpose","prompt":"Reply OK."}},{"type":"tool_use","id":"toolu_C","name":"Bash","input":{"command":"echo x"}}]},"parent_tool_use_id":null,"session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
        const string ForegroundStarted = """{"type":"system","subtype":"task_started","task_id":"a70","tool_use_id":"toolu_F","description":"Foreground probe","subagent_type":"general-purpose","is_backgrounded":false,"task_type":"local_agent","session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
        const string Results = """{"type":"user","message":{"role":"user","content":[{"tool_use_id":"toolu_F","type":"tool_result","content":"OK"},{"tool_use_id":"toolu_C","type":"tool_result","content":"x","is_error":false}]},"parent_tool_use_id":null,"session_id":"82f380b6-a7bb-497d-a6a4-3bf27ea8f697"}""";
        var (hub, _) = StartApp();

        await Feed(hub, [Init, ForegroundCall, ForegroundStarted, Results]);

        Assert.All(hub.State.Transcripts[S1].Entries.OfType<ToolCallEntry>(), t => Assert.Equal(ToolCallState.Done, t.State));
    }

    [Fact]
    [Trait("AC", "thread.agent-running")]
    public async Task ANestedTasksNotification_ChangesNoRow()
    {
        // The subagent's own Bash ends (owned_by_subagent) while the subagent still runs.
        var (hub, _) = StartApp();

        await Feed(hub, [.. Launch, ChildBash, ChildBashStarted, ChildBashNotified]);

        Assert.Equal(ToolCallState.Running, AgentRow(hub).State);
    }

    [Fact]
    [Trait("AC", "thread.agent-history")]
    [Trait("AC", "agent-chat.steps-in-own")]
    public async Task TheReproduction_RestoresTheSameThread()
    {
        var (before, writing) = StartApp();
        await Feed(before, [.. Launch, .. ChildWorks, .. Ends("completed"), .. FollowUp], exit: true);
        var shownBefore = Shown(before);
        await writing.FlushAsync();
        writing.Dispose();

        var (hub, history) = StartApp();
        await history.FlushAsync();

        Assert.Equal(shownBefore, Shown(hub));
        Assert.Equal(ToolCallState.Done, AgentRow(hub).State);
        Assert.Equal(2, Shown(hub).Count(s => s == "end"));
    }

    // events.jsonl lines as the app wrote them before the fix: the launch result ends the Agent call, the empty turn
    // is a turn like any other, and there is no line for the subagent's end.
    private static readonly string[] BeforeTheFix =
    [
        """{"type":"message","sessionId":"{S}","text":"go","at":"2026-12-12T09:00:00+08:00"}""",
        """{"type":"chat","event":{"type":"init","sessionId":"{S}","reportedSessionId":"{S}","model":"claude-haiku-5-5"},"at":"2026-12-12T09:00:01+08:00"}""",
        """{"type":"chat","event":{"type":"tool","sessionId":"{S}","toolUseId":"toolu_A","toolName":"Agent","input":{"description":"Child probe","subagent_type":"general-purpose","run_in_background":true,"prompt":"Run sleep 30."}},"at":"2026-12-12T09:00:02+08:00"}""",
        """{"type":"chat","event":{"type":"result","sessionId":"{S}","toolUseId":"toolu_A","content":"Async agent launched successfully.","isError":false},"at":"2026-12-12T09:00:03+08:00"}""",
        """{"type":"chat","event":{"type":"text","sessionId":"{S}","text":"MAIN-LAUNCHED"},"at":"2026-12-12T09:00:04+08:00"}""",
        """{"type":"chat","event":{"type":"turn","sessionId":"{S}","subtype":"success","isError":false,"result":"MAIN-LAUNCHED","totalCostUsd":0.1,"turnCostUsd":0.1,"interrupted":false},"at":"2026-12-12T09:00:05+08:00"}""",
        """{"type":"chat","event":{"type":"init","sessionId":"{S}","reportedSessionId":"{S}","model":"claude-haiku-5-5"},"at":"2026-12-12T09:00:40+08:00"}""",
        """{"type":"chat","event":{"type":"text","sessionId":"{S}","text":"MAIN-FINISHED"},"at":"2026-12-12T09:00:41+08:00"}""",
        """{"type":"chat","event":{"type":"turn","sessionId":"{S}","subtype":"success","isError":false,"result":"MAIN-FINISHED","totalCostUsd":0.2,"turnCostUsd":0.1,"interrupted":false},"at":"2026-12-12T09:00:42+08:00"}""",
        """{"type":"chat","event":{"type":"init","sessionId":"{S}","reportedSessionId":"{S}","model":"claude-haiku-5-5"},"at":"2026-12-12T09:00:43+08:00"}""",
        """{"type":"chat","event":{"type":"turn","sessionId":"{S}","subtype":"success","isError":false,"result":"","totalCostUsd":0.2,"turnCostUsd":0,"interrupted":false},"at":"2026-12-12T09:00:44+08:00"}""",
    ];

    [Fact]
    [Trait("AC", "thread.agent-history")]
    public async Task EventsWrittenBeforeTheFix_RestoreAsBefore()
    {
        var (before, writing) = StartApp();
        before.Apply(new AgentSessionOpened(S1, "a", "a-lead", Now));
        await writing.FlushAsync();
        writing.Dispose();
        var events = Path.Combine(_data, "sessions", S1.ToString(), "events.jsonl");
        await File.AppendAllLinesAsync(events, BeforeTheFix.Select(l => l.Replace("{S}", S1.ToString(), StringComparison.Ordinal)));

        var (hub, history) = StartApp();
        await history.FlushAsync();

        Assert.Equal(
            ["me go", "tool Agent Done []", "agent MAIN-LAUNCHED", "end", "agent MAIN-FINISHED", "end", "end"],
            Shown(hub));
    }
}
