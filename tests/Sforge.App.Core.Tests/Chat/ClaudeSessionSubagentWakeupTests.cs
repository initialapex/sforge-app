using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>
/// The cron jobs of a subagent: claude 2.1.358 prints their results as text only, without the <c>tool_use_result</c> that a
/// lead's have (track-scheduled-wakeups decision).
/// </summary>
public sealed class ClaudeSessionSubagentWakeupTests : IDisposable
{
    private static readonly Guid Id = Guid.Parse("7a1c0000-0000-4000-8000-00000000f002");

    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 29, 15, 20, 0, TimeSpan.Zero));

    public ClaudeSessionSubagentWakeupTests() =>
        _time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(8), "test", "test"));

    public void Dispose()
    {
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    // What the session raised for one call of a subagent with this result text.
    private async Task<IReadOnlyList<ChatEvent>> EventsOf(string tool, string text, bool isError = false)
    {
        var starter = new FakeInteractiveProcessStarter();
        var session = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", @"C:\apps\sforge-app.exe", _data),
            starter,
            new FakeEnvironmentSource(ClaudeProcessEnvironmentTests.DesktopEnvironment(insideClaudeCode: false), ClaudeProcessEnvironmentTests.RegistryNames),
            new FakePermissionRegistry("sforge-app-permission-3"),
            _time).Create(ClaudeSessionSpec.New(Id, "demo-lead", @"C:\work", @"C:\tools\sforge.exe"));
        var log = new EventLog<ChatEvent>();
        session.EventReceived += (_, e) => log.Add(e);
        await session.StartAsync();
        starter.Last.Emit($$$"""{"type":"assistant","parent_tool_use_id":"toolu_agent","message":{"content":[{"type":"tool_use","id":"toolu_1","name":"{{{tool}}}","input":{}}]}}""");
        starter.Last.Emit($$$"""{"type":"user","parent_tool_use_id":"toolu_agent","message":{"role":"user","content":[{"type":"tool_result","tool_use_id":"toolu_1","content":"{{{text}}}","is_error":{{{(isError ? "true" : "false")}}}}]}}""");
        starter.Last.Exit(0);
        await log.WaitForAsync<SessionEnded>();
        return [.. log.Events.Where(e => e is WakeupScheduled or WakeupCancelled)];
    }

    [Fact]
    [Trait("AC", "idle-stop.scheduled-wakeup")]
    public async Task ARepeatingJob_IsPlannedUntilItIsCancelled()
    {
        var planned = Assert.IsType<WakeupScheduled>(Assert.Single(await EventsOf(
            "CronCreate", "Scheduled recurring job 6455e82e (Every hour at :07). Next run: Dec 30 12:19am. Session-only (not written to disk, dies when Claude exits). Auto-expires after 30 days. Use CronDelete to cancel sooner.")));
        Assert.Equal(("6455e82e", true), (planned.Id, planned.Repeats));

        Assert.Equal([new WakeupCancelled(Id, "6455e82e")], await EventsOf("CronDelete", "Cancelled job 6455e82e."));
        Assert.Empty(await EventsOf("CronDelete", "<tool_use_error>No scheduled job with id 'nope1234'</tool_use_error>", isError: true));
    }

    [Theory]
    [Trait("AC", "idle-stop.scheduled-wakeup")]
    [InlineData("Dec 30 9:08am", "2026-12-30T09:08:00+08:00")]
    [InlineData("Jan 2 12:19am", "2027-01-02T00:19:00+08:00")]
    public async Task AOneTimeJob_IsPlannedForItsTime(string next, string at) =>
        Assert.Equal(
            [new WakeupScheduled(Id, "25a8f65d", DateTimeOffset.Parse(at, System.Globalization.CultureInfo.InvariantCulture), false)],
            await EventsOf("CronCreate", $"Scheduled one-shot task 25a8f65d (8 9 30 12 *). Next run: {next}. Session-only (not written to disk, dies when Claude exits). It will fire once then auto-delete."));

    [Theory]
    [Trait("AC", "idle-stop.scheduled-wakeup")]
    [InlineData("Scheduled one-shot task 25a8f65d (8 9 30 12 *). Next run: tomorrow. Session-only.")]
    [InlineData("Planned.")]
    public async Task AJobWhoseTimeIsUnreadable_CountsAsRepeating(string text) =>
        Assert.True(Assert.IsType<WakeupScheduled>(Assert.Single(await EventsOf("CronCreate", text))).Repeats);
}
