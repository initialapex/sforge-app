using Sforge.App.Core.Chat;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>
/// The background subagents of an app session come from claude's stream-json system lines (stream-lines decision);
/// the lines are the ones claude 2.1.348 printed for one background Agent call, trimmed.
/// </summary>
public sealed class ClaudeSessionSubagentTests : IDisposable
{
    private const string Worktree = @"C:\work\repo\.claude\worktrees\20261218-demo";
    private const string Pipe = "sforge-app-permission-778";
    private static readonly Guid U = Guid.Parse("f09a2266-4af6-4cb0-afaa-3beca434937f");

    private readonly string _dataRoot = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly FakePermissionRegistry _permissions = new(Pipe);
    private readonly FakeEnvironmentSource _environment = new(
        ClaudeProcessEnvironmentTests.DesktopEnvironment(insideClaudeCode: true), ClaudeProcessEnvironmentTests.RegistryNames);

    public void Dispose()
    {
        if (Directory.Exists(_dataRoot))
        {
            Directory.Delete(_dataRoot, recursive: true);
        }
    }

    private const string Changed = """{"type":"system","subtype":"background_tasks_changed","tasks":[{"task_id":"a3b05a5f2c8e7d2c9","run_id":"0mxrn0yss-f992ecf4","task_type":"local_agent","subagent_type":"sforge:verifier","description":"Verify two cases","start_time":1797516690219,"accepts_messages":true}],"session_id":"f09a2266-4af6-4cb0-afaa-3beca434937f"}""";
    private const string Started = """{"type":"system","subtype":"task_started","task_id":"a3b05a5f2c8e7d2c9","run_id":"0mxrn0yss-f992ecf4","tool_use_id":"toolu_013cvx6Ug4KvjNyyHYuwEHo6","description":"Verify two cases","subagent_type":"sforge:verifier","is_backgrounded":true,"spawn_depth":1,"task_type":"local_agent","prompt":"Verify.","session_id":"f09a2266-4af6-4cb0-afaa-3beca434937f"}""";
    private const string NestedBash = """{"type":"system","subtype":"task_started","task_id":"bwj2y1rt4","run_id":"0mxrn123i-c337dcf1","owned_by_subagent":true,"tool_use_id":"toolu_01PD9tvZdrt9GNMTSVe6Mk1h","description":"Wait about 40 seconds","is_backgrounded":false,"parent_task_id":"a3b05a5f2c8e7d2c9","task_type":"local_bash","session_id":"f09a2266-4af6-4cb0-afaa-3beca434937f"}""";
    private const string NestedAgent = """{"type":"system","subtype":"task_started","task_id":"a77","owned_by_subagent":true,"tool_use_id":"toolu_02","description":"Nested helper","subagent_type":"Explore","is_backgrounded":true,"parent_task_id":"a3b05a5f2c8e7d2c9","task_type":"local_agent","session_id":"f09a2266-4af6-4cb0-afaa-3beca434937f"}""";
    private const string BackgroundBash = """{"type":"system","subtype":"task_started","task_id":"b88","tool_use_id":"toolu_03","description":"Run the build","is_backgrounded":true,"task_type":"local_bash","session_id":"f09a2266-4af6-4cb0-afaa-3beca434937f"}""";
    private const string Progress = """{"type":"system","subtype":"task_progress","task_id":"a3b05a5f2c8e7d2c9","description":"Running Wait about 40 seconds","last_tool_name":"Bash","session_id":"f09a2266-4af6-4cb0-afaa-3beca434937f"}""";
    private const string Updated = """{"type":"system","subtype":"task_updated","task_id":"a3b05a5f2c8e7d2c9","run_id":"0mxrn0yss-f992ecf4","patch":{"status":"completed","end_time":1797516733708},"session_id":"f09a2266-4af6-4cb0-afaa-3beca434937f"}""";
    private const string Notified = """{"type":"system","subtype":"task_notification","task_id":"a3b05a5f2c8e7d2c9","run_id":"0mxrn0yss-f992ecf4","description":"Verify two cases","tool_use_id":"toolu_013cvx6Ug4KvjNyyHYuwEHo6","status":"completed","output_file":"","summary":"done","session_id":"f09a2266-4af6-4cb0-afaa-3beca434937f"}""";
    private const string Empty = """{"type":"system","subtype":"background_tasks_changed","tasks":[],"session_id":"f09a2266-4af6-4cb0-afaa-3beca434937f"}""";

