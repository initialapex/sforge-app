using Sforge.App.Core.Hub;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>
/// 放棄 reads what would be lost from <c>sforge abandon</c> without --yes and <c>git status --porcelain</c> in the worktree,
/// then runs <c>sforge abandon --yes</c> in the main checkout and refreshes the list (abandon-runs-cli,
/// abandon-uncommitted, abandon-read-failure, abandon-shapes).
/// </summary>
public sealed class WorkspaceAbandonerTests
{
    private const string Exe = @"C:\t\sforge.exe";
    private const string Repo = @"C:\work\repo";
    private const string Id = "20261217-ab-a";
    private const string Worktree = @"C:\work\repo\.claude\worktrees\20261217-ab-a";

    private const string TwoCommits =
        """{"exitCode":3,"message":"Abandoning 20261217-ab-a deletes the worktree and the branch feat/ab-a with 2 commit(s).","data":{"id":"20261217-ab-a","branch":"feat/ab-a","worktree":"C:\\work\\repo\\.claude\\worktrees\\20261217-ab-a","lostCommits":["813dc6f feat: one","9a1b2c3 fix: two"]}}""";

    private const string NoCommits =
        """{"exitCode":3,"message":"Abandoning 20261217-ab-a deletes the worktree and the branch feat/ab-a with 0 commit(s).","data":{"id":"20261217-ab-a","branch":"feat/ab-a","worktree":"C:\\work\\repo\\.claude\\worktrees\\20261217-ab-a","lostCommits":[]}}""";

    private const string UnknownId =
        """{"exitCode":1,"message":"No workshop '20261217-ab-a'. Run sforge list to see the workshops.","data":null}""";

    private const string Abandoned =
        """{"exitCode":0,"message":"Abandoned 20261217-ab-a: removed ... and the branch feat/ab-a.","data":{"id":"20261217-ab-a","branch":"feat/ab-a","lostCommits":["813dc6f feat: one"]}}""";

    private const string FolderInUse =
        """{"exitCode":1,"message":"The worktree is in use by another program.","data":null}""";

    private readonly FakeProcessRunner _runner = new();
    private readonly FakeWorkspaceSource _workspaces = new();
    private readonly WorkspaceAbandoner _abandoner;

    public WorkspaceAbandonerTests() => _abandoner = new WorkspaceAbandoner(_runner, _workspaces);

    private static bool IsSforge(ProcessRequest r) => r.FileName == Exe;

    private static bool IsGitStatus(ProcessRequest r) => r.FileName != Exe && r.Arguments.Contains("status") && r.Arguments.Contains("--porcelain");

    private static bool RanIn(ProcessRequest r, string folder) => r.WorkingDirectory == folder || r.Arguments.Contains(folder);

    // ---------- abandon.preview ----------

    [Fact]
    [Trait("AC", "abandon.preview")]
    public async Task Preview_TwoLostCommitsAndThreeStatusLines_GiveTheCommitsAndThreeFiles()
    {
        _runner.On(IsSforge, FakeProcessRunner.Exited(3, TwoCommits));
        _runner.On(IsGitStatus, FakeProcessRunner.Exited(0, " M one.txt\n?? dirty.txt\n?? notes.md\n"));

        _abandoner.Use(Repo, Exe);
        var result = await _abandoner.PreviewAsync(Id, Worktree);

        Assert.Null(result.Error);
        Assert.Equal(["813dc6f feat: one", "9a1b2c3 fix: two"], result.Preview!.LostCommits);
        Assert.Equal(3, result.Preview.UncommittedFiles);
    }

    [Fact]
    [Trait("AC", "abandon.preview")]
    public async Task Preview_RunsAbandonWithoutYesInTheRepository_AndGitStatusInTheWorktree()
    {
        _runner.On(IsSforge, FakeProcessRunner.Exited(3, TwoCommits));
        _runner.On(IsGitStatus, FakeProcessRunner.Exited(0, string.Empty));

        _abandoner.Use(Repo, Exe);
        await _abandoner.PreviewAsync(Id, Worktree);

        var sforge = Assert.Single(_runner.Requests, IsSforge);
        Assert.Equal(["abandon", Id, "--json"], sforge.Arguments);
        Assert.Equal(Repo, sforge.WorkingDirectory);
        var git = Assert.Single(_runner.Requests, IsGitStatus);
        Assert.True(RanIn(git, Worktree), "git status runs in the worktree");
    }

