using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Groups;

/// <summary>Two repositories with a workspace of the same id never share an agent (session-repository decision).</summary>
public sealed class GroupSameIdTests
{
    private const string A = @"C:\work\a";
    private const string B = @"C:\work\b";
    private const string Id = "20261219-guard";
    private static readonly DateTimeOffset T0 = InboxFixture.Now;

    private readonly ForgeHub _hub = new(null);
    private readonly FakeSessionLauncher _launcher = new();
    private readonly AgentSessions _sessions;

    public GroupSameIdTests()
    {
        _sessions = new AgentSessions(_hub, _launcher.Create, new FakePermissionEvents(), new FakeTimeProvider(T0));
        _sessions.Use(ConversationFixture.SforgeExe);
        _hub.Apply(new GroupOpened([A, B], T0));
        _hub.Apply(new RepositoryOpened(A, T0));
        _hub.Apply(new WorkspacesListed([Ws(A)], T0));
        _hub.Apply(new RepositoryRead(B, [Ws(B)], true, T0, null, new Dictionary<string, WorkspaceDetail>(), [], T0));
    }

    private static WorkspaceInfo Ws(string repository) =>
        InboxFixture.Ws(Id, "implement") with { Path = repository + @"\.claude\worktrees\" + Id };

    [Fact]
    [Trait("AC", "group-hub.same-id")]
    public async Task AMessageToTheOtherRepositorysWorkspace_StartsItsOwnClaude()
    {
        Assert.True(await _sessions.SendAsync(Id, "for a"));
        Assert.Equal(A, Assert.Single(_hub.State.Sessions).Repository);

        _hub.Apply(new RepositoryOpened(B, T0));
        _hub.Apply(new WorkspacesListed([Ws(B)], T0));
        Assert.Null(WorkspaceSessions.Find(_hub.State, Id));
        Assert.True(await _sessions.SendAsync(Id, "for b"));

        Assert.Equal(2, _launcher.Created.Count);
        Assert.Equal(["for a"], _launcher.Created[0].Sent);
        Assert.Equal(["for b"], _launcher.Created[1].Sent);
        Assert.Equal(Ws(B).Path, _launcher.Created[1].Spec.WorkingDirectory);
        Assert.Equal(_launcher.Created[1].SessionId, WorkspaceSessions.Find(_hub.State, Id)!.SessionId);
        Assert.Equal(_launcher.Created[0].SessionId, WorkspaceSessions.Find(_hub.State.In(A)!, Id)!.SessionId);
    }

    [Fact]
    [Trait("AC", "group-hub.same-id")]
    public async Task APermissionPrompt_IsInTheInboxOfItsRepositoryOnly()
    {
        await _sessions.SendAsync(Id, "for a");
        _hub.Apply(new PermissionRequested(InboxFixture.Ask(_launcher.Created[0].SessionId, "p1", "git push", PermissionRisk.Normal), T0));

        Assert.Equal((1, 0), (InboxBuilder.Build(_hub.State).Count, InboxBuilder.Build(_hub.State.In(B)!).Count));

        _hub.Apply(new RepositoryOpened(B, T0));
        Assert.Equal((1, 0), (InboxBuilder.Build(_hub.State.In(A)!).Count, InboxBuilder.Build(_hub.State).Count));
        Assert.Equal(1, GroupInbox.Build(_hub.State, [A, B]).Count);
    }

    [Fact]
    [Trait("AC", "group-hub.same-id")]
    public async Task AChatOfTheOtherRepository_ThatFailed_WaitsThereOnly()
    {
        var chat = await _sessions.StartChatAsync("hello");
        _hub.Apply(new AgentSessionEnded(chat!.Value, false, 1, "boom", T0));
        _hub.Apply(new RepositoryOpened(B, T0));

        Assert.Equal(0, InboxBuilder.Build(_hub.State).Count);
        var item = Assert.Single(GroupInbox.Build(_hub.State, [A, B]).Items);
        Assert.Equal((A, InboxSectionKey.Stops), (item.Repository, item.Section));
    }

    [Fact]
    [Trait("AC", "overview.waiting")]
    public void TheGroupsInbox_OrdersBySectionThenByTheGroupsOrder()
    {
        _hub.Apply(new DetailsRead(Id, InboxFixture.Req([InboxFixture.Open("q"), InboxFixture.Open("r")]), InboxFixture.Verify(), T0));
        var merged = InboxFixture.Ws("b-merged", "pr");
        _hub.Apply(new RepositoryRead(
            B,
            [Ws(B), merged],
            true,
            T0,
            null,
            new Dictionary<string, WorkspaceDetail> { [Id] = InboxFixture.Detail(Id, InboxFixture.Req([InboxFixture.Open("x")])) },
            [merged.Id],
            T0));

        var inbox = GroupInbox.Build(_hub.State, [B, A]);

        Assert.Equal(
            [(B, InboxSectionKey.Decide), (A, InboxSectionKey.Decide), (B, InboxSectionKey.Close)],
            inbox.Items.Select(i => (i.Repository, i.Section)));
        Assert.Equal(4, inbox.Count);
    }
}