    private static readonly RunningSubagent Verifier =
        new("a3b05a5f2c8e7d2c9", "sforge:verifier", "Verify two cases", DateTimeOffset.FromUnixTimeMilliseconds(1797516690219));

    // The lists the session reported, in order, without repeats of the same list.
    private async Task<List<List<(string Id, string Name, string Description)>>> ListsOf(params string[] lines)
    {
        var starter = new FakeInteractiveProcessStarter();
        var launcher = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", @"C:\apps\sforge-app\sforge-app.exe", _dataRoot), starter, _environment, _permissions, TimeProvider.System);
        var session = launcher.Create(ClaudeSessionSpec.New(U, "20261218-demo-lead", Worktree, @"C:\tools\sforge.exe"));
        var log = new EventLog<ChatEvent>();
        session.EventReceived += (_, e) => log.Add(e);
        await session.StartAsync();
        foreach (var line in lines)
        {
            starter.Last.Emit(line);
        }

        starter.Last.Exit(0);
        await log.WaitForAsync<SessionEnded>();

        var lists = new List<List<(string, string, string)>>();
        foreach (var changed in log.Events.OfType<SubagentsChanged>())
        {
            Assert.Equal(U, changed.SessionId);
            var list = changed.Running.Select(r => (r.Id, r.Name, r.Description)).ToList();
            if (lists.Count == 0 || !lists[^1].SequenceEqual(list))
            {
                lists.Add(list);
            }
        }

        return lists;
    }

    [Fact]
    [Trait("AC", "subagent.stream-events")]
    public async Task BackgroundTasksChanged_IsTheWholeList()
    {
        var starter = new FakeInteractiveProcessStarter();
        var launcher = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", @"C:\apps\sforge-app\sforge-app.exe", _dataRoot), starter, _environment, _permissions, TimeProvider.System);
        var session = launcher.Create(ClaudeSessionSpec.New(U, "20261218-demo-lead", Worktree, @"C:\tools\sforge.exe"));
        var log = new EventLog<ChatEvent>();
        session.EventReceived += (_, e) => log.Add(e);
        await session.StartAsync();

        starter.Last.Emit(Changed);
        var changed = await log.WaitForAsync<SubagentsChanged>();

        Assert.Equal(new SubagentsChanged(U, [Verifier]), changed);
    }

    [Fact]
    [Trait("AC", "subagent.stream-events")]
    public async Task OneAgentStartsAndEnds_TheRealSequence()
    {
        var lists = await ListsOf(Changed, Started, NestedBash, Progress, Updated, Notified, Empty);

        Assert.Equal(
            [
                [("a3b05a5f2c8e7d2c9", "sforge:verifier", "Verify two cases")],
                [],
            ],
            lists);
    }

    [Fact]
    [Trait("AC", "subagent.stream-events")]
    public async Task NestedTasks_AndBackgroundBash_NeverCount()
    {
        var lists = await ListsOf(Changed, NestedBash, NestedAgent, BackgroundBash);

        Assert.Equal([[("a3b05a5f2c8e7d2c9", "sforge:verifier", "Verify two cases")]], lists);
    }

    [Fact]
    [Trait("AC", "subagent.stream-events")]
    public async Task TaskStartedThenNotification_WithoutTheList()
    {
        var lists = await ListsOf(Started, Notified);

        Assert.Equal(
            [
                [("a3b05a5f2c8e7d2c9", "sforge:verifier", "Verify two cases")],
                [],
            ],
            lists);
    }

