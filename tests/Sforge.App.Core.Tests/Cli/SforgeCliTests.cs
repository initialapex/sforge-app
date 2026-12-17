using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Cli;

public class SforgeCliTests
{
    private const string Exe = @"C:\t\sforge.exe";
    private const string Folder = @"C:\work\repo";

    // Shape of `sforge doctor --json` 0.3.0-alpha1, trimmed to two items.
    private const string DoctorJson = """
        {
          "exitCode": 1,
          "message": "This machine\n  [ok] ...",
          "data": {
            "minimums": { "claude": "2.1.280" },
            "items": [
              { "id": "claude", "group": "machine", "status": "ok", "title": "Claude Code", "detail": "2.1.339 (minimum 2.1.280)",
                "why": "w1", "waitsFor": [], "facts": { "version": "2.1.339", "minimum": "2.1.280" }, "fix": null },
              { "id": "sforge-config", "group": "repo", "status": "block", "title": "Settings of this repository",
                "detail": "sforge is not set up: there is no .sforge.json.", "why": "w2", "waitsFor": [], "facts": {},
                "fix": { "kind": "app", "action": "setup", "label": "Set up sforge in this repository",
                         "commands": [ "& \"C:\\t\\sforge.exe\" setup --repo \"C:\\work\\repo\"" ], "cwd": null, "confirm": null } }
            ],
            "summary": { "ok": 1, "need": 0, "block": 1, "wait": 0 }
          }
        }
        """;

    private const string ListJson = """
        {
          "exitCode": 0,
          "message": "...",
          "data": { "workshops": [
            { "id": "20261210-a", "title": "A", "type": "feat", "phase": "spec", "branch": "feat/a", "path": "C:\\w\\a", "state": "running", "stateUpdatedAt": null },
            { "id": "20261210-b", "title": "B", "type": "fix", "phase": "pr", "branch": "fix/b", "path": "C:\\w\\b", "state": "idle", "stateUpdatedAt": null }
          ] }
        }
        """;

    private readonly FakeProcessRunner _runner = new();

    private SforgeCli Cli => new(Exe, _runner, TimeSpan.FromSeconds(30));

    private static bool IsExe(ProcessRequest r) => r.FileName == Exe;

    [Fact]
    [Trait("AC", "cli.json-client")]
    public async Task Run_AddsJson_AndReadsTheEnvelopeEvenWithExitCode1()
    {
        _runner.On(IsExe, FakeProcessRunner.Exited(1, """{ "exitCode": 1, "message": "m", "data": { "x": 5 } }"""));

        var result = await Cli.RunAsync(Folder, ["list"]);

        Assert.Equal(CliStatus.Ok, result.Status);
        Assert.Equal(1, result.Value!.ExitCode);
        Assert.Equal("m", result.Value.Message);
        Assert.Equal(5, result.Value.Data!.Value.GetProperty("x").GetInt32());
        var request = Assert.Single(_runner.Requests);
        Assert.Equal(["list", "--json"], request.Arguments);
        Assert.Equal(Folder, request.WorkingDirectory);
    }

    [Fact]
    [Trait("AC", "cli.json-client")]
    public async Task Run_OutputThatIsNotJson_FailsWithTheFirstLine()
    {
        _runner.On(IsExe, FakeProcessRunner.Exited(2, "boom\nmore lines\n"));

        var result = await Cli.RunAsync(Folder, ["list"]);

        Assert.Equal(CliStatus.Failed, result.Status);
        Assert.Null(result.Value);
        Assert.Equal("boom", result.Message);
    }

