using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The details slice of the hub (detail-input-shape decision).</summary>
public sealed class HubDetailsTests
{
    private const string Repo = @"C:\work\repo";
    private static readonly DateTimeOffset T0 = new(2026, 12, 11, 12, 0, 0, TimeSpan.FromHours(8));

    private readonly ForgeHub _hub = new(null);
    private readonly List<HubChangedEventArgs> _events = [];
    private readonly WorkspaceInfo _a = Ws("a");
    private readonly WorkspaceInfo _b = Ws("b");

    public HubDetailsTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, T0));
        _hub.Apply(new WorkspacesListed([_a, _b], T0));
        _hub.Changed += (_, e) => _events.Add(e);
    }

    private static WorkspaceInfo Ws(string id) =>
        new(id, "Title " + id, "feat", "spec", "feat/" + id, Repo + @"\.claude\worktrees\" + id, AgentActivity.Idle, null);

    private static ReqView Req(string goal) => new(
        @"C:\w\.sforge\req.md",
        new Dictionary<string, string> { ["id"] = "a" },
        goal,
        [],
        [],
        [],
        new ProgressView([], null, 0, 0));

    private static VerifyList Verify(string head) => new(head, [], new VerifySummary(0, 0, 0, 0, 0, 0));

    [Fact]
    [Trait("AC", "hub.details")]
    public void FirstRead_AddsTheDetail()
    {
        var req = Req("g1");
        var verify = Verify("h1");

        _hub.Apply(new DetailsRead("a", req, verify, T0.AddSeconds(1)));

        var e = Assert.Single(_events);
        var detail = e.State.Details["a"];
        Assert.Equal(new WorkspaceDetail("a", req, verify, T0.AddSeconds(1), null), detail);
        Assert.Single(e.State.Details);
        Assert.Equal<HubChange>([new DetailChanged("a", null, detail)], e.Changes);
        Assert.Same(e.State, _hub.State);
    }

    [Fact]
    [Trait("AC", "hub.details")]
    public void ReadWithoutReq_KeepsTheReq_AndReplacesVerify()
    {
        var req = Req("g1");
        _hub.Apply(new DetailsRead("a", req, Verify("h1"), T0));
        var before = _hub.State.Details["a"];
        var verify2 = Verify("h2");

        _hub.Apply(new DetailsRead("a", null, verify2, T0.AddSeconds(5)));

        var after = _hub.State.Details["a"];
        Assert.Same(req, after.Req);
        Assert.Same(verify2, after.Verify);
        Assert.Equal(T0.AddSeconds(5), after.ReadAt);
        Assert.Equal<HubChange>([new DetailChanged("a", before, after)], _events[^1].Changes);
    }

    [Fact]
    public void TheRunCommand_FollowsEveryRead_AndStaysWhenOneFails()
    {
        _hub.Apply(new DetailsRead("a", Req("g1"), Verify("h1"), T0) { RunCommand = "run" });
        _hub.Apply(new DetailsFailed("a", "no", T0));
        Assert.Equal("run", _hub.State.Details["a"].RunCommand);

        _hub.Apply(new DetailsRead("a", null, Verify("h1"), T0));
        Assert.Null(_hub.State.Details["a"].RunCommand);
    }

    [Fact]
    [Trait("AC", "hub.details")]
    public void ReadWithoutVerify_KeepsTheVerify()
    {
        var verify = Verify("h1");
        _hub.Apply(new DetailsRead("a", Req("g1"), verify, T0));
        var req2 = Req("g2");

        _hub.Apply(new DetailsRead("a", req2, null, T0.AddSeconds(5)));

        Assert.Same(req2, _hub.State.Details["a"].Req);
        Assert.Same(verify, _hub.State.Details["a"].Verify);
    }

    [Fact]
    [Trait("AC", "hub.details")]
    public void Failure_SetsTheError_KeepsTheViews_AndTheNextReadClearsIt()
    {
        var req = Req("g1");
        var verify = Verify("h1");
        _hub.Apply(new DetailsRead("a", req, verify, T0));
        var before = _hub.State.Details["a"];

        _hub.Apply(new DetailsFailed("a", "boom", T0.AddSeconds(2)));

        var failed = _hub.State.Details["a"];
        Assert.Equal("boom", failed.Error);
        Assert.Same(req, failed.Req);
        Assert.Same(verify, failed.Verify);
        Assert.Equal<HubChange>([new DetailChanged("a", before, failed)], _events[^1].Changes);

        _hub.Apply(new DetailsRead("a", null, Verify("h2"), T0.AddSeconds(3)));

        Assert.Null(_hub.State.Details["a"].Error);
        Assert.Same(req, _hub.State.Details["a"].Req);
    }

    [Fact]
    [Trait("AC", "hub.details")]
    public void FirstReadThatFails_AddsADetailWithOnlyTheError()
    {
        _hub.Apply(new DetailsFailed("b", "boom", T0.AddSeconds(2)));

        var detail = _hub.State.Details["b"];
        Assert.Null(detail.Req);
        Assert.Null(detail.Verify);
        Assert.Equal("boom", detail.Error);
        Assert.Equal<HubChange>([new DetailChanged("b", null, detail)], _events[^1].Changes);
    }

    [Fact]
    [Trait("AC", "hub.details")]
    public void InputsForAWorkspaceThatIsNotListed_ChangeNothing()
    {
        var state = _hub.State;

        _hub.Apply(new DetailsRead("gone", Req("g"), Verify("h"), T0));
        _hub.Apply(new DetailsFailed("gone", "boom", T0));

        Assert.Same(state.Details, _hub.State.Details);
        Assert.Empty(_hub.State.Details);
        Assert.All(_events, e => Assert.Empty(e.Changes));
    }

    [Fact]
    [Trait("AC", "hub.details")]
    public void AListWithoutTheWorkspace_RemovesItsDetail_AfterTheWorkspace()
    {
        _hub.Apply(new DetailsRead("a", Req("g1"), Verify("h1"), T0));
        _hub.Apply(new DetailsRead("b", Req("g2"), Verify("h2"), T0));
        var detailA = _hub.State.Details["a"];

        _hub.Apply(new WorkspacesListed([_b], T0.AddSeconds(10)));

        Assert.Equal(["b"], _hub.State.Details.Keys);
        Assert.Equal<HubChange>([new WorkspaceRemoved(_a), new DetailChanged("a", detailA, null)], _events[^1].Changes);
    }

    [Fact]
    [Trait("AC", "hub.details")]
    public void AListThatKeepsTheWorkspace_KeepsItsDetail()
    {
        _hub.Apply(new DetailsRead("a", Req("g1"), Verify("h1"), T0));
        var detail = _hub.State.Details["a"];

        _hub.Apply(new WorkspacesListed([_a with { Phase = "target" }, _b], T0.AddSeconds(10)));

        Assert.Same(detail, _hub.State.Details["a"]);
        Assert.DoesNotContain(_events[^1].Changes, c => c is DetailChanged);
    }

    [Fact]
    [Trait("AC", "hub.details")]
    public void AnotherRepository_RemovesEveryDetail()
    {
        _hub.Apply(new DetailsRead("a", Req("g1"), Verify("h1"), T0));
        _hub.Apply(new DetailsRead("b", Req("g2"), Verify("h2"), T0));
        var detailA = _hub.State.Details["a"];
        var detailB = _hub.State.Details["b"];

        _hub.Apply(new RepositoryOpened(@"C:\work\other", T0.AddSeconds(10)));

        Assert.Empty(_hub.State.Details);
        var changes = _events[^1].Changes;
        Assert.Equal<HubChange>(
            [new RepositoryChanged(@"C:\work\other"), new WorkspaceRemoved(_a), new WorkspaceRemoved(_b)],
            changes.Take(3));
        Assert.Equal(
            new HashSet<HubChange> { new DetailChanged("a", detailA, null), new DetailChanged("b", detailB, null) },
            changes.Skip(3).ToHashSet());
        Assert.Equal(5, changes.Count);
    }

    [Fact]
    [Trait("AC", "hub.details")]
    public void ASnapshot_IsNotChangedByLaterInputs()
    {
        _hub.Apply(new DetailsRead("a", Req("g1"), Verify("h1"), T0));
        var snapshot = _hub.State;
        var detail = snapshot.Details["a"];

        _hub.Apply(new DetailsRead("b", Req("g2"), Verify("h2"), T0));
        _hub.Apply(new DetailsFailed("a", "boom", T0));
        _hub.Apply(new WorkspacesListed([], T0));

        Assert.Single(snapshot.Details);
        Assert.Same(detail, snapshot.Details["a"]);
        Assert.Null(snapshot.Details["a"].Error);
    }
}
