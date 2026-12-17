using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>Switching a running session's permission mode with a control request (live-switch).</summary>
public sealed class ClaudeSessionPermissionModeTests : IDisposable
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
        var session = launcher.Create(ClaudeSessionSpec.New(U, "20261210-demo-lead", @"C:\work\demo", @"C:\tools\sforge.exe"));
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

    // Waits until claude's stdin holds the count-th line, and returns that line.
    private static async Task<string> LineAsync(FakeInteractiveProcess process, int count)
    {
        var clock = Stopwatch.StartNew();
        while (Lines(process).Count < count)
        {
            if (clock.Elapsed > TimeSpan.FromSeconds(10))
            {
                throw new TimeoutException($"claude's stdin did not get line {count} within 10 s.");
            }

            await Task.Delay(20);
        }

        return Lines(process)[count - 1];
    }

    private static string RequestIdOf(string line) => JsonDocument.Parse(line).RootElement.GetProperty("request_id").GetString()!;

    private static string Success(string requestId, string mode) => new JsonObject
    {
        ["type"] = "control_response",
        ["response"] = new JsonObject
        {
            ["subtype"] = "success",
            ["request_id"] = requestId,
            ["response"] = new JsonObject { ["mode"] = mode },
        },
    }.ToJsonString();

    private static string Error(string requestId, string error) => new JsonObject
    {
        ["type"] = "control_response",
        ["response"] = new JsonObject
        {
            ["subtype"] = "error",
            ["request_id"] = requestId,
            ["error"] = error,
        },
    }.ToJsonString();

    [Fact]
    [Trait("AC", "chat-session.set-mode")]
    public async Task SetMode_WritesOneSetPermissionModeControlRequest()
    {
        var (session, _, claude) = await StartAsync();

        _ = session.SetPermissionModeAsync(PermissionMode.AcceptEdits);
        var line = await LineAsync(claude, 1);

        var requestId = RequestIdOf(line);
        Assert.False(string.IsNullOrEmpty(requestId));
        var expected = new JsonObject
        {
            ["type"] = "control_request",
            ["request_id"] = requestId,
            ["request"] = new JsonObject { ["subtype"] = "set_permission_mode", ["mode"] = "acceptEdits" },
        };
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(line)), line);
        Assert.Single(Lines(claude));
    }

    [Fact]
    [Trait("AC", "chat-session.set-mode")]
    public async Task SuccessAnswer_CompletesTheSet()
    {
        var (session, _, claude) = await StartAsync();

        var set = session.SetPermissionModeAsync(PermissionMode.AcceptEdits);
        claude.Emit(Success(RequestIdOf(await LineAsync(claude, 1)), "acceptEdits"));

        await set.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(set.IsCompletedSuccessfully);
    }

    // The conversation's line "權限模式改為「X」" comes from this event (chat-mode.pick step 3).
    [Fact]
    [Trait("AC", "chat-mode.pick")]
    public async Task SuccessAnswer_RaisesPermissionModeChanged()
    {
        var (session, log, claude) = await StartAsync();

        var set = session.SetPermissionModeAsync(PermissionMode.AcceptEdits);
        claude.Emit(Success(RequestIdOf(await LineAsync(claude, 1)), "acceptEdits"));
        await set.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(new PermissionModeChanged(U, PermissionMode.AcceptEdits), await log.WaitForAsync<PermissionModeChanged>());
    }

    [Fact]
    [Trait("AC", "chat-session.set-mode")]
    public async Task ErrorAnswer_FailsWithClaudesError()
    {
        var (session, _, claude) = await StartAsync();
        var first = session.SetPermissionModeAsync(PermissionMode.AcceptEdits);
        claude.Emit(Success(RequestIdOf(await LineAsync(claude, 1)), "acceptEdits"));
        await first.WaitAsync(TimeSpan.FromSeconds(10));

        var set = session.SetPermissionModeAsync(PermissionMode.Manual);
        var line = await LineAsync(claude, 2);
        Assert.Equal("manual", JsonDocument.Parse(line).RootElement.GetProperty("request").GetProperty("mode").GetString());
        claude.Emit(Error(RequestIdOf(line), "nope"));

        var failed = await Assert.ThrowsAsync<PermissionModeException>(() => set.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal("nope", failed.Reason);
    }

    [Fact]
    [Trait("AC", "chat-session.set-mode")]
    public async Task NoAnswerFor10Seconds_FailsWithATimeout()
    {
        var (session, _, claude) = await StartAsync();

        var set = session.SetPermissionModeAsync(PermissionMode.Auto);
        await LineAsync(claude, 1);

        // Let the session arm its 10 s wait (real time), then move the simulated clock.
        await Task.Delay(300);
        _time.Advance(TimeSpan.FromSeconds(9.9));
        await Task.Delay(300);
        Assert.False(set.IsCompleted);

        _time.Advance(TimeSpan.FromSeconds(0.1));
        var failed = await Assert.ThrowsAsync<PermissionModeException>(() => set.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.False(string.IsNullOrWhiteSpace(failed.Reason));
    }

    [Fact]
    [Trait("AC", "chat-session.set-mode")]
    public async Task SessionNotStarted_FailsAtOnce_WithoutAProcess()
    {
        var (session, _) = Create();

        // No simulated time passes: the failure cannot be the 10 s timeout.
        await Assert.ThrowsAsync<PermissionModeException>(() => session.SetPermissionModeAsync(PermissionMode.Manual).WaitAsync(TimeSpan.FromSeconds(5)));

        Assert.Empty(_starter.Processes);
    }

    [Fact]
    [Trait("AC", "chat-session.set-mode")]
    public async Task EndedSession_FailsAtOnce_WithoutWriting()
    {
        var (session, log, claude) = await StartAsync();
        claude.Exit(0);
        await log.WaitForAsync<SessionEnded>();
        await session.Completion;

        await Assert.ThrowsAsync<PermissionModeException>(() => session.SetPermissionModeAsync(PermissionMode.Manual).WaitAsync(TimeSpan.FromSeconds(5)));

        Assert.Empty(claude.StdinText);
    }
}