    [Fact]
    [Trait("AC", "subagent.stream-events")]
    public async Task ACallWithoutSubagentType_IsGeneralPurpose()
    {
        const string NoType = """{"type":"system","subtype":"background_tasks_changed","tasks":[{"task_id":"a9","task_type":"local_agent","description":"Look around","start_time":1797516690219}],"session_id":"f09a2266-4af6-4cb0-afaa-3beca434937f"}""";

        var lists = await ListsOf(NoType);

        Assert.Equal([[("a9", "general-purpose", "Look around")]], lists);
    }

    // A subagent's assistant and user lines as claude 2.1.348 printed them (.sforge/scratch/probe/raw.jsonl), trimmed;
    // {0} is the parent_tool_use_id value: "toolu_A" for a subagent, null for the lead.
    private const string SubagentAssistant = """{"type":"assistant","message":{"model":"claude-haiku-5-5","id":"msg_1","type":"message","role":"assistant","content":[{"type":"tool_use","id":"toolu_B","name":"Bash","input":{"command":"echo x","description":"Echo x"},"caller":{"type":"direct"}},{"type":"text","text":"done"}],"stop_reason":null},"parent_tool_use_id":{0},"agent_id":"a2ef6c62675ce4b2d","session_id":"f09a2266-4af6-4cb0-afaa-3beca434937f","subagent_type":"general-purpose","task_description":"Child probe"}""";
    private const string SubagentUser = """{"type":"user","message":{"role":"user","content":[{"tool_use_id":"toolu_B","type":"tool_result","content":"x","is_error":false}]},"parent_tool_use_id":{0},"agent_id":"a2ef6c62675ce4b2d","session_id":"f09a2266-4af6-4cb0-afaa-3beca434937f","subagent_type":"general-purpose","task_description":"Child probe"}""";

    // The tool calls, texts and results the session raised for the lines, with the parent each carries.
    private async Task<List<(string Kind, string Value, string? Parent)>> MessagesOf(string parent)
    {
        var starter = new FakeInteractiveProcessStarter();
        var launcher = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", @"C:\apps\sforge-app\sforge-app.exe", _dataRoot), starter, _environment, _permissions, TimeProvider.System);
        var session = launcher.Create(ClaudeSessionSpec.New(U, "20261218-demo-lead", Worktree, @"C:\tools\sforge.exe"));
        var log = new EventLog<ChatEvent>();
        session.EventReceived += (_, e) => log.Add(e);
        await session.StartAsync();
        starter.Last.Emit(SubagentAssistant.Replace("{0}", parent, StringComparison.Ordinal));
        starter.Last.Emit(SubagentUser.Replace("{0}", parent, StringComparison.Ordinal));
        starter.Last.Exit(0);
        await log.WaitForAsync<SessionEnded>();

        return [.. log.Events.Select(e => e switch
        {
            ToolCalled called => ("tool", $"{called.ToolUseId} {called.ToolName}", called.ParentToolUseId),
            AssistantText text => ("text", text.Text, text.ParentToolUseId),
            ToolResult result => ("result", $"{result.ToolUseId} {result.Content}", result.ParentToolUseId),
            _ => (string.Empty, string.Empty, null),
        }).Where(m => m.Item1.Length > 0)];
    }

    [Fact]
    [Trait("AC", "thread.subagent-parse")]
    public async Task SubagentLines_CarryTheirParent()
    {
        var messages = await MessagesOf("\"toolu_A\"");

        Assert.Equal(
            [("tool", "toolu_B Bash", "toolu_A"), ("text", "done", "toolu_A"), ("result", "toolu_B x", "toolu_A")],
            messages);
    }

    [Fact]
    [Trait("AC", "thread.subagent-parse")]
    public async Task LeadLines_HaveNoParent()
    {
        var messages = await MessagesOf("null");

        Assert.Equal(
            [("tool", "toolu_B Bash", (string?)null), ("text", "done", null), ("result", "toolu_B x", null)],
            messages);
    }

