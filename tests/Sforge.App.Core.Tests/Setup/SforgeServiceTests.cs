using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Setup;

public class SforgeServiceTests
{
    private const string Exe = @"C:\t\sforge.exe";
    private const string Folder = @"C:\work\repo";

    private readonly FakeProcessRunner _runner = new();
    private readonly FakeFileSystem _files = new();

    private SforgeService Service(string? option = Exe) =>
        new(option, new SforgeExeLocator(_runner, _files.FileExists), _runner, _files);

    private static bool IsExe(ProcessRequest r) => r.FileName == Exe;

    [Fact]
    [Trait("AC", "envcheck.cli-problem")]
    public async Task Check_NoExeAnywhere_IsCliNotFound_WithThePlacesLookedAt()
    {
        var outcome = await Service().CheckAsync(Folder);

        Assert.Equal(CheckProblem.CliNotFound, outcome.Problem);
        Assert.Null(outcome.Report);
        Assert.NotEmpty(outcome.Looked);
    }

    [Fact]
    [Trait("AC", "envcheck.cli-problem")]
    public async Task Check_ExeWithoutDoctor_IsCliTooOld_NamingTheExe()
    {
        _files.Files[Exe] = string.Empty;
        _runner.On(IsExe, FakeProcessRunner.Exited(64, "Unknown command 'doctor'.\n"));

        var outcome = await Service().CheckAsync(Folder);

        Assert.Equal(CheckProblem.CliTooOld, outcome.Problem);
        Assert.Equal(Exe, outcome.ExePath);
    }

    [Fact]
    [Trait("AC", "envcheck.cli-problem")]
    public async Task Check_DoctorAnswers_GivesTheReport()
    {
        _files.Files[Exe] = string.Empty;
        _runner.On(IsExe, FakeProcessRunner.Exited(0, """
            { "exitCode": 0, "message": "", "data": { "minimums": { "claude": "2.1.280" }, "items": [], "summary": { "ok": 0, "need": 0, "block": 0, "wait": 0 } } }
            """));

        var outcome = await Service().CheckAsync(Folder);

        Assert.Equal(CheckProblem.None, outcome.Problem);
        Assert.NotNull(outcome.Report);
        Assert.Equal(Exe, outcome.ExePath);
    }

    [Fact]
    [Trait("AC", "envcheck.app-cli-version")]
    public async Task Check_DoctorAnswers_ReadsTheExesVersion()
    {
        _files.Files[Exe] = string.Empty;
        _runner.On(r => IsExe(r) && r.Arguments.SequenceEqual(["--version"]), FakeProcessRunner.Exited(0, "0.3.0-alpha5-6-gbb5ff57\r\n"));
        _runner.On(IsExe, FakeProcessRunner.Exited(0, """
            { "exitCode": 0, "message": "", "data": { "minimums": { "claude": "2.1.280" }, "items": [], "summary": { "ok": 0, "need": 0, "block": 0, "wait": 0 } } }
            """));

        var outcome = await Service().CheckAsync(Folder);

        Assert.Equal(CheckProblem.None, outcome.Problem);
        Assert.Equal("0.3.0-alpha5-6-gbb5ff57", outcome.ExeVersion);
    }

    [Fact]
    [Trait("AC", "envcheck.cli-problem")]
    public async Task Check_DoctorPrintsNoise_IsCliFailed_WithTheMessage()
    {
        _files.Files[Exe] = string.Empty;
        _runner.On(IsExe, FakeProcessRunner.Exited(1, "crashed\n"));

        var outcome = await Service().CheckAsync(Folder);

        Assert.Equal(CheckProblem.CliFailed, outcome.Problem);
        Assert.Equal("crashed", outcome.Message);
    }

    [Fact]
    [Trait("AC", "start.recent-list")]
    public async Task Describe_FolderWithoutSettings_IsNotSetUp()
    {
        _files.Files[Exe] = string.Empty;

        var badge = await Service().DescribeAsync(Folder);

        Assert.False(badge.SetUp);
    }

    [Fact]
    [Trait("AC", "start.recent-list")]
    public async Task Describe_SetUpFolder_CountsItsWorkshops()
    {
        _files.Files[Exe] = string.Empty;
        _files.Files[Path.Combine(Folder, ".sforge.json")] = "{}";
        _runner.On(IsExe, FakeProcessRunner.Exited(0, """
            { "exitCode": 0, "message": "", "data": { "workshops": [
              { "id": "a", "title": "A", "type": "feat", "phase": "spec", "branch": "feat/a", "state": "idle" },
              { "id": "b", "title": "B", "type": "fix", "phase": "pr", "branch": "fix/b", "state": "idle" } ] } }
            """));

        var badge = await Service().DescribeAsync(Folder);

        Assert.Equal(new FolderBadge(true, 2), badge);
    }

    [Fact]
    [Trait("AC", "start.recent-list")]
    public async Task Describe_ListFails_IsSetUpWithoutACount()
    {
        _files.Files[Exe] = string.Empty;
        _files.Files[Path.Combine(Folder, ".sforge.json")] = "{}";
        _runner.On(IsExe, FakeProcessRunner.Exited(1, "crashed\n"));

        var badge = await Service().DescribeAsync(Folder);

        Assert.Equal(new FolderBadge(true, null), badge);
    }
}
