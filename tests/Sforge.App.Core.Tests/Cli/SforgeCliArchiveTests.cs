using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Cli;

/// <summary>
/// <c>archive list</c> and <c>archive show</c> against the JSON of the contract agreed with the developer
/// (cli-archive-output; Data/archive-*.json).
/// </summary>
public sealed class SforgeCliArchiveTests
{
    private const string Exe = @"C:\t\sforge.exe";
    private const string Repo = @"C:\work\repo";
    private const string Unknown = "Unknown command 'archive'.\nRun 'sforge help' for the commands.\n";

    private static readonly TimeSpan Plus8 = TimeSpan.FromHours(8);

    private readonly FakeProcessRunner _runner = new();

    private SforgeCli Cli => new(Exe, _runner, TimeSpan.FromSeconds(30));

    private static string Data(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cli", "Data", name));

    private static bool Is(ProcessRequest r, string sub) =>
        r.FileName == Exe && r.Arguments.Count > 1 && r.Arguments[0] == "archive" && r.Arguments[1] == sub;

    [Fact]
    [Trait("AC", "finished.list")]
    public async Task ArchiveList_RunsInTheRepository_AndMapsEveryField()
    {
        _runner.On(r => Is(r, "list"), FakeProcessRunner.Exited(0, Data("archive-list.json")));

        var result = await Cli.ArchiveListAsync(Repo);

        Assert.Equal(CliStatus.Ok, result.Status);
        var request = Assert.Single(_runner.Requests);
        Assert.Equal(["archive", "list", "--json"], request.Arguments);
        Assert.Equal(Repo, request.WorkingDirectory);

        Assert.Equal(["20261217-permission-mode", "20261216-notes-export"], result.Value!.Select(t => t.Id));
        var merged = result.Value![0];
        Assert.Equal("Run app sessions in auto mode", merged.Title);
        Assert.Equal("feat", merged.Type);
        Assert.Equal("merged", merged.Status);
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 12, 20, 13, Plus8), merged.Started);
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 14, 26, 10, Plus8), merged.Closed);
        Assert.Equal("https://github.com/initialapex/sforge-app/pull/26", merged.Pr);
        Assert.Null(merged.Reason);
        Assert.Equal("feat/permission-mode", merged.Branch);

        var abandoned = result.Value![1];
        Assert.Equal("abandoned", abandoned.Status);
        Assert.Equal("改用 quick notes", abandoned.Reason);
        Assert.Null(abandoned.Pr);
    }

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task ArchiveShow_MapsWorkspaceReqAndAMissingVerify()
    {
        _runner.On(r => Is(r, "show"), FakeProcessRunner.Exited(0, Data("archive-show.json")));

        var result = await Cli.ArchiveShowAsync(Repo, "20261217-permission-mode");

        Assert.Equal(CliStatus.Ok, result.Status);
        var request = Assert.Single(_runner.Requests);
        Assert.Equal(["archive", "show", "20261217-permission-mode", "--json"], request.Arguments);
        Assert.Equal(Repo, request.WorkingDirectory);
        var detail = result.Value!;
        Assert.Equal("merged", detail.Workspace.Status);
        Assert.Equal("pr", detail.Req.Frontmatter["phase"]);
        Assert.Equal("Start app sessions in auto mode.", detail.Req.Goal);
        Assert.Equal(["mode.default"], detail.Req.Acceptance.Select(c => c.Id));
        Assert.Single(detail.Req.Progress.Steps);
        Assert.Null(detail.Verify);
    }

    [Fact]
    [Trait("AC", "finished.states")]
    public async Task AnExeWithoutArchive_IsTooOld()
    {
        _runner.On(r => Is(r, "list"), FakeProcessRunner.Exited(SforgeCli.UsageExitCode, string.Empty, Unknown));
        _runner.On(r => Is(r, "show"), FakeProcessRunner.Exited(SforgeCli.UsageExitCode, string.Empty, Unknown));

        Assert.Equal(CliStatus.TooOld, (await Cli.ArchiveListAsync(Repo)).Status);
        Assert.Equal(CliStatus.TooOld, (await Cli.ArchiveShowAsync(Repo, "x")).Status);
    }

    [Fact]
    [Trait("AC", "finished.states")]
    public async Task AFailedList_CarriesTheCliMessage()
    {
        _runner.On(r => Is(r, "list"), FakeProcessRunner.Exited(1, """{ "exitCode": 1, "message": "No .sforge/archive here.", "data": null }"""));

        var result = await Cli.ArchiveListAsync(Repo);

        Assert.Equal(CliStatus.Failed, result.Status);
        Assert.Equal("No .sforge/archive here.", result.Message);
    }
}
