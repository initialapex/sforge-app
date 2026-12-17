using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Cli;

/// <summary>
/// <c>req show</c> and <c>verify list</c> against the JSON that sforge 0.3.0-alpha1 printed for a fixture workshop
/// (Data/*.json; only the fixture repository's folder was replaced by C:\work\repo).
/// </summary>
public sealed class SforgeCliDetailsTests
{
    private const string Exe = @"C:\t\sforge.exe";
    private const string Worktree = @"C:\work\repo\wt\20261211-demo";
    private const string NotInWorkshop = """
        { "exitCode": 1, "message": "C:\\work\\repo is not inside a workshop. Run this in a task worktree (sforge list shows them).", "data": null }
        """;

    private static readonly DateTimeOffset Plus8 = new(2026, 12, 11, 0, 0, 0, TimeSpan.FromHours(8));

    private readonly FakeProcessRunner _runner = new();

    private SforgeCli Cli => new(Exe, _runner, TimeSpan.FromSeconds(30));

    private static string Data(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cli", "Data", name));

    private static bool Is(ProcessRequest r, string command) => r.FileName == Exe && r.Arguments.Count > 0 && r.Arguments[0] == command;

    [Fact]
    [Trait("AC", "cli.req-show")]
    public async Task ReqShow_RunsInTheWorktree_WithoutRepo()
    {
        _runner.On(r => Is(r, "req"), FakeProcessRunner.Exited(0, Data("req-show.json")));

        var result = await Cli.ReqShowAsync(Worktree);

        Assert.Equal(CliStatus.Ok, result.Status);
        var request = Assert.Single(_runner.Requests);
        Assert.Equal(["req", "show", "--json"], request.Arguments);
        Assert.Equal(Worktree, request.WorkingDirectory);
    }

    [Fact]
    [Trait("AC", "cli.req-show")]
    public async Task ReqShow_MapsPathFrontmatterAndGoal()
    {
        _runner.On(r => Is(r, "req"), FakeProcessRunner.Exited(0, Data("req-show.json")));

        var req = (await Cli.ReqShowAsync(Worktree)).Value!;

        Assert.Equal(@"C:\work\repo\wt\20261211-demo\.sforge\req.md", req.Path);
        Assert.Equal("20261211-demo", req.Frontmatter["id"]);
        Assert.Equal("Demo workshop", req.Frontmatter["title"]);
        Assert.Equal("spec", req.Frontmatter["phase"]);
        Assert.Equal("1", req.Frontmatter["sforge-req"]);
        Assert.Equal("Refresh the device list after a reconnect.", req.Goal);
    }

    [Fact]
    [Trait("AC", "cli.req-show")]
    public async Task ReqShow_MapsDecisions_WithSourceAndFields()
    {
        _runner.On(r => Is(r, "req"), FakeProcessRunner.Exited(0, Data("req-show.json")));

        var req = (await Cli.ReqShowAsync(Worktree)).Value!;

        Assert.Equal(["refresh-trigger", "list-order"], req.Decisions.Select(d => d.Name));
        var trigger = req.Decisions[0];
        Assert.Equal("The list refreshes when DeviceService raises Reconnected.", trigger.Decision);
        Assert.Equal("The service already knows the connection state.", trigger.Why);
        Assert.Equal("developer", trigger.By);
        Assert.Equal(".sforge/scratch/probe.log", trigger.Evidence);
        Assert.Equal(
            new ReqSource("20261211-0042-refresh#20261210164202774-9bc578", "20261211-0042-refresh", "20261210164202774-9bc578", null),
            trigger.Source);
        Assert.Equal("developer", trigger.Fields["by"]);
        Assert.Equal("20261211-0042-refresh#20261210164202774-9bc578", trigger.Fields["source"]);
        Assert.Equal(5, trigger.Fields.Count);

        var order = req.Decisions[1];
        Assert.Null(order.Why);
        Assert.Null(order.Evidence);
        Assert.Equal("agent", order.By);
        Assert.Equal("20261211-0042-missing", order.Source!.Thread);
        Assert.Equal("the thread '20261211-0042-missing' does not exist in .sforge/threads.", order.Source.Problem);
    }

    [Fact]
    [Trait("AC", "cli.req-show")]
    public async Task ReqShow_MapsAcceptanceCases_WithSteps()
    {
        _runner.On(r => Is(r, "req"), FakeProcessRunner.Exited(0, Data("req-show.json")));

        var req = (await Cli.ReqShowAsync(Worktree)).Value!;

        Assert.Equal(
            ["device-list.reconnect-refresh", "device-list.order", "device-list.offline-look"],
            req.Acceptance.Select(c => c.Id));
        var reconnect = req.Acceptance[0];
        Assert.Equal("auto", reconnect.Level);
        Assert.Equal("no", reconnect.Review);
        Assert.Equal("One simulated device is connected.", reconnect.Given);
        Assert.Equal(
            [
                "Disconnect the device -> the list shows it as Offline.",
                "Reconnect it -> within 2 seconds the list shows it as Online, and the selection is kept.",
            ],
            reconnect.Steps);
        Assert.Equal("DeviceListTests.Reconnect_RefreshesDeviceList", reconnect.Evidence);
        Assert.Equal("auto", reconnect.Fields["level"]);

        var order = req.Acceptance[1];
        Assert.Null(order.Review);
        Assert.Null(order.Evidence);
        Assert.Equal(["Connect B, then A -> B is first."], order.Steps);

        var look = req.Acceptance[2];
        Assert.Equal("manual", look.Level);
        Assert.Equal("needed", look.Review);
        Assert.Null(look.Given);
    }

    [Fact]
    [Trait("AC", "cli.req-show")]
    public async Task ReqShow_MapsOpenEntries_WithOptionsAndAfter()
    {
        _runner.On(r => Is(r, "req"), FakeProcessRunner.Exited(0, Data("req-show.json")));

        var req = (await Cli.ReqShowAsync(Worktree)).Value!;

        Assert.Equal(["offline-detection", "offline-timeout"], req.Open.Select(o => o.Name));
        var detection = req.Open[0];
        Assert.Equal("How does the program decide that a device is Offline?", detection.Question);
        Assert.Equal(["no heartbeat for a while", "the driver's disconnect event"], detection.Options);
        Assert.Equal("no heartbeat for a while", detection.Recommend);
        Assert.Equal("The driver raises disconnect only for USB devices.", detection.Why);
        Assert.Null(detection.Evidence);
        Assert.Null(detection.After);
        Assert.Null(detection.Source);

        var timeout = req.Open[1];
        Assert.Equal(["10 s", "30 s", "60 s"], timeout.Options);
        Assert.Equal("30 s", timeout.Recommend);
        Assert.Equal("heartbeat.log", timeout.Evidence);
        Assert.Equal("offline-detection", timeout.After);
        Assert.Equal("10 s | 30 s | 60 s", timeout.Fields["options"]);
    }

    [Fact]
    [Trait("AC", "cli.req-show")]
    public async Task ReqShow_MapsProgress()
    {
        _runner.On(r => Is(r, "req"), FakeProcessRunner.Exited(0, Data("req-show.json")));

        var progress = (await Cli.ReqShowAsync(Worktree)).Value!.Progress;

        Assert.Equal(
            [
                new StepView("1", 0, "done", "Run phase `start`.", null),
                new StepView("1.1", 1, "done", "Start the workshop.", null),
                new StepView("1.2", 1, "na", "Write Goal.", "n/a: Goal came with the request"),
                new StepView("2", 0, "doing", "Read the code.", "waiting for the driver source"),
                new StepView("3", 0, "todo", "Write the acceptance cases.", null),
            ],
            progress.Steps);
        Assert.Equal("2", progress.Next);
        Assert.Equal(3, progress.Closed);
        Assert.Equal(5, progress.Total);
    }

    [Fact]
    [Trait("AC", "cli.req-show")]
    public async Task ReqShow_ExitCode1_FailsWithTheMessage()
    {
        _runner.On(r => Is(r, "req"), FakeProcessRunner.Exited(1, NotInWorkshop));

        var result = await Cli.ReqShowAsync(@"C:\work\repo");

        Assert.Equal(CliStatus.Failed, result.Status);
        Assert.Null(result.Value);
        Assert.Equal(@"C:\work\repo is not inside a workshop. Run this in a task worktree (sforge list shows them).", result.Message);
    }

    [Fact]
    [Trait("AC", "cli.req-show")]
    public async Task ReqShow_OnAnExeWithoutReq_IsTooOld()
    {
        // sforge 0.2.0 prints this on stdout and exits 64.
        _runner.On(r => Is(r, "req"), FakeProcessRunner.Exited(64, "Unknown command 'req'.\nRun 'sforge help' for the commands.\n"));

        var result = await Cli.ReqShowAsync(Worktree);

        Assert.Equal(CliStatus.TooOld, result.Status);
        Assert.Null(result.Value);
    }

    [Fact]
    [Trait("AC", "cli.verify-list")]
    public async Task VerifyList_RunsInTheWorktree_AndMapsHeadAndSummary()
    {
        _runner.On(r => Is(r, "verify"), FakeProcessRunner.Exited(0, Data("verify-list.json")));

        var result = await Cli.VerifyListAsync(Worktree);

        Assert.Equal(CliStatus.Ok, result.Status);
        var request = Assert.Single(_runner.Requests);
        Assert.Equal(["verify", "list", "--json"], request.Arguments);
        Assert.Equal(Worktree, request.WorkingDirectory);
        var list = result.Value!;
        Assert.Equal("f9706e0ecc702998bc56f73c9b5d5c69d835b726", list.Head);
        Assert.Equal(new VerifySummary(3, 1, 1, 0, 1, 0), list.Summary);
    }

    [Fact]
    [Trait("AC", "cli.verify-list")]
    public async Task VerifyList_MapsEveryCase_AndTheLatestResult()
    {
        _runner.On(r => Is(r, "verify"), FakeProcessRunner.Exited(0, Data("verify-list.json")));

        var cases = (await Cli.VerifyListAsync(Worktree)).Value!.Cases;

        Assert.Equal(
            [
                new CaseVerification(
                    "device-list.reconnect-refresh",
                    "auto",
                    new LatestResult(
                        "PASS+NOTES",
                        "f9706e0ecc702998bc56f73c9b5d5c69d835b726",
                        "verifier",
                        ".sforge/evidence/device-list.reconnect-refresh",
                        "Online after 1.4 s",
                        Plus8.AddMinutes(42).AddTicks(200861611)),
                    true,
                    true,
                    null),
                new CaseVerification(
                    "device-list.order",
                    "auto",
                    new LatestResult(
                        "PASS",
                        "8df09fa6ab343ed08723aa0736dc17c1ec55bc84",
                        "verifier",
                        ".sforge/evidence/device-list.order",
                        null,
                        Plus8.AddMinutes(42).AddTicks(196905671)),
                    false,
                    false,
                    "'device-list.order' was verified at 8df09fa, not at HEAD f9706e0: verify it again."),
                new CaseVerification(
                    "device-list.offline-look",
                    "manual",
                    null,
                    false,
                    false,
                    "'device-list.offline-look' has no verification result."),
            ],
            cases);
    }

    [Fact]
    [Trait("AC", "cli.verify-list")]
    public async Task VerifyList_ExitCode1_FailsWithTheMessage()
    {
        _runner.On(r => Is(r, "verify"), FakeProcessRunner.Exited(1, NotInWorkshop));

        var result = await Cli.VerifyListAsync(@"C:\work\repo");

        Assert.Equal(CliStatus.Failed, result.Status);
        Assert.Null(result.Value);
        Assert.Equal(@"C:\work\repo is not inside a workshop. Run this in a task worktree (sforge list shows them).", result.Message);
    }

    [Fact]
    [Trait("AC", "cli.verify-list")]
    public async Task VerifyList_OnAnExeWithoutIt_IsTooOld()
    {
        // sforge 0.2.0 prints the usage of verify record on stderr and exits 64.
        _runner.On(
            r => Is(r, "verify"),
            FakeProcessRunner.Exited(
                64,
                string.Empty,
                "Usage: sforge verify record <case id> <PASS|PASS+NOTES|FAIL|INCONCLUSIVE> [--evidence <path>] [--note \"...\"] [--by developer|verifier|session]\nRun 'sforge help' for the commands.\n"));

        var result = await Cli.VerifyListAsync(Worktree);

        Assert.Equal(CliStatus.TooOld, result.Status);
        Assert.Null(result.Value);
    }
}
