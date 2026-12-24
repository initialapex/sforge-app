using Sforge.App.Core.Hub;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>What git can leave out of its status without failing never reads as clean.</summary>
public sealed class UncommittedFilesHiddenTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-hidden-" + Guid.NewGuid().ToString("N")[..8]);
    private readonly ProcessRunner _git = new();

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
                {
                    // git writes its objects read-only.
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(_root, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A temporary folder left behind does not fail the test.
        }
    }

    // git exits with 0 here; its status then lacks the files of that folder.
    [Fact]
    public async Task AFolderThatGitCannotList_MakesTheFilesUnknown()
    {
        const string Warning = "warning: could not open directory 'locked/': Permission denied";
        var runner = new FakeProcessRunner()
            .On(r => r.Arguments.Contains("status"), FakeProcessRunner.Exited(0, string.Empty, Warning))
            .On(_ => true, FakeProcessRunner.Exited(0, string.Empty));

        var read = await new WorkspaceCloser(runner, new FakeWorkspaceSource()).ReadUncommittedAsync(@"C:\work\w");

        Assert.Null(read.Files);
        Assert.Contains("could not open directory", read.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AChangedSubmodule_IsListed_AlsoWhenTheConfigurationIgnoresIt()
    {
        var sub = Path.Combine(_root, "sub");
        var repo = Path.Combine(_root, "repo");
        foreach (var folder in (string[])[sub, repo])
        {
            Directory.CreateDirectory(folder);
            await GitAsync(folder, "init", "-q", "-b", "develop");
            await File.WriteAllTextAsync(Path.Combine(folder, "a.txt"), "a");
            await GitAsync(folder, "add", "-A");
            await GitAsync(folder, "commit", "-q", "-m", "init");
        }

        await GitAsync(repo, "submodule", "--quiet", "add", sub, "lib");
        await GitAsync(repo, "commit", "-q", "-m", "add lib");
        await GitAsync(repo, "config", "diff.ignoreSubmodules", "all");
        await File.WriteAllTextAsync(Path.Combine(repo, "lib", "a.txt"), "changed");

        var read = await new WorkspaceCloser(_git, new FakeWorkspaceSource()).ReadUncommittedAsync(repo);

        Assert.Equal(["lib"], read.Files);
    }

    private async Task GitAsync(string folder, params string[] arguments)
    {
        string[] settings = ["-c", "user.email=test@example.invalid", "-c", "user.name=test", "-c", "commit.gpgsign=false", "-c", "protocol.file.allow=always"];
        var result = await _git.RunAsync(new ProcessRequest("git", [.. settings, .. arguments], folder, TimeSpan.FromSeconds(60)));
        Assert.True(result.Started && result.ExitCode == 0, $"git {string.Join(' ', arguments)} failed: {result.StdErr}");
    }
}
