using Sforge.App.Core.Chat;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>claude's rate_limit_event, as claude 2.1.357 wrote it when a local server refused the call with a usage limit.</summary>
public sealed class ClaudeSessionUsageLimitTests : IDisposable
{
    private static readonly Guid U = Guid.Parse("e350fa78-393d-48a7-9663-b1041e57eb25");

    private readonly string _dataRoot = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dataRoot))
        {
            Directory.Delete(_dataRoot, recursive: true);
        }
    }

    [Fact]
    [Trait("AC", "waiting-truth.usage-limit")]
    public async Task ARejectedLimit_IsRaisedWithItsNameAndReset_AnAllowedOneIsNot()
    {
        var starter = new FakeInteractiveProcessStarter();
        var log = new EventLog<ChatEvent>();
        var environment = new FakeEnvironmentSource(
            ClaudeProcessEnvironmentTests.DesktopEnvironment(insideClaudeCode: true), ClaudeProcessEnvironmentTests.RegistryNames);
        var launcher = new ClaudeSessionLauncher(
            new ClaudeLaunchSettings("claude", @"C:\apps\sforge-app\sforge-app.exe", _dataRoot), starter, environment, new FakePermissionRegistry("limit-pipe"), TimeProvider.System);
        var session = launcher.Create(ClaudeSessionSpec.New(U, "lead", @"C:\work\repo", @"C:\tools\sforge.exe"));
        session.EventReceived += (_, e) => log.Add(e);
        await session.StartAsync();

        starter.Last.Emit("""{"type":"rate_limit_event","rate_limit_info":{"status":"allowed","resetsAt":1798045396,"rateLimitType":"five_hour"},"session_id":"e350fa78-393d-48a7-9663-b1041e57eb25"}""");
        starter.Last.Emit("""{"type":"rate_limit_event","rate_limit_info":{"status":"rejected","resetsAt":1798045396,"rateLimitType":"five_hour","overageStatus":"rejected","overageDisabledReason":"org_level_disabled","isUsingOverage":false},"session_id":"e350fa78-393d-48a7-9663-b1041e57eb25"}""");
        starter.Last.Emit("""{"type":"rate_limit_event","rate_limit_info":{"status":"rejected","rateLimitType":"seven_day"},"session_id":"e350fa78-393d-48a7-9663-b1041e57eb25"}""");
        starter.Last.Exit(0);
        await log.WaitForAsync<SessionEnded>();

        Assert.Equal(
            [new UsageLimitReached(U, "five_hour", DateTimeOffset.FromUnixTimeSeconds(1798045396)), new UsageLimitReached(U, "seven_day", null)],
            log.Events.OfType<UsageLimitReached>());
    }
}
