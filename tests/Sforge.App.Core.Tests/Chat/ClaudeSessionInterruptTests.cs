using System.Text.Json;
using System.Text.Json.Nodes;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>Interrupting a turn ends it and keeps claude (stop-behavior, interrupt-works).</summary>
public sealed class ClaudeSessionInterruptTests : IDisposable
{
    private static readonly Guid Id = Guid.Parse("e350fa78-393d-48a7-9663-b1041e57eb25");

    private readonly string _dataRoot = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dataRoot))
        {
            Directory.Delete(_dataRoot, recursive: true);
        }
    }

    private (IClaudeSession Session, FakeInteractiveProcessStarter Starter, EventLog<ChatEvent> Log) Create()
    {
        var starter = new FakeInteractiveProcessStarter();
        var launcher = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", @"C:\apps\sforge-app.exe", _dataRoot),
            starter,
            new FakeEnvironmentSource(ClaudeProcessEnvironmentTests.DesktopEnvironment(insideClaudeCode: false), ClaudeProcessEnvironmentTests.RegistryNames),
            new FakePermissionRegistry("pipe"),
            TimeProvider.System);
        var session = launcher.Create(ClaudeSessionSpec.New(Id, "demo-lead", @"C:\work\demo", @"C:\tools\sforge.exe"));
        var log = new EventLog<ChatEvent>();
        session.EventReceived += (_, e) => log.Add(e);
        return (session, starter, log);
    }

    private static string Result(string subtype, bool isError, string? text) => new JsonObject
    {
        ["type"] = "result",
        ["subtype"] = subtype,
        ["is_error"] = isError,
        ["result"] = text,
        ["total_cost_usd"] = 0.01m,
    }.ToJsonString();

    private static List<JsonElement> Lines(FakeInteractiveProcess process) =>
        [.. process.StdinText.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonDocument.Parse(l).RootElement)];

    private static List<JsonElement> Interrupts(FakeInteractiveProcess process) =>
        [.. Lines(process).Where(l => l.GetProperty("type").GetString() == "control_request")];

    [Fact]
    [Trait("AC", "chat-session.interrupt")]
    public async Task Interrupt_WritesOneControlRequest_WithANewIdEachTime()
    {
        var (session, starter, _) = Create();
        await session.StartAsync();
        var process = Assert.Single(starter.Processes);

        await session.InterruptAsync();
        await session.InterruptAsync();

        var requests = Interrupts(process);
        Assert.Equal(2, requests.Count);
        Assert.All(requests, r => Assert.Equal("interrupt", r.GetProperty("request").GetProperty("subtype").GetString()));
        var ids = requests.Select(r => r.GetProperty("request_id").GetString()).ToList();
        Assert.All(ids, id => Assert.False(string.IsNullOrEmpty(id)));
        Assert.Equal(2, ids.Distinct().Count());
    }

    [Fact]
    [Trait("AC", "chat-session.interrupt")]
    public async Task InterruptedTurn_SaysSo_AndTheProcessTakesTheNextMessage()
    {
        var (session, starter, log) = Create();
        await session.StartAsync();
        var process = Assert.Single(starter.Processes);
        await session.SendAsync("count");

        await session.InterruptAsync();
        process.Emit("""{"type":"control_response","response":{"subtype":"success","request_id":"r"}}""");
        process.Emit(Result("error_during_execution", isError: true, text: null));
        var stopped = await log.WaitForAsync<TurnCompleted>();

        Assert.True(stopped.Interrupted);
        Assert.False(process.HasExited);
        Assert.False(session.Completion.IsCompleted);

        await session.SendAsync("go on");
        process.Emit(Result("success", isError: false, text: "after"));
        var next = await log.WaitForAsync<TurnCompleted>(t => t.Result == "after");

        Assert.False(next.Interrupted);
        Assert.Equal(2, Lines(process).Count(l => l.GetProperty("type").GetString() == "user"));
    }

    [Fact]
    [Trait("AC", "chat-session.interrupt")]
    public async Task TurnThatFailsOnItsOwn_IsNotInterrupted()
    {
        var (session, starter, log) = Create();
        await session.StartAsync();
        await session.SendAsync("count");

        Assert.Single(starter.Processes).Emit(Result("error_during_execution", isError: true, text: null));

        Assert.False((await log.WaitForAsync<TurnCompleted>()).Interrupted);

        // Without this the test would also pass on a session that cannot interrupt at all.
        await session.InterruptAsync();
        Assert.Single(Interrupts(starter.Processes[0]));
    }

    [Fact]
    [Trait("AC", "chat-session.interrupt")]
    public async Task Interrupt_WithoutAProcess_WritesNothing_AndDoesNotThrow()
    {
        var (session, starter, log) = Create();

        await session.InterruptAsync();
        Assert.Empty(starter.Processes);

        await session.StartAsync();
        var process = Assert.Single(starter.Processes);
        process.Exit(0);
        await log.WaitForAsync<SessionEnded>();
        await session.Completion;
        await session.InterruptAsync();

        Assert.Empty(process.StdinText);
    }
}
