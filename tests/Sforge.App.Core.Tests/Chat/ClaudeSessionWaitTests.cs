using Sforge.App.Core.Chat;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>What one session says about calls and waits in the orders of lines that the acceptance cases do not name.</summary>
public sealed class ClaudeSessionWaitTests : IDisposable
{
    private const string Agent = """{"task_id":"a1","task_type":"local_agent","subagent_type":"sforge:implementer","description":"Fix it","start_time":1798365892295}""";
    private const string First = """{"task_id":"b1","task_type":"local_bash","description":"Run the tests","start_time":1798365893926,"parent_task_id":"a1"}""";
    private const string Second = """{"task_id":"b2","task_type":"local_bash","description":"Build the app","start_time":1798365894926,"parent_task_id":"a1"}""";
    private const string Nested = """{"task_id":"a2","task_type":"local_agent","owned_by_subagent":true,"subagent_type":"Explore","description":"Look","start_time":1798365893926,"parent_task_id":"a1"}""";

    private static readonly Guid U = Guid.Parse("f09a2266-4af6-4cb0-afaa-3beca434937f");

    private readonly string _dataRoot = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dataRoot))
        {
            Directory.Delete(_dataRoot, recursive: true);
        }
    }

    private static string Tasks(string? waiting, params string[] tasks) =>
        $$"""{"type":"system","subtype":"background_tasks_changed","tasks":[{{string.Join(",", tasks)}}]{{(waiting is null ? string.Empty : $",\"waiting_task_ids\":[\"{waiting}\"]")}}}""";

    private static string Started(string call) =>
        $$"""{"type":"system","subtype":"task_started","task_id":"a1","tool_use_id":"{{call}}","description":"Fix it","subagent_type":"sforge:implementer","is_backgrounded":true,"task_type":"local_agent"}""";

    private static string Notified(string task, string call, string status = "completed") =>
        $$"""{"type":"system","subtype":"task_notification","task_id":"{{task}}","tool_use_id":"{{call}}","status":"{{status}}"}""";

    // The calls that ended with their status, and what the subagents waited for after every change ("-": it works).
    private async Task<(string[] Ended, string[] Waits)> Read(params string[] lines)
    {
        var starter = new FakeInteractiveProcessStarter();
        var launcher = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", @"C:\apps\sforge-app\sforge-app.exe", _dataRoot),
            starter,
            new FakeEnvironmentSource(ClaudeProcessEnvironmentTests.DesktopEnvironment(insideClaudeCode: true), ClaudeProcessEnvironmentTests.RegistryNames),
            new FakePermissionRegistry("sforge-app-permission-781"),
            TimeProvider.System);
        var session = launcher.Create(ClaudeSessionSpec.New(U, "a-lead", @"C:\work\repo", @"C:\tools\sforge.exe"));
        var log = new EventLog<ChatEvent>();
        session.EventReceived += (_, e) => log.Add(e);
        await session.StartAsync();
        foreach (var line in lines)
        {
            starter.Last.Emit(line);
        }

        starter.Last.Exit(0);
        await log.WaitForAsync<SessionEnded>();
        return (
            [.. log.Events.OfType<SubagentEnded>().Select(e => $"{e.ToolUseId} {e.Status}")],
            [.. log.Events.OfType<SubagentsChanged>().Select(c => string.Join(",", c.Running.Select(r => r.WaitsFor ?? "-")))]);
    }

    [Fact]
    public async Task AMessageToAWaitingSubagent_EndsTheRowItWaitedOn()
    {
        var (ended, waits) = await Read(
            Tasks(null, Agent), Started("A"), Tasks(null, Agent, First), Notified("a1", "A"), Tasks("a1", First),
            Tasks(null, First, Agent), Started("S"));

        Assert.Equal(["A completed"], ended);
        Assert.Equal(["-", "Run the tests", "-"], waits);
    }

    [Fact]
    public async Task TheOldestCommandThatStillRuns_IsTheOneWaitedFor()
    {
        var (ended, waits) = await Read(
            Tasks(null, Agent), Started("A"), Tasks(null, Agent, Second, First), Notified("a1", "A"), Tasks("a1", First, Second),
            Notified("b1", "B"), Tasks("a1", Second), Notified("b2", "C"), Tasks("a1"));

        Assert.Empty(ended);
        Assert.Equal(["-", "Run the tests", "Build the app"], waits);
    }

    [Fact]
    public async Task ASubagentThatIsStoppedWhileItWorks_Ends_AlsoWhenItsCommandIsStillListed()
    {
        var (ended, waits) = await Read(
            Tasks(null, Agent), Started("A"), Tasks(null, Agent, First), Notified("a1", "A", "stopped"), Tasks(null, First), Tasks(null));

        Assert.Equal(["A stopped"], ended);
        Assert.Equal(["-", ""], waits);
    }

    [Fact]
    public async Task ASubagentThatWaitsForItsOwnSubagent_GoesOn_WithoutACommandToName()
    {
        var (ended, waits) = await Read(
            Tasks(null, Agent), Started("A"), Tasks(null, Agent, Nested), Notified("a1", "A"), Tasks("a1", Nested));

        Assert.Empty(ended);
        Assert.Equal(["-"], waits);
    }

    [Fact]
    public async Task WithoutTheWaitingIds_AWaitThatEnds_KeepsWhatTheSubagentReported()
    {
        var (ended, waits) = await Read(
            Tasks(null, Agent), Started("A"), Tasks(null, Agent, First), Notified("a1", "A"), Tasks(null, First), Notified("b1", "B"), Tasks(null));

        Assert.Equal(["A completed"], ended);
        Assert.Equal(["-", "Run the tests", ""], waits);
    }
}
