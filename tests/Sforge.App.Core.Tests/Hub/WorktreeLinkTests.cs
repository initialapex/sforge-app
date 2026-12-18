using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>
/// A chat links to a workspace the moment its agent enters the workspace's worktree (link-on-enter, chats-only), not
/// only when sforge list names the chat's session.
/// </summary>
public sealed class WorktreeLinkTests
{
    private const string Root = @"C:\r";

    private static readonly Guid Chat = Guid.Parse("c4a70000-0000-4000-8000-000000000001");
    private static readonly Guid Lead = Guid.Parse("c4a70000-0000-4000-8000-000000000002");
    private static readonly Guid Linked = Guid.Parse("c4a70000-0000-4000-8000-000000000003");

    // The workspace of the cases: its worktree, and no sessions in the list yet.
    private static readonly WorkspaceInfo W = Workspace("20261218-w", @"C:\r\.claude\worktrees\w");

    private readonly ForgeHub _hub = new(null);
    private readonly List<HubChange> _changes = [];

    public WorktreeLinkTests()
    {
        _hub.Apply(new RepositoryOpened(Root, Now));
        _hub.Changed += (_, e) => _changes.AddRange(e.Changes);
    }

    private HubState State => _hub.State;

    private AgentSessionInfo SessionOf(Guid id) => Assert.Single(State.Sessions, s => s.SessionId == id);

    // A workspace in the given worktree whose sessions, as sforge list reports them, are the given ids (none by default).
    private static WorkspaceInfo Workspace(string id, string path, params string[] sessions) =>
        Ws(id) with { Path = path, Sessions = new ListedSessions(sessions.Select(s => new ListedSession(s, AgentActivity.Running, Now))) };

    private void List(params WorkspaceInfo[] workspaces) => _hub.Apply(new WorkspacesListed(workspaces, Now));

    // A chat as the conversations start it: no workspace, in the repository's root, its turn running.
    private void OpenChat(Guid id)
    {
        _hub.Apply(new AgentSessionOpened(id, null, "chat-" + id.ToString("N")[..4], Now) { IsChat = true, WorkingDirectory = Root });
        _hub.Apply(new MessageSent(id, "make X", Now));
    }

    private void Enter(Guid id, string path) => _hub.Apply(new ChatEventReceived(new WorktreeEntered(id, path), Now));

    private List<ChatLinked> Links() => [.. _changes.OfType<ChatLinked>()];

    [Fact]
    [Trait("AC", "chats.link-on-enter")]
    public void EnteringTheWorkspacesWorktree_LinksTheChat_WhateverTheCaseAndSeparators()
    {
        OpenChat(Chat);
        List(W);
        _changes.Clear();

        Enter(Chat, "c:/r/.claude/worktrees/w/");

        Assert.Contains(_changes, c => c is AgentSessionChanged changed && changed.After.SessionId == Chat && changed.After.WorkspaceId == W.Id);
        Assert.Contains(new ChatLinked(Chat, W.Id), _changes);
        Assert.Equal(W.Id, SessionOf(Chat).WorkspaceId);
    }

    [Fact]
    [Trait("AC", "chats.link-on-enter")]
    public void EnteringTheSameWorktreeAgain_ChangesNothing()
    {
        OpenChat(Chat);
        List(W);
        Enter(Chat, "c:/r/.claude/worktrees/w/");
        Assert.Equal(W.Id, SessionOf(Chat).WorkspaceId);
        _changes.Clear();

        Enter(Chat, "c:/r/.claude/worktrees/w/");

        Assert.Empty(_changes);
    }

    [Fact]
    [Trait("AC", "chats.link-on-enter-later")]
    public void AWorktreeNotListedYet_LinksWithTheFirstListThatHasIt()
    {
        OpenChat(Chat);
        List();

        Enter(Chat, W.Path);
        Assert.Empty(Links());

        List(W);

        Assert.Equal([new ChatLinked(Chat, W.Id)], Links());
        Assert.Equal(W.Id, SessionOf(Chat).WorkspaceId);
    }

    [Fact]
    [Trait("AC", "chats.link-on-enter-later")]
    public void TheSameListAgain_DoesNotLinkASecondTime()
    {
        OpenChat(Chat);
        List();
        Enter(Chat, W.Path);
        List(W);
        Assert.Equal([new ChatLinked(Chat, W.Id)], Links());
        _changes.Clear();

        List(W);

        Assert.Empty(Links());
    }

    // The unlinked chat beside them shows that entering W2 links a chat at all; only the workspace's own session and
    // the chat already linked to W1 stay where they are.
    [Fact]
    [Trait("AC", "chats.link-only-chats")]
    public void AWorkspacesSession_AndALinkedChat_StayWithTheirWorkspace_WhenTheyEnterAnother()
    {
        var w1 = Workspace("20261218-w1", @"C:\r\.claude\worktrees\w1", Linked.ToString());
        var w2 = Workspace("20261218-w2", @"C:\r\.claude\worktrees\w2");
        _hub.Apply(new AgentSessionOpened(Lead, w1.Id, w1.Id + "-lead", Now));
        _hub.Apply(new MessageSent(Lead, "go", Now));
        OpenChat(Linked);
        OpenChat(Chat);
        List(w1, w2);
        Assert.Equal(w1.Id, SessionOf(Linked).WorkspaceId);
        _changes.Clear();

        Enter(Lead, w2.Path);
        Enter(Linked, w2.Path);
        Enter(Chat, w2.Path);

        Assert.Equal([new ChatLinked(Chat, w2.Id)], Links());
        Assert.Equal((w1.Id, w1.Id), (SessionOf(Lead).WorkspaceId, SessionOf(Linked).WorkspaceId));
        Assert.False(SessionOf(Lead).IsChat);
    }

    [Fact]
    [Trait("AC", "workspaces.state-before-hook")]
    public void AChatLinkedByEnteringTheWorktree_IsTheWorkspacesRunningAgent_BeforeAnyHookWrote()
    {
        List(W);
        OpenChat(Chat);

        Enter(Chat, W.Path);

        Assert.Equal(Chat, WorkspaceSessions.Find(State, W.Id)?.SessionId);
        Assert.Equal(SessionActivity.Working, WorkspaceStatus.Of(State, State.Workspaces[0]).Activity);
    }

    [Fact]
    [Trait("AC", "workspaces.state-before-hook")]
    public void AChatLinkedByEnteringTheWorktree_WaitsForTheDeveloper_WhileItsPromptIsOpen()
    {
        List(W);
        OpenChat(Chat);
        Enter(Chat, W.Path);

        _hub.Apply(new PermissionRequested(Ask(Chat, "p1", "git push", PermissionRisk.Normal), Now));

        Assert.Equal(Chat, WorkspaceSessions.Find(State, W.Id)?.SessionId);
        Assert.Equal(SessionActivity.Waiting, WorkspaceStatus.Of(State, State.Workspaces[0]).Activity);
    }
}