    [Fact]
    [Trait("AC", "cli.json-client")]
    public async Task Run_PastItsTimeout_FailsAsTimedOut()
    {
        _runner.On(IsExe, FakeProcessRunner.TimedOut);

        var result = await Cli.RunAsync(Folder, ["list"]);

        Assert.Equal(CliStatus.Failed, result.Status);
        Assert.Contains("timed out", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("AC", "cli.json-client")]
    public async Task Run_ExeThatDoesNotStart_Fails()
    {
        var result = await Cli.RunAsync(Folder, ["list"]);

        Assert.Equal(CliStatus.Failed, result.Status);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    [Trait("AC", "cli.json-client")]
    public async Task Doctor_ReadsTheReport()
    {
        _runner.On(IsExe, FakeProcessRunner.Exited(1, DoctorJson));

        var result = await Cli.DoctorAsync(Folder);

        Assert.Equal(CliStatus.Ok, result.Status);
        Assert.Equal(["doctor", "--repo", Folder, "--json"], Assert.Single(_runner.Requests).Arguments);
        var report = result.Value!;
        Assert.Equal("2.1.280", report.Minimums["claude"]);
        Assert.Equal(["claude", "sforge-config"], report.Items.Select(i => i.Id));
        Assert.Equal("2.1.339", report.Items[0].Facts["version"]);
        Assert.Null(report.Items[0].Fix);
        var fix = report.Items[1].Fix!;
        Assert.Equal(DoctorFixKind.App, fix.Kind);
        Assert.Equal("setup", fix.Action);
        Assert.Equal("& \"C:\\t\\sforge.exe\" setup --repo \"C:\\work\\repo\"", Assert.Single(fix.Commands));
        Assert.Equal(new DoctorSummary(1, 0, 1, 0), report.Summary);
    }

    [Theory]
    [Trait("AC", "cli.json-client")]
    [InlineData(64, "Unknown command 'doctor'.\nRun 'sforge help' for the commands.\n")]
    [InlineData(64, "")]
    public async Task Doctor_UnknownCommand_IsTooOld(int exitCode, string output)
    {
        _runner.On(IsExe, FakeProcessRunner.Exited(exitCode, output));

        var result = await Cli.DoctorAsync(Folder);

        Assert.Equal(CliStatus.TooOld, result.Status);
    }

    [Fact]
    [Trait("AC", "cli.json-client")]
    public async Task List_RunsInTheFolder_AndReadsTheWorkshops()
    {
        _runner.On(IsExe, FakeProcessRunner.Exited(0, ListJson));

        var result = await Cli.ListAsync(Folder);

        Assert.Equal(CliStatus.Ok, result.Status);
        var request = Assert.Single(_runner.Requests);
        Assert.Equal(["list", "--json"], request.Arguments);
        Assert.Equal(Folder, request.WorkingDirectory);
        Assert.Equal(["20261210-a", "20261210-b"], result.Value!.Select(w => w.Id));
        Assert.Equal("running", result.Value![0].State);
    }

    [Fact]
    [Trait("AC", "cli.list-fields")]
    public async Task List_ReadsThePathAndTheStateTime()
    {
        _runner.On(IsExe, FakeProcessRunner.Exited(0, """
            {
              "exitCode": 0,
              "message": "...",
              "data": { "workshops": [
                { "id": "20261210-a", "title": "A", "type": "feat", "phase": "target", "branch": "feat/a", "path": "C:\\w\\a", "state": "waiting", "stateUpdatedAt": "2026-12-10T22:35:30.471+08:00" },
                { "id": "20261210-b", "title": "B", "type": "fix", "phase": "spec", "branch": "fix/b", "path": "C:\\w\\b", "state": "idle", "stateUpdatedAt": null }
              ] }
            }
            """));

        var result = await Cli.ListAsync(Folder);

        Assert.Equal(CliStatus.Ok, result.Status);
        var a = result.Value![0];
        var b = result.Value![1];
        Assert.Equal(@"C:\w\a", a.Path);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 22, 35, 30, 471, TimeSpan.FromHours(8)), a.StateUpdatedAt);
        Assert.Equal(@"C:\w\b", b.Path);
        Assert.Null(b.StateUpdatedAt);
    }

    [Fact]
    [Trait("AC", "cli.json-client")]
    public async Task List_CliError_Fails()
    {
        _runner.On(IsExe, FakeProcessRunner.Exited(1, """{ "exitCode": 1, "message": "C:\\x is not inside a git repository.", "data": null }"""));

        var result = await Cli.ListAsync(Folder);

        Assert.Equal(CliStatus.Failed, result.Status);
        Assert.Equal("C:\\x is not inside a git repository.", result.Message);
    }
}
