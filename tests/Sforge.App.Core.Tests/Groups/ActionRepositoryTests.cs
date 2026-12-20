using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Groups;

/// <summary>
/// An action keeps the repository it was started in: what it does after the developer switched to another one still
/// reaches its own repository, also when both have a workspace of the same id.
/// </summary>
public sealed class ActionRepositoryTests
{
    private const string A = @"C:\work\a";
    private const string B = @"C:\work\b";
    private const string ExeA = @"C:\a\sforge.exe";
    private const string ExeB = @"C:\b\sforge.exe";
    private const string Id = "20261219-guard";
    private static readonly DateTimeOffset T0 = InboxFixture.Now;
    private static readonly CardAnswer First = new(0, null);

    private readonly ForgeHub _hub = new(null);
    private readonly FakeSessionLauncher _launcher = new();
    private readonly FakeProcessRunner _runner = new();
    private readonly AgentSessions _sessions;

    // The action was started in A; the developer is in B now.
    public ActionRepositoryTests()
    {
        _sessions = new AgentSessions(_hub, _launcher.Create, new FakePermissionEvents(), new FakeTimeProvider(T0), sforge: new KnownExe());
        _hub.Apply(new GroupOpened([A, B], T0));
        _hub.Apply(new RepositoryOpened(A, T0));
        _hub.Apply(new WorkspacesListed([Ws(A)], T0));
        _hub.Apply(new DetailsRead(Id, InboxFixture.Req([InboxFixture.Open("q")]), InboxFixture.Verify(), T0));
        _hub.Apply(new RepositoryRead(
            B,
            [Ws(B)],
            true,
            T0,
            null,
            new Dictionary<string, WorkspaceDetail> { [Id] = InboxFixture.Detail(Id, InboxFixture.Req([InboxFixture.Open("q")])) },
            [],
            T0));
        _sessions.Use(ExeA, A);
        _hub.Apply(new RepositoryOpened(B, T0));
        _sessions.Use(ExeB, B);
    }

    private static WorkspaceInfo Ws(string repository) =>
        InboxFixture.Ws(Id, "implement") with { Path = repository + @"\.claude\worktrees\" + Id };

    private ReviewDraft? DraftIn(string repository) => _hub.State.In(repository)!.Drafts.GetValueOrDefault(Id);

    [Fact]
    public void AnswersSent_AreRecordedInTheirRepositoryOnly()
    {
        IReadOnlyList<HubChange> changes = [];
        _hub.Changed += (_, e) => changes = e.Changes;

        _hub.Apply(new DraftSent(Id, new Dictionary<string, CardAnswer> { ["q"] = First }, T0) { Repository = A });

        Assert.Equal(First, DraftIn(A)!.Sent!.Answers["q"]);
        Assert.Null(DraftIn(B));
        Assert.Equal([new SliceChanged(A)], changes);
    }

    [Fact]
    public void AnAnswer_IsSetAndClearedInItsRepositoryOnly()
    {
        _hub.Apply(new DraftAnswerSet(Id, "q", First, T0) { Repository = B });
        _hub.Apply(new DraftAnswerSet(Id, "q", new CardAnswer(1, null), T0) { Repository = A });
        Assert.Equal((1, 0), (DraftIn(A)!.Answers["q"].Option, DraftIn(B)!.Answers["q"].Option));

        _hub.Apply(new DraftAnswerCleared(Id, "q", T0) { Repository = A });

        Assert.Null(DraftIn(A));
        Assert.Equal(First, DraftIn(B)!.Answers["q"]);
    }

    [Fact]
    public void AnAnswerOfARepositoryTheHubNoLongerHolds_ChangesNothing()
    {
        var before = _hub.State;

        _hub.Apply(new DraftSent(Id, new Dictionary<string, CardAnswer> { ["q"] = First }, T0) { Repository = @"C:\work\gone" });

        Assert.Same(before, _hub.State);
    }

    [Fact]
    public async Task AnIssuesTask_StartsInTheRepositoryAndWithTheExeItWasAskedFor()
    {
        var session = await _sessions.StartIssueTaskAsync(A, 7, "Fix it");

        Assert.Equal((A, session), (Assert.Single(_hub.State.Sessions).Repository, _hub.State.Sessions[0].SessionId));
        Assert.Equal((A, ExeA), (_launcher.Created[0].Spec.WorkingDirectory, _launcher.Created[0].Spec.SforgeExe));
    }

    [Fact]
    public async Task AMessage_ReachesTheWorkspaceOfItsRepository()
    {
        Assert.True(await _sessions.SendAsync(A, Id, "for a"));

        Assert.Equal((Ws(A).Path, ExeA), (_launcher.Created[0].Spec.WorkingDirectory, _launcher.Created[0].Spec.SforgeExe));
        Assert.Null(WorkspaceSessions.Find(_hub.State, Id));
    }

    [Fact]
    public async Task EndingAWorkspacesAgent_StopsTheOneOfItsRepository()
    {
        await _sessions.SendAsync(A, Id, "for a");
        await _sessions.SendAsync(B, Id, "for b");

        await _sessions.EndWorkspaceSessionAsync(A, Id);

        Assert.Equal((1, 0), (_launcher.Created[0].Stops, _launcher.Created[1].Stops));
    }

    [Theory]
    [InlineData("preview")]
    [InlineData("abandon")]
    [InlineData("close")]
    public async Task TheCli_RunsInTheRepositoryTheActionNames(string action)
    {
        var workspaces = new FakeWorkspaceSource();
        var abandoner = new WorkspaceAbandoner(_runner, workspaces);
        var closer = new WorkspaceCloser(_runner, workspaces);
        foreach (var (repository, exe) in new[] { (A, ExeA), (B, ExeB) })
        {
            abandoner.Use(repository, exe);
            closer.Use(repository, exe);
        }

        _ = action switch
        {
            "preview" => (await abandoner.PreviewAsync(A, Id, Ws(A).Path)).Error,
            "abandon" => await abandoner.AbandonAsync(A, Id, null),
            _ => await closer.CloseAsync(A, Id),
        };

        var run = Assert.Single(_runner.Requests, r => r.FileName != "git");
        Assert.Equal((A, ExeA), (run.WorkingDirectory, run.FileName));
    }

    private sealed class KnownExe : Core.Cli.ISforgeFinder
    {
        public Task<string> FindAsync(string known, string folder, CancellationToken cancellationToken = default) => Task.FromResult(known);
    }
}
