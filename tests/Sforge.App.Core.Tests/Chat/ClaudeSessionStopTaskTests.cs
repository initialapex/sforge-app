using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>Stopping one task of a running session with a control request, as stop_probe.txt showed.</summary>
public sealed class ClaudeSessionStopTaskTests : IDisposable
{
    private static readonly Guid U = Guid.Parse("e350fa78-393d-48a7-9663-b1041e57eb25");

    private readonly string _dataRoot = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new();
    private readonly FakeInteractiveProcessStarter _starter = new();

    public void Dispose()
    {
        if (Directory.Exists(_dataRoot))
        {
            Directory.Delete(_dataRoot, recursive: true);
        }
    }

    private (IClaudeSession Session, EventLog<ChatEvent> Log) Create()
    {
        var launcher = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", @"C:\apps\sforge-app.exe", _dataRoot),
            _starter,
            new FakeEnvironmentSource(ClaudeProcessEnvironmentTests.DesktopEnvironment(insideClaudeCode: false), ClaudeProcessEnvironmentTests.RegistryNames),
            new FakePermissionRegistry("pipe"),
            _time);
        var session = launcher.Create(ClaudeSessionSpec.New(U, "20261228-demo-lead", @"C:\work\demo", @"C:\tools\sforge.exe"));
        var log = new EventLog<ChatEvent>();
        session.EventReceived += (_, e) => log.Add(e);
        return (session, log);
    }

    private async Task<(IClaudeSession Session, EventLog<ChatEvent> Log, FakeInteractiveProcess Claude)> StartAsync()
    {
        var (session, log) = Create();
        await session.StartAsync();
        return (session, log, Assert.Single(_starter.Processes));
    }

    private static List<string> Lines(FakeInteractiveProcess process) =>
        [.. process.StdinText.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r'))];

    // The first line that claude's stdin gets.
    private static async Task<string> LineAsync(FakeInteractiveProcess process)
    {
        var clock = Stopwatch.StartNew();
        while (Lines(process).Count < 1)
        {
            if (clock.Elapsed > TimeSpan.FromSeconds(10))
            {
                throw new TimeoutException("claude's stdin did not get a line within 10 s.");
            }

            await Task.Delay(20);
        }

        return Lines(process)[0];
    }

    private static string Answer(string requestLine, string? error)
    {
        var response = new JsonObject
        {
            ["subtype"] = error is null ? "success" : "error",
            ["request_id"] = JsonDocument.Parse(requestLine).RootElement.GetProperty("request_id").GetString(),
        };
        response[error is null ? "response" : "error"] = error is null ? new JsonObject() : error;
        return new JsonObject { ["type"] = "control_response", ["response"] = response }.ToJsonString();
    }

    [Fact]
    [Trait("AC", "quiet.stop-subagent")]
    public async Task Stop_WritesOneStopTaskRequest_AndEndsWithClaudesAnswer()
    {
        var (session, _, claude) = await StartAsync();

        var stop = session.StopTaskAsync("ad7b34b06ab0b1a82");
        var line = await LineAsync(claude);

        var expected = new JsonObject
        {
            ["type"] = "control_request",
            ["request_id"] = JsonDocument.Parse(line).RootElement.GetProperty("request_id").GetString(),
            ["request"] = new JsonObject { ["subtype"] = "stop_task", ["task_id"] = "ad7b34b06ab0b1a82" },
        };
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(line)), line);
        Assert.False(stop.IsCompleted);

        claude.Emit(Answer(line, null));
        await stop.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Single(Lines(claude));
    }

    [Fact]
    [Trait("AC", "quiet.stop-subagent")]
    public async Task ClaudesError_IsTheReason()
    {
        var (session, _, claude) = await StartAsync();

        var stop = session.StopTaskAsync("gone");
        claude.Emit(Answer(await LineAsync(claude), "No task found with ID: gone"));

        var failed = await Assert.ThrowsAsync<StopTaskException>(() => stop.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal("No task found with ID: gone", failed.Reason);
    }

    [Fact]
    [Trait("AC", "quiet.stop-subagent")]
    public async Task NoAnswerFor10Seconds_Fails()
    {
        var (session, _, claude) = await StartAsync();

        var stop = session.StopTaskAsync("a1");
        await LineAsync(claude);

        // Let the session arm its wait in real time, then move the simulated clock.
        await Task.Delay(300);
        _time.Advance(TimeSpan.FromSeconds(9.9));
        await Task.Delay(300);
        Assert.False(stop.IsCompleted);

        _time.Advance(TimeSpan.FromSeconds(0.1));
        var failed = await Assert.ThrowsAsync<StopTaskException>(() => stop.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.False(string.IsNullOrWhiteSpace(failed.Reason));
    }

    [Fact]
    [Trait("AC", "quiet.stop-subagent")]
    public async Task WithoutARunningClaude_ItFailsAtOnce_AndWritesNothing()
    {
        var (never, _) = Create();
        await Assert.ThrowsAsync<StopTaskException>(() => never.StopTaskAsync("a1").WaitAsync(TimeSpan.FromSeconds(5)));

        var (session, log, claude) = await StartAsync();
        claude.Exit(0);
        await log.WaitForAsync<SessionEnded>();
        await session.Completion;
        await Assert.ThrowsAsync<StopTaskException>(() => session.StopTaskAsync("a1").WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Empty(claude.StdinText);
    }
}
