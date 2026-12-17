using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Cli;

/// <summary>
/// <c>sforge abandon</c> against what sforge CLI 0.3.0-alpha5 printed for a fixture workshop (abandon-runs-cli,
/// abandon-read-failure): the preview without --yes exits 3 with the lost commits, an unknown id exits 1.
/// </summary>
public sealed class SforgeCliAbandonTests
{
    private const string Exe = @"C:\t\sforge.exe";
    private const string Repo = @"C:\x";
    private const string Id = "20261217-ab-a";

    private const string Preview =
        """{"exitCode":3,"message":"Abandoning 20261217-ab-a deletes the worktree C:\\x\\.claude\\worktrees\\20261217-ab-a and the branch feat/ab-a with 1 commit(s):\n  813dc6f feat: one\nWithout --reason nothing is kept.\nAsk the developer; run again with --yes to delete.","data":{"id":"20261217-ab-a","branch":"feat/ab-a","worktree":"C:\\x\\.claude\\worktrees\\20261217-ab-a","lostCommits":["813dc6f feat: one"]}}""";

    private const string UnknownId =
        """{"exitCode":1,"message":"No workshop 'no-such-id'. Run sforge list to see the workshops.","data":null}""";

    private const string Abandoned =
        """{"exitCode":0,"message":"Abandoned 20261217-ab-a: removed ... and the branch feat/ab-a.","data":{"id":"20261217-ab-a","branch":"feat/ab-a","lostCommits":["813dc6f feat: one"]}}""";

    private readonly FakeProcessRunner _runner = new();

    private SforgeCli Cli => new(Exe, _runner, TimeSpan.FromSeconds(60));

    private static bool IsAbandon(ProcessRequest r) => r.FileName == Exe && r.Arguments.Count > 0 && r.Arguments[0] == "abandon";

    [Fact]
    [Trait("AC", "cli.abandon")]
    public async Task Preview_RunsAbandonWithoutYes_InTheGivenFolder()
    {
        _runner.On(IsAbandon, FakeProcessRunner.Exited(3, Preview));

        await Cli.AbandonPreviewAsync(Repo, Id);

        var request = Assert.Single(_runner.Requests);
        Assert.Equal(["abandon", Id, "--json"], request.Arguments);
        Assert.Equal(Repo, request.WorkingDirectory);
    }

    [Fact]
    [Trait("AC", "cli.abandon")]
    public async Task Preview_ExitThree_GivesTheLostCommits()
    {
        _runner.On(IsAbandon, FakeProcessRunner.Exited(3, Preview));

        var result = await Cli.AbandonPreviewAsync(Repo, Id);

        Assert.Equal(CliStatus.Ok, result.Status);
        Assert.Equal(["813dc6f feat: one"], result.Value!.LostCommits);
    }

    [Fact]
    [Trait("AC", "cli.abandon")]
    public async Task Preview_UnknownId_FailsWithTheClisMessage()
    {
        _runner.On(IsAbandon, FakeProcessRunner.Exited(1, UnknownId));

        var result = await Cli.AbandonPreviewAsync(Repo, "no-such-id");

        Assert.Equal(CliStatus.Failed, result.Status);
        Assert.Null(result.Value);
        Assert.Equal("No workshop 'no-such-id'. Run sforge list to see the workshops.", result.Message);
    }

    [Fact]
    [Trait("AC", "cli.abandon")]
    public async Task Confirmed_WithoutReason_RunsAbandonWithYes_AndExitZeroIsSuccess()
    {
        _runner.On(IsAbandon, FakeProcessRunner.Exited(0, Abandoned));

        var result = await Cli.AbandonAsync(Repo, Id, null);

        var request = Assert.Single(_runner.Requests);
        Assert.Equal(["abandon", Id, "--yes", "--json"], request.Arguments);
        Assert.Equal(Repo, request.WorkingDirectory);
        Assert.Equal(CliStatus.Ok, result.Status);
        Assert.Equal(0, result.Value!.ExitCode);
    }

    [Fact]
    [Trait("AC", "cli.abandon")]
    public async Task Confirmed_WithReason_PassesTheReason()
    {
        _runner.On(IsAbandon, FakeProcessRunner.Exited(0, Abandoned));

        await Cli.AbandonAsync(Repo, Id, "trial");

        var request = Assert.Single(_runner.Requests);
        Assert.Equal(["abandon", Id, "--yes", "--reason", "trial", "--json"], request.Arguments);
    }

    [Fact]
    [Trait("AC", "cli.abandon")]
    public async Task Confirmed_ExitOne_GivesItsMessage()
    {
        _runner.On(IsAbandon, FakeProcessRunner.Exited(1, UnknownId));

        var result = await Cli.AbandonAsync(Repo, "no-such-id", null);

        Assert.Equal("No workshop 'no-such-id'. Run sforge list to see the workshops.", result.Message);
        Assert.False(result.Status == CliStatus.Ok && result.Value!.ExitCode == 0, "exit 1 is not a success");
    }
}
