using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>What the inbox, the rail count and the overview keep of a workspace that has ended (failed-item-needs-workspace).</summary>
public sealed class EndedWorkspaceInboxTests
{
    private const string Other = @"C:\work\other";
    private static readonly Guid S3 = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private readonly ForgeHub _hub = new(null);

    public EndedWorkspaceInboxTests()
    {
        _hub.Apply(new GroupOpened([Repo, Other], Now));
        _hub.Apply(new RepositoryOpened(Repo, Now));
    }

    private static RepositoryRead Read(params WorkspaceInfo[] workspaces) =>
        new(Other, workspaces, true, Now, null, new Dictionary<string, WorkspaceDetail>(), null, Now);

    private void Fail(Guid session, string? workspaceId, string repository = Repo)
    {
        _hub.Apply(new AgentSessionOpened(session, workspaceId, "s", Now) { Repository = repository, IsChat = workspaceId is null });
        _hub.Apply(new AgentSessionEnded(session, false, 1, "boom", Now));
    }

    private IReadOnlyList<Guid> FailedIn(string repository) =>
        [.. InboxBuilder.Build(_hub.State.In(repository)!).Sections.SelectMany(s => s.Items).OfType<FailedSessionItem>().Select(f => f.Session.SessionId)];

    private int OverviewCount => GroupInbox.Build(_hub.State, [Repo, Other]).Count;

    [Fact]
    [Trait("AC", "delete-sync.failed-item")]
    public void WorkspaceLeavesTheList_ItsFailedAgentLeavesTheInboxTheCountAndTheOverview()
    {
        _hub.Apply(new WorkspacesListed([Ws("a")], Now));
        Fail(S1, "a");
        Assert.Equal((1, 1), (InboxBuilder.Build(_hub.State).Count, OverviewCount));

        _hub.Apply(new WorkspacesListed([], Now));

        Assert.Empty(FailedIn(Repo));
        Assert.Equal((0, 0), (InboxBuilder.Build(_hub.State).Count, OverviewCount));
    }

    [Fact]
    [Trait("AC", "delete-sync.failed-item")]
    public void WorkspaceOfAnotherRepositoryLeavesItsList_ItsFailedAgentLeavesTheOverview()
    {
        _hub.Apply(new WorkspacesListed([Ws("a")], Now));
        _hub.Apply(Read(Ws("a")));
        Fail(S2, "a", Other);
        Assert.Equal(1, OverviewCount);

        _hub.Apply(Read());

        Assert.Empty(FailedIn(Other));
        Assert.Equal(0, OverviewCount);
    }

    // Before the first list nobody knows which workspaces ended, so every failure shows.
    [Fact]
    [Trait("AC", "delete-sync.failed-item-kept")]
    public void OnlyTheFailureOfAnEndedWorkspaceGoes_AndOnlyOnceTheListWasRead()
    {
        Fail(S1, "listed");
        Fail(S2, "ended");
        Fail(S3, null);
        Assert.Equal([S1, S2, S3], FailedIn(Repo));

        _hub.Apply(new WorkspacesListed([Ws("listed")], Now));

        Assert.Equal([S1, S3], FailedIn(Repo));
    }

    // An agent that closed its own workspace from a chat still asks, and waits for the answer.
    [Fact]
    [Trait("AC", "delete-sync.permission-kept")]
    public void WorkspaceLeavesTheList_ThePromptOfARunningChatStays_WhileTheFailureGoes()
    {
        _hub.Apply(new WorkspacesListed([Ws("a")], Now));
        Fail(S2, "a");
        _hub.Apply(new AgentSessionOpened(S1, "a", "chat", Now) { IsChat = true, WorkingDirectory = Repo });
        _hub.Apply(new PermissionRequested(Ask(S1, "p1", "git status", PermissionRisk.Normal), Now));

        _hub.Apply(new WorkspacesListed([], Now));

        var item = Assert.Single(InboxBuilder.Build(_hub.State).Sections.SelectMany(s => s.Items));
        Assert.Equal("p1", Assert.IsType<PermissionItem>(item).Permission.Ask.RequestId);
    }
}
