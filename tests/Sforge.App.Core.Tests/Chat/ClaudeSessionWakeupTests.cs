using System.Text.Json;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>
/// What claude keeps only in its process: the wakeups its agents planned, read from the results of their tools as claude
/// 2.1.358 printed them, and the rules of the session, which a resume hands back on the command line.
/// </summary>
public sealed class ClaudeSessionWakeupTests : IDisposable
{
    private static readonly Guid Id = Guid.Parse("7a1c0000-0000-4000-8000-00000000f001");
    private static readonly DateTimeOffset At = DateTimeOffset.FromUnixTimeMilliseconds(1798538880000);

    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeInteractiveProcessStarter _starter = new();

    public void Dispose()
    {
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    private IClaudeSession Create(ClaudeSessionSpec spec) => new ClaudeSessionLauncher(
        new ClaudeLaunchSettings("claude", @"C:\apps\sforge-app.exe", _data),
        _starter,
        new FakeEnvironmentSource(ClaudeProcessEnvironmentTests.DesktopEnvironment(insideClaudeCode: false), ClaudeProcessEnvironmentTests.RegistryNames),
        new FakePermissionRegistry("sforge-app-permission-2"),
        TimeProvider.System).Create(spec);

    private static ClaudeSessionSpec Spec => ClaudeSessionSpec.New(Id, "demo-lead", @"C:\work", @"C:\tools\sforge.exe");

    // A call of the tool and its result.
    private static string[] Call(string tool, object input, string result, bool isError = false)
    {
        var call = "toolu_" + Guid.NewGuid().ToString("N");
        return
        [
            JsonSerializer.Serialize(new { type = "assistant", parent_tool_use_id = (string?)null, message = new { content = new[] { new { type = "tool_use", id = call, name = tool, input } } } }),
            $$"""{"type":"user","parent_tool_use_id":null,"message":{"role":"user","content":[{"type":"tool_result","tool_use_id":"{{call}}","content":"x","is_error":{{(isError ? "true" : "false")}}}]},"tool_use_result":{{result}}}""",
        ];
    }

    private async Task<IReadOnlyList<ChatEvent>> EventsOf(params string[][] calls)
    {
        var session = Create(Spec);
        var log = new EventLog<ChatEvent>();
        session.EventReceived += (_, e) => log.Add(e);
        await session.StartAsync();
        foreach (var line in calls.SelectMany(c => c))
        {
            _starter.Last.Emit(line);
        }

        _starter.Last.Exit(0);
        await log.WaitForAsync<SessionEnded>();
        return [.. log.Events.Where(e => e is WakeupScheduled or WakeupCancelled)];
    }

    [Fact]
    [Trait("AC", "idle-stop.scheduled-wakeup")]
    public async Task PlannedWakeups_AreRaisedWithTheirTime()
    {
        var events = await EventsOf(
            Call("ScheduleWakeup", new { delaySeconds = 60 }, """{"scheduledFor":1798538880000,"clampedDelaySeconds":60,"wasClamped":false}"""),
            Call("CronCreate", new { cron = "8 18 29 12 *", recurring = false }, """{"id":"2e242696","recurring":false,"durable":false,"nextFireAt":1798538880000}"""),
            Call("CronCreate", new { cron = "7 * * * *", recurring = true }, """{"id":"e0e5c14f","recurring":true,"durable":false,"nextFireAt":1798538880000.4126}"""));

        Assert.Equal(
            [new WakeupScheduled(Id, null, At, false), new WakeupScheduled(Id, "2e242696", At, false), new WakeupScheduled(Id, "e0e5c14f", At, true)],
            events);
    }

    [Fact]
    [Trait("AC", "idle-stop.scheduled-wakeup")]
    public async Task CancelledWakeups_AreRaised_AndAFailedCallIsNone()
    {
        var events = await EventsOf(
            Call("CronDelete", new { id = "nope1234" }, "\"Error: No scheduled job with id 'nope1234'\"", isError: true),
            Call("CronDelete", new { id = "e0e5c14f" }, """{"id":"e0e5c14f"}"""),
            Call("ScheduleWakeup", new { stop = true }, """{"scheduledFor":0,"clampedDelaySeconds":0,"wasClamped":false,"stopped":true,"cancelledWakeups":1}"""));

        Assert.Equal([new WakeupCancelled(Id, "e0e5c14f"), new WakeupCancelled(Id, null)], events);
    }

    [Fact]
    [Trait("AC", "idle-stop.keeps-settings")]
    public async Task TheRulesOfTheSession_AreOnTheCommandLine()
    {
        await Create(Spec with { AllowedRules = [new SessionRule("Bash", "mkdir *"), new SessionRule("WebSearch", null)] }).StartAsync();

        var arguments = _starter.Requests[^1].Arguments.ToList();
        var at = arguments.IndexOf("--allowedTools");
        Assert.True(at >= 0, "no --allowedTools");
        Assert.Equal(["Bash(mkdir *)", "WebSearch"], arguments.Skip(at + 1).Take(2));

        await Create(Spec).StartAsync();
        Assert.DoesNotContain("--allowedTools", _starter.Requests[^1].Arguments);
    }
}