    [Fact]
    [Trait("AC", "abandon.preview")]
    public async Task Preview_NoLostCommitsAndCleanStatus_GiveAnEmptyListAndZero()
    {
        _runner.On(IsSforge, FakeProcessRunner.Exited(3, NoCommits));
        _runner.On(IsGitStatus, FakeProcessRunner.Exited(0, string.Empty));

        _abandoner.Use(Repo, Exe);
        var result = await _abandoner.PreviewAsync(Id, Worktree);

        Assert.Null(result.Error);
        Assert.Empty(result.Preview!.LostCommits);
        Assert.Equal(0, result.Preview.UncommittedFiles);
    }

    [Fact]
    [Trait("AC", "abandon.preview")]
    public async Task Preview_CliExitsOne_GivesItsMessage_AndNoPreview()
    {
        _runner.On(IsSforge, FakeProcessRunner.Exited(1, UnknownId));
        _runner.On(IsGitStatus, FakeProcessRunner.Exited(0, string.Empty));

        _abandoner.Use(Repo, Exe);
        var result = await _abandoner.PreviewAsync(Id, Worktree);

        Assert.Null(result.Preview);
        Assert.Equal("No workshop '20261217-ab-a'. Run sforge list to see the workshops.", result.Error);
    }

    [Fact]
    [Trait("AC", "abandon.preview")]
    public async Task Preview_CliTimesOut_GivesAnError_AndNoPreview()
    {
        _runner.On(IsSforge, FakeProcessRunner.TimedOut);
        _runner.On(IsGitStatus, FakeProcessRunner.Exited(0, string.Empty));

        _abandoner.Use(Repo, Exe);
        var result = await _abandoner.PreviewAsync(Id, Worktree);

        Assert.Null(result.Preview);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    [Trait("AC", "abandon.preview")]
    public async Task Preview_GitStatusFails_GivesItsMessage_AndNoPreview()
    {
        _runner.On(IsSforge, FakeProcessRunner.Exited(3, TwoCommits));
        _runner.On(IsGitStatus, FakeProcessRunner.Exited(128, string.Empty, "fatal: not a git repository (or any of the parent directories): .git"));

        _abandoner.Use(Repo, Exe);
        var result = await _abandoner.PreviewAsync(Id, Worktree);

        Assert.Null(result.Preview);
        Assert.Contains("fatal: not a git repository", result.Error, StringComparison.Ordinal);
    }

    // ---------- abandon.run ----------

    [Fact]
    [Trait("AC", "abandon.run")]
    public async Task Abandon_WithReason_RunsAbandonWithYesAndTheTrimmedReason_ThenRefreshesTheListOnce()
    {
        _runner.On(IsSforge, r =>
        {
            // The list must not refresh before the abandon has run.
            Assert.Equal(0, _workspaces.Refreshes);
            return FakeProcessRunner.Exited(0, Abandoned);
        });

        _abandoner.Use(Repo, Exe);
        var message = await _abandoner.AbandonAsync(Id, "  not needed  ");

        Assert.Null(message);
        var run = Assert.Single(_runner.Requests);
        Assert.Equal(Exe, run.FileName);
        Assert.Equal(["abandon", Id, "--yes", "--reason", "not needed", "--json"], run.Arguments);
        Assert.Equal(Repo, run.WorkingDirectory);
        Assert.Equal(1, _workspaces.Refreshes);
    }

    [Theory]
    [Trait("AC", "abandon.run")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Abandon_WithBlankReason_PassesNoReason(string? reason)
    {
        _runner.On(IsSforge, FakeProcessRunner.Exited(0, Abandoned));

        _abandoner.Use(Repo, Exe);
        var message = await _abandoner.AbandonAsync(Id, reason);

        Assert.Null(message);
        var run = Assert.Single(_runner.Requests);
        Assert.Equal(["abandon", Id, "--yes", "--json"], run.Arguments);
    }

    [Fact]
    [Trait("AC", "abandon.run")]
    public async Task Abandon_ExitOne_ReturnsTheMessage_AndDoesNotRefreshTheList()
    {
        _runner.On(IsSforge, FakeProcessRunner.Exited(1, FolderInUse));

        _abandoner.Use(Repo, Exe);
        var message = await _abandoner.AbandonAsync(Id, "x");

        Assert.Equal("The worktree is in use by another program.", message);
        Assert.Equal(0, _workspaces.Refreshes);
    }
}
