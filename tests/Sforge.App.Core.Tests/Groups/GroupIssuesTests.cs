using Sforge.App.Core.Cli;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Groups;

/// <summary>The issues of each repository of a group come from the sforge.exe that repository uses.</summary>
public sealed class GroupIssuesTests
{
    private const string A = @"C:\work\app";
    private const string B = @"C:\work\tools";
    private const string List = """{"exitCode":0,"message":"","data":{"platform":"github","issues":[{"number":7,"title":"Slow list","url":"u"}]}}""";
    private const string Created = """{"exitCode":0,"message":"","data":{"number":9,"url":"u"}}""";

    private readonly FakeProcessRunner _runner = new();

    private GroupIssues Issues(string? option = null) => new(option, new SforgeExeLocator(_runner, _ => true), _runner);

    private void Exe(string repository, string exe) =>
        _runner.On(r => r.FileName == "git" && r.Arguments.Contains(repository), FakeProcessRunner.Exited(0, exe));

    private IEnumerable<ProcessRequest> Runs => _runner.Requests.Where(r => r.FileName.EndsWith(".exe", StringComparison.Ordinal));

    [Fact]
    public async Task EachRepository_IsReadInItsFolder_WithItsExe()
    {
        Exe(A, @"C:\a\sforge.exe");
        Exe(B, @"C:\b\sforge.exe");
        _runner.On(r => r.Arguments.Contains("list"), FakeProcessRunner.Exited(0, List));
        _runner.On(r => r.Arguments.Contains("create"), FakeProcessRunner.Exited(0, Created));
        var issues = Issues();

        Assert.Equal(7, Assert.Single((await issues.ListAsync(A)).Value!.Issues).Number);
        await issues.ListAsync(B, assignedToMe: true);
        Assert.Equal(9, (await issues.CreateAsync(B, "Add a filter", null)).Value!.Number);
        await issues.ShowAsync(B, 7);

        Assert.Equal(
            [(@"C:\a\sforge.exe", A), (@"C:\b\sforge.exe", B), (@"C:\b\sforge.exe", B), (@"C:\b\sforge.exe", B)],
            Runs.Select(r => (r.FileName, r.WorkingDirectory)));
        Assert.Equal([false, true, false, false], Runs.Select(r => r.Arguments.Contains("@me")));
        Assert.Equal(2, _runner.Requests.Count(r => r.FileName == "git"));
    }

    [Fact]
    public async Task AfterAFailure_TheExeIsLookedForAgain()
    {
        var exe = @"C:\old\sforge.exe";
        _runner.On(r => r.FileName == "git", _ => FakeProcessRunner.Exited(0, exe));
        _runner.On(r => r.FileName == @"C:\new\sforge.exe", FakeProcessRunner.Exited(0, List));
        var issues = Issues();
        Assert.Equal(CliStatus.Failed, (await issues.ListAsync(A)).Status);

        exe = @"C:\new\sforge.exe";
        Assert.Equal(CliStatus.Ok, (await issues.ListAsync(A)).Status);
    }

    [Fact]
    public async Task ARepositoryWithoutAnExe_SaysSo()
    {
        var result = await Issues().ListAsync(B);
        Assert.Equal((CliStatus.Failed, $"No sforge.exe was found for {B}."), (result.Status, result.Message));
    }
}
