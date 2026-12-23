using Sforge.App.Core.Cli;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Groups;

/// <summary>What the workspaces page of a group reads and keeps per repository.</summary>
public sealed class GroupArchiveTests
{
    private const string A = @"C:\work\app";
    private const string B = @"C:\work\tools";
    private const string Empty = """{"exitCode":0,"message":"","data":{"tasks":[]}}""";

    [Fact]
    [Trait("AC", "workspaces.finished-group")]
    public async Task ARepositoryThatTheAppDidNotOpen_IsReadWithItsOwnExe()
    {
        var runner = new FakeProcessRunner();
        runner.On(r => r.FileName.EndsWith("sforge.exe", StringComparison.Ordinal), FakeProcessRunner.Exited(0, Empty));
        var archive = new ArchiveReader(runner, (repository, _) => Task.FromResult<string?>(repository + @"\sforge.exe"));
        archive.Use(A, @"C:\checked\sforge.exe");

        await archive.ListAsync(A);
        await archive.ListAsync(B);
        await archive.ListAsync();

        Assert.Equal(
            [(@"C:\checked\sforge.exe", A), (B + @"\sforge.exe", B), (@"C:\checked\sforge.exe", A)],
            runner.Requests.Select(r => (r.FileName, r.WorkingDirectory)));
    }

    [Fact]
    [Trait("AC", "workspaces.finished-group")]
    public async Task ARepositoryWithoutAnExe_FailsInsteadOfUsingAnothers()
    {
        var runner = new FakeProcessRunner();
        var archive = new ArchiveReader(runner, (_, _) => Task.FromResult<string?>(null));
        archive.Use(A, @"C:\checked\sforge.exe");

        var result = await archive.ListAsync(B);

        Assert.Equal((CliStatus.Failed, $"No sforge.exe was found for {B}."), (result.Status, result.Message));
        Assert.Empty(runner.Requests);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [Trait("AC", "workspaces.repo-sections")]
    public void ABrokenFile_CollapsesNothing_AndTheNextChangeRepairsIt(string text)
    {
        var files = new FakeFileSystem();
        var collapsed = new CollapsedRepositories(@"C:\data", files);
        files.Files[collapsed.FilePath] = text;

        Assert.False(collapsed.IsCollapsed(A));
        collapsed.Set(A, true);

        var next = new CollapsedRepositories(@"C:\data", files);
        Assert.Equal((true, false), (next.IsCollapsed(A.ToUpperInvariant()), next.IsCollapsed(B)));
    }
}
