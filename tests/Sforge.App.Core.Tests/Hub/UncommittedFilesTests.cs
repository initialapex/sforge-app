using Sforge.App.Core.Hub;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>What a close would delete, read from the worktree: with real git, and when git does not answer.</summary>
public sealed class UncommittedFilesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-uncommitted-" + Guid.NewGuid().ToString("N")[..8]);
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

    [Fact]
    [Trait("AC", "close.git-status-real")]
    public async Task EveryUncommittedFile_IsNamedOnce_WithoutTheIgnoredOnes()
    {
        var worktree = await WorktreeAsync();
        Assert.Equal([], (await ReadAsync(worktree)).Files);

        await File.WriteAllTextAsync(Path.Combine(worktree, "changed.txt"), "other");
        File.Delete(Path.Combine(worktree, "deleted.txt"));
        await GitAsync(worktree, "mv", "old.txt", "renamed.txt");
        Directory.CreateDirectory(Path.Combine(worktree, "newdir"));
        await File.WriteAllTextAsync(Path.Combine(worktree, "newdir", "a.txt"), "a");
        await File.WriteAllTextAsync(Path.Combine(worktree, "newdir", "b.txt"), "b");
        await File.WriteAllTextAsync(Path.Combine(worktree, "筆記 1.md"), "n");
        await File.WriteAllTextAsync(Path.Combine(worktree, "build.log"), "ignored");

        var read = await ReadAsync(worktree);

        Assert.Null(read.Error);
        Assert.Equal(
            ["changed.txt", "deleted.txt", "newdir/a.txt", "newdir/b.txt", "renamed.txt", "筆記 1.md"],
            read.Files!.Order(StringComparer.Ordinal));
    }

    // Without its link the folder lies in the outer repository, where git finds nothing to report.
    [Fact]
    [Trait("AC", "close.git-status-real")]
    public async Task AWorktreeWithoutItsGitLink_IsUnreadable_NotClean()
    {
        var worktree = await WorktreeAsync();
        await File.WriteAllTextAsync(Path.Combine(worktree, "lost.txt"), "x");
        File.Delete(Path.Combine(worktree, ".git"));

        var read = await ReadAsync(worktree);

        Assert.Null(read.Files);
        Assert.False(string.IsNullOrWhiteSpace(read.Error));
    }

    [Fact]
    [Trait("AC", "close.read-failed")]
    public async Task WhenGitDoesNotAnswer_TheFilesAreUnknown_WithTheReason()
    {
        Assert.Null((await ReadFakeAsync(new FakeProcessRunner())).Files);
        Assert.Null((await ReadFakeAsync(new FakeProcessRunner().On(_ => true, FakeProcessRunner.TimedOut))).Files);

        var failed = await ReadFakeAsync(new FakeProcessRunner().On(_ => true, FakeProcessRunner.Exited(128, string.Empty, "fatal: index file corrupt")));
        Assert.Null(failed.Files);
        Assert.Contains("index file corrupt", failed.Error, StringComparison.Ordinal);

        // Only the status fails.
        var status = await ReadFakeAsync(new FakeProcessRunner()
            .On(r => r.Arguments.Contains("status"), FakeProcessRunner.Exited(128, string.Empty, "fatal: index file corrupt"))
            .On(_ => true, FakeProcessRunner.Exited(0, string.Empty)));
        Assert.Null(status.Files);
    }

    private static Task<UncommittedFiles> ReadFakeAsync(FakeProcessRunner runner) =>
        new WorkspaceCloser(runner, new FakeWorkspaceSource()).ReadUncommittedAsync(@"C:\work\repo\.claude\worktrees\w");

    private Task<UncommittedFiles> ReadAsync(string worktree) => new WorkspaceCloser(_git, new FakeWorkspaceSource()).ReadUncommittedAsync(worktree);

    // A worktree inside its repository, as sforge makes them; the developer's git hides new files.
    private async Task<string> WorktreeAsync()
    {
        var repo = Path.Combine(_root, "repo");
        Directory.CreateDirectory(repo);
        await GitAsync(repo, "init", "-q", "-b", "develop");
        await GitAsync(repo, "config", "status.showUntrackedFiles", "no");
        await File.WriteAllTextAsync(Path.Combine(repo, ".gitignore"), ".claude/\n*.log\n");
        foreach (var file in (string[])["changed.txt", "deleted.txt", "old.txt"])
        {
            await File.WriteAllTextAsync(Path.Combine(repo, file), "content of " + file);
        }

        await GitAsync(repo, "add", "-A");
        await GitAsync(repo, "commit", "-q", "-m", "init");
        var worktree = Path.Combine(repo, ".claude", "worktrees", "w");
        await GitAsync(repo, "worktree", "add", "-q", "-b", "feat/w", worktree);
        return worktree;
    }

    private async Task GitAsync(string folder, params string[] arguments)
    {
        string[] identity = ["-c", "user.email=test@example.invalid", "-c", "user.name=test", "-c", "commit.gpgsign=false"];
        var result = await _git.RunAsync(new ProcessRequest("git", [.. identity, .. arguments], folder, TimeSpan.FromSeconds(60)));
        Assert.True(result.Started && result.ExitCode == 0, $"git {string.Join(' ', arguments)} failed: {result.StdErr}");
    }
}
