using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>收尾 runs <c>sforge close</c> in the main checkout, then refreshes the list (close-section decision).</summary>
public sealed class WorkspaceCloserTests
{
    private const string Exe = @"C:\t\sforge.exe";
    private const string Repo = @"C:\work\repo";
    private const string Id = "20261211-w6";

    private const string Closed =
        """{"exitCode":0,"message":"Closed 20261211-w6: removed the worktree and the branch feat/w6.","data":{"id":"20261211-w6","branch":"feat/w6"}}""";

    private const string Refused =
        """{"exitCode":1,"message":"feat/w6 has commits that are not in develop.","data":null}""";

    private readonly FakeProcessRunner _runner = new();
    private readonly FakeWorkspaceSource _workspaces = new();
    private readonly WorkspaceCloser _closer;

    public WorkspaceCloserTests() => _closer = new WorkspaceCloser(_runner, _workspaces);

    [Fact]
    [Trait("AC", "inbox.close-item")]
    public async Task Close_RunsSforgeCloseInTheRepository_ThenRefreshesTheList()
    {
        _runner.On(r => r.FileName == Exe, r =>
        {
            // The list must not refresh before the close has run.
            Assert.Equal(0, _workspaces.Refreshes);
            return FakeProcessRunner.Exited(0, Closed);
        });

        _closer.Use(Repo, Exe);
        var message = await _closer.CloseAsync(Id);

        Assert.Null(message);
        var run = Assert.Single(_runner.Requests);
        Assert.Equal(Exe, run.FileName);
        Assert.Equal(["close", Id, "--json"], run.Arguments);
        Assert.Equal(Repo, run.WorkingDirectory);
        Assert.Equal(1, _workspaces.Refreshes);
    }

    // CLI 0.7.0 refuses to delete uncommitted files without this option; an older one ignores it.
    [Theory]
    [InlineData(true, new[] { "close", Id, "--discard-uncommitted", "--json" })]
    [InlineData(false, new[] { "close", Id, "--json" })]
    [Trait("AC", "close.discard-confirmed")]
    public async Task Close_TellsTheCli_OnlyWhenTheFilesMayBeDeleted(bool discard, string[] arguments)
    {
        _runner.On(r => r.FileName == Exe, FakeProcessRunner.Exited(0, Closed));

        _closer.Use(Repo, Exe);
        var message = await _closer.CloseAsync(Repo, Id, discard);

        Assert.Null(message);
        Assert.Equal(arguments, Assert.Single(_runner.Requests).Arguments);
    }

    [Fact]
    [Trait("AC", "inbox.close-item")]
    public async Task CloseRefused_ReturnsTheClisMessage()
    {
        _runner.On(r => r.FileName == Exe, FakeProcessRunner.Exited(1, Refused));

        _closer.Use(Repo, Exe);
        var message = await _closer.CloseAsync(Id);

        Assert.Equal("feat/w6 has commits that are not in develop.", message);
    }

    // The group reads its other repositories without opening them, so no environment check named an exe for them.
    [Fact]
    [Trait("AC", "overview.row-actions")]
    public async Task Close_InARepositoryThatWasNeverOpened_RunsTheExeOfTheOpenOne()
    {
        const string Other = @"C:\work\other";
        _runner.On(r => r.FileName == Exe, FakeProcessRunner.Exited(0, Closed));

        _closer.Use(Repo, Exe);
        var message = await _closer.CloseAsync(Other, Id);

        Assert.Null(message);
        Assert.Equal(Other, Assert.Single(_runner.Requests).WorkingDirectory);
    }
}
