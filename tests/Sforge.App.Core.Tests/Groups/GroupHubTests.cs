using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Groups;

/// <summary>The hub keeps a slice of every repository of the open group (group-slices decision).</summary>
public sealed class GroupHubTests
{
    private const string A = @"C:\work\a";
    private const string B = @"C:\work\b";
    private const string C = @"C:\work\c";
    private static readonly DateTimeOffset T0 = InboxFixture.Now;

    private readonly ForgeHub _hub = new(null);

    private static WorkspaceInfo Ws(string id, string phase = "spec") => InboxFixture.Ws(id, phase);

    private void OpenGroupAtA()
    {
        _hub.Apply(new GroupOpened([A, B, C], T0));
        _hub.Apply(new RepositoryOpened(A, T0));
        _hub.Apply(new WorkspacesListed([Ws("a1")], T0));
    }

    private void PickOnA1()
    {
        _hub.Apply(new DetailsRead("a1", InboxFixture.Req([InboxFixture.Open("q")]), InboxFixture.Verify(), T0));
        _hub.Apply(new DraftAnswerSet("a1", "q", new CardAnswer(1, null), T0));
    }

    private static RepositoryRead Read(string repository, params WorkspaceInfo[] workspaces) => new(
        repository,
        workspaces,
        true,
        T0,
        null,
        workspaces.ToDictionary(w => w.Id, w => InboxFixture.Detail(w.Id, InboxFixture.Req([InboxFixture.Open("q")]))),
        [.. workspaces.Where(w => w.Phase == "pr").Select(w => w.Id)],
        T0);

    [Fact]
    [Trait("AC", "group-hub.slices")]
    public void AReadOfAnotherRepository_FillsItsSlice_AndLeavesTheCurrentOne()
    {
        OpenGroupAtA();
        HubChangedEventArgs? seen = null;
        _hub.Changed += (_, e) => seen = e;

        _hub.Apply(Read(B, Ws("b1"), Ws("b2", "pr")));

        var state = _hub.State;
        Assert.Equal((A, "a1"), (state.RepositoryPath, Assert.Single(state.Workspaces).Id));
        Assert.Contains(new SliceChanged(B), seen!.Changes);
        var b = state.In(B)!;
        Assert.Equal(B, b.RepositoryPath);
        Assert.Equal(["b1", "b2"], b.Workspaces.Select(w => w.Id));
        Assert.Equal(["b1", "b2"], b.Details.Keys.Order());
        Assert.Equal(["b2"], b.Merged);
        Assert.True(b.Loaded);
        Assert.Equal(3, InboxBuilder.Build(b).Count);
        Assert.False(state.In(C)!.Loaded);
        Assert.Equal(["a1"], state.In(A.ToUpperInvariant())!.Workspaces.Select(w => w.Id));
        Assert.Null(state.In(@"C:\work\other"));
    }

    [Fact]
    [Trait("AC", "group-hub.slices")]
    public void Switching_ShowsTheOtherRepositoryAtOnce_AndKeepsTheUnsentPicks()
    {
        OpenGroupAtA();
        PickOnA1();
        _hub.Apply(Read(B, Ws("b1")));
        HubChangedEventArgs? seen = null;
        _hub.Changed += (_, e) => seen = e;

        _hub.Apply(new RepositoryOpened(B, T0));

        Assert.Equal((B, true, "b1"), (_hub.State.RepositoryPath, _hub.State.Loaded, Assert.Single(_hub.State.Workspaces).Id));
        Assert.Empty(_hub.State.Drafts);
        Assert.Contains(new RepositoryChanged(B), seen!.Changes);
        Assert.Contains(seen.Changes, c => c is WorkspaceRemoved { Workspace.Id: "a1" });
        Assert.Contains(seen.Changes, c => c is WorkspaceAdded { Workspace.Id: "b1" });
        Assert.Equal(["a1"], _hub.State.In(A)!.Workspaces.Select(w => w.Id));

        // A list of B while A waits must not prune A's picks.
        _hub.Apply(new WorkspacesListed([Ws("b1")], T0));
        _hub.Apply(Read(A, Ws("a1")));
        _hub.Apply(new RepositoryOpened(A, T0));

        Assert.Equal(new CardAnswer(1, null), _hub.State.Drafts["a1"].Answers["q"]);
        Assert.Equal(["b1"], _hub.State.In(B)!.Workspaces.Select(w => w.Id));
    }

    [Fact]
    [Trait("AC", "group-hub.slices")]
    public void APickOfAWorkspaceThatEndedMeanwhile_GoesWithIt()
    {
        OpenGroupAtA();
        PickOnA1();
        _hub.Apply(new RepositoryOpened(B, T0));
        Assert.Single(_hub.State.In(A)!.Drafts);

        _hub.Apply(Read(A, Ws("a2")));

        Assert.Empty(_hub.State.In(A)!.Drafts);
    }

    [Theory]
    [InlineData(A)]
    [InlineData(@"C:\work\other")]
    [Trait("AC", "group-hub.slices")]
    public void ALateRead_ChangesNothing(string repository)
    {
        OpenGroupAtA();

        _hub.Apply(Read(repository, Ws("late")));

        Assert.Equal(["a1"], _hub.State.Workspaces.Select(w => w.Id));
        Assert.Equal([B, C], _hub.State.Others.Keys.Order());
        Assert.All(_hub.State.Others.Values, s => Assert.Empty(s.Workspaces));
    }

    [Fact]
    [Trait("AC", "group-hub.slices")]
    public void AReadWithoutAMergeCheck_KeepsWhatWasMerged()
    {
        OpenGroupAtA();
        _hub.Apply(Read(B, Ws("b1", "pr")));

        _hub.Apply(Read(B, Ws("b1", "pr")) with { Merged = null });

        Assert.Equal(["b1"], _hub.State.In(B)!.Merged);
    }

    [Fact]
    [Trait("AC", "group-hub.slices")]
    public void ClosingTheGroup_LeavesTheCurrentRepositoryOnly()
    {
        OpenGroupAtA();
        _hub.Apply(Read(B, Ws("b1")));

        _hub.Apply(new GroupClosed(T0));

        Assert.Empty(_hub.State.Others);
        Assert.Equal(["a1"], _hub.State.Workspaces.Select(w => w.Id));
        Assert.Null(_hub.State.In(B));
    }

    [Fact]
    [Trait("AC", "group-hub.slices")]
    public void ChangingTheGroup_KeepsTheRepositoriesThatStay()
    {
        OpenGroupAtA();
        _hub.Apply(Read(B, Ws("b1")));

        _hub.Apply(new GroupOpened([B, A], T0));

        Assert.Equal([B], _hub.State.Others.Keys);
        Assert.Equal(["b1"], _hub.State.In(B)!.Workspaces.Select(w => w.Id));
        Assert.Equal(["a1"], _hub.State.Workspaces.Select(w => w.Id));
    }

    [Fact]
    [Trait("AC", "group-hub.slices")]
    public void WithoutAGroup_AnotherRepositoryStartsEmpty()
    {
        _hub.Apply(new RepositoryOpened(A, T0));
        _hub.Apply(new WorkspacesListed([Ws("a1")], T0));

        _hub.Apply(new RepositoryOpened(B, T0));

        Assert.Empty(_hub.State.Workspaces);
        Assert.Empty(_hub.State.Others);
        Assert.False(_hub.State.Loaded);
        Assert.Same(_hub.State, _hub.State.In(B));
    }
}