    // claude 2.1.348 for a foreground agent that starts another one, trimmed.
    private const string OuterStarted = """{"type":"system","subtype":"task_started","task_id":"a4a","tool_use_id":"toolu_O","description":"OUTER","subagent_type":"general-purpose","is_backgrounded":false,"spawn_depth":1,"task_type":"local_agent"}""";
    private const string InnerStarted = """{"type":"system","subtype":"task_started","task_id":"ad7","tool_use_id":"toolu_I","description":"INNER","subagent_type":"Explore","is_backgrounded":false,"spawn_depth":2,"parent_task_id":"a4a","task_type":"local_agent"}""";
    private const string InnerCommand = """{"type":"system","subtype":"task_started","task_id":"bd2","owned_by_subagent":true,"tool_use_id":"toolu_C","description":"INNER-CMD","is_backgrounded":false,"parent_task_id":"ad7","task_type":"local_bash"}""";
    private const string InnerKilled = """{"type":"system","subtype":"task_updated","task_id":"ad7","patch":{"status":"killed","end_time":1798391604354}}""";
    private const string InnerStopped = """{"type":"system","subtype":"task_notification","task_id":"ad7","tool_use_id":"toolu_I","status":"stopped","summary":"INNER"}""";
    private const string CommandStopped = """{"type":"system","subtype":"task_notification","task_id":"bd2","tool_use_id":"toolu_C","status":"stopped","summary":"INNER-CMD"}""";

    private async Task<(EventLog<ChatEvent> Log, FakeInteractiveProcessStarter Starter)> EventsOf(params string[] lines)
    {
        var starter = new FakeInteractiveProcessStarter();
        var launcher = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", @"C:\apps\sforge-app\sforge-app.exe", _dataRoot), starter, _environment, _permissions, TimeProvider.System);
        var session = launcher.Create(ClaudeSessionSpec.New(U, "20261218-demo-lead", Worktree, @"C:\tools\sforge.exe"));
        var log = new EventLog<ChatEvent>();
        session.EventReceived += (_, e) => log.Add(e);
        await session.StartAsync();
        foreach (var line in lines)
        {
            starter.Last.Emit(line);
        }

        starter.Last.Exit(0);
        await log.WaitForAsync<SessionEnded>();
        return (log, starter);
    }

    [Fact]
    [Trait("AC", "agent-chat.full-text")]
    public async Task ClaudeIsAskedForTheTextOfItsSubagents()
    {
        var (_, starter) = await EventsOf();

        Assert.Single(Assert.Single(starter.Requests).Arguments, a => a == "--forward-subagent-text");
    }

    [Fact]
    [Trait("AC", "agent-chat.full-text")]
    public async Task ForegroundAndNestedAgents_StartAndEnd_WithoutTheCommandsOfAnAgent()
    {
        var (log, _) = await EventsOf(OuterStarted, InnerStarted, InnerCommand, InnerKilled, InnerStopped, CommandStopped);

        Assert.Equal(
            [
                new AgentTaskStarted(U, "a4a", "toolu_O", "general-purpose", "OUTER", false),
                new AgentTaskStarted(U, "ad7", "toolu_I", "Explore", "INNER", false),
            ],
            log.Events.OfType<AgentTaskStarted>());
        Assert.Equal("ad7", Assert.Single(log.Events.OfType<AgentTaskEnded>()).TaskId);
    }

    [Fact]
    [Trait("AC", "agent-chat.full-text")]
    public async Task ABackgroundCommandOfTheLead_IsATaskToo_AndItsResultNamesItsOutput()
    {
        const string Result = """{"type":"user","message":{"role":"user","content":[{"tool_use_id":"toolu_03","type":"tool_result","content":"Command running in background with ID: b88.","is_error":false}]},"parent_tool_use_id":null,"toolUseResult":{"stdout":"","stderr":"","interrupted":false,"backgroundTaskId":"b88","backgroundOutputPath":"C:\\Temp\\claude\\tasks\\b88.output"}}""";

        var (log, _) = await EventsOf(BackgroundBash, Result);

        var started = Assert.Single(log.Events.OfType<AgentTaskStarted>());
        Assert.Equal(("b88", "toolu_03", "Run the build", true), (started.TaskId, started.ToolUseId, started.Description, started.IsCommand));
        Assert.Equal(@"C:\Temp\claude\tasks\b88.output", Assert.Single(log.Events.OfType<ToolResult>()).OutputPath);
    }
}
