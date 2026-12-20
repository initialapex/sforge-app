using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Groups;

/// <summary>What reads and keeps a repository does so for every repository of the open group, and never for the wrong one.</summary>
public sealed class GroupSourcesTests : IDisposable
{
    private const string A = @"C:\work\a";
    private const string B = @"C:\work\b";
    private static readonly DateTimeOffset T0 = InboxFixture.Now;
    private static readonly Guid S = InboxFixture.S1;

    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    private static WorkspaceInfo Ws(string repository, string id) =>
        InboxFixture.Ws(id) with { Path = repository + @"\.claude\worktrees\" + id };

    private static RepositoryRead Read(string repository, params WorkspaceInfo[] workspaces) =>
        new(repository, workspaces, true, T0, null, new Dictionary<string, WorkspaceDetail>(), null, T0);

    private static ForgeHub GroupAtA()
    {
        var hub = new ForgeHub(null);
        hub.Apply(new GroupOpened([A, B], T0));
        hub.Apply(new RepositoryOpened(A, T0));
        return hub;
    }

    private SessionHistory History(ForgeHub hub) => new(hub, _data, new FakeTimeProvider(T0));

    // A run of the app before: the agent of B's workspace failed.
    private async Task FailInBAsync()
    {
        var hub = GroupAtA();
        using var history = History(hub);
        hub.Apply(Read(B, Ws(B, "w")));
        hub.Apply(new AgentSessionOpened(S, "w", "w-lead", T0) { Repository = B });
        hub.Apply(new AgentSessionEnded(S, false, 1, "boom", T0));
        await history.FlushAsync();
    }

    [Fact]
    public async Task AFailedSessionOfARepositoryNotVisitedYet_IsBackAfterItsFirstRead_InItsInboxOnly()
    {
        await FailInBAsync();
        var hub = GroupAtA();
        using var history = History(hub);
        hub.Apply(new WorkspacesListed([Ws(A, "w")], T0));
        await history.FlushAsync();
        Assert.Empty(hub.State.Sessions);

        hub.Apply(Read(B, Ws(B, "w")));
        await history.FlushAsync();

        Assert.Equal(B, Assert.Single(hub.State.Sessions).Repository);
        Assert.Equal((0, 1), (InboxBuilder.Build(hub.State).Count, InboxBuilder.Build(hub.State.In(B)!).Count));
    }

    [Fact]
    public async Task ASessionOfAnEndedWorkspaceOfTheOtherRepository_LosesItsFiles_AndNotBecauseOfTheCurrentOnesList()
    {
        await FailInBAsync();
        var folder = Path.Combine(_data, "sessions", S.ToString());
        var hub = GroupAtA();
        using var history = History(hub);

        hub.Apply(new WorkspacesListed([], T0));
        hub.Apply(Read(B, Ws(B, "w")) with { Loaded = false, Error = "failed", Workspaces = [] });
        await history.FlushAsync();
        Assert.True(Directory.Exists(folder));

        hub.Apply(Read(B, Ws(B, "other")));
        await history.FlushAsync();
        Assert.False(Directory.Exists(folder));
    }

    // The list of A was on its way to the UI thread when the developer switched.
    [Fact]
    public async Task AListThatArrivesAfterTheSwitch_NeitherShowsNorDeletesAnything()
    {
        await FailInBAsync();
        var hub = GroupAtA();
        using var history = History(hub);
        hub.Apply(Read(B, Ws(B, "w")));
        hub.Apply(new RepositoryOpened(B, T0));

        hub.Apply(new WorkspacesListed([Ws(A, "a1")], T0) { Repository = A });
        hub.Apply(new ListFailed("late", T0) { Repository = A });
        await history.FlushAsync();

        Assert.Equal((B, "w", null), (hub.State.RepositoryPath, Assert.Single(hub.State.Workspaces).Id, hub.State.Error));
        Assert.True(Directory.Exists(Path.Combine(_data, "sessions", S.ToString())));
    }

    [Fact]
    public void ANewTaskOfARepository_LinksToItsWorkspace_AlsoAfterTheSwitch()
    {
        var hub = GroupAtA();
        hub.Apply(new AgentSessionOpened(S, null, "chat", T0) { Repository = A, IsChat = true, IsNewTask = true, WorkingDirectory = A });
        hub.Apply(new RepositoryOpened(B, T0));
        hub.Apply(new WorkspacesListed([Ws(B, "w")], T0));
        hub.Apply(new ChatEventReceived(new WorktreeEntered(S, A + @"\.claude\worktrees\w"), T0));
        Assert.Null(Assert.Single(hub.State.Sessions).WorkspaceId);

        hub.Apply(Read(A, Ws(A, "w")));

        Assert.Equal("w", Assert.Single(hub.State.Sessions).WorkspaceId);
        Assert.Equal(S, WorkspaceSessions.Find(hub.State.In(A)!, "w")!.SessionId);
        Assert.Null(WorkspaceSessions.Find(hub.State, "w"));
    }

    // The feed of a repository that was just left starts with nothing.
    [Fact]
    public void AFeedThatFailsAtFirst_LeavesWhatTheRepositoryHeld()
    {
        var hub = GroupAtA();
        hub.Apply(new WorkspacesListed([Ws(A, "a1")], T0));
        hub.Apply(new DetailsRead("a1", InboxFixture.Req([InboxFixture.Open("q")]), InboxFixture.Verify(), T0));
        hub.Apply(new DraftAnswerSet("a1", "q", new CardAnswer(0, null), T0));
        hub.Apply(new RepositoryOpened(B, T0));

        hub.Apply(Read(A) with { Loaded = false, Error = "failed" });
        Assert.Equal(("a1", "failed"), (Assert.Single(hub.State.In(A)!.Workspaces).Id, hub.State.In(A)!.Error));

        // Its first list comes before the details.
        hub.Apply(Read(A, Ws(A, "a1")));
        Assert.Equal((1, null), (InboxBuilder.Build(hub.State.In(A)!).Count, hub.State.In(A)!.Error));
        Assert.Single(hub.State.In(A)!.Drafts);
    }

    [Theory]
    [InlineData(@"C:\work\a\")]
    [InlineData(@"c:\WORK\a")]
    public void ASpellingOfTheSameFolder_IsTheSameRepository(string spelling)
    {
        Assert.True(RepositoryPaths.Same(A, spelling));
        Assert.Equal(RepositoryPaths.Comparer.GetHashCode(A), RepositoryPaths.Comparer.GetHashCode(spelling));
        var hub = GroupAtA();
        Assert.Same(hub.State, hub.State.In(spelling));
    }
}
