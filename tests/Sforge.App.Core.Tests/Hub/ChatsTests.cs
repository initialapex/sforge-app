using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>Chats started from the 對話 page: in the repository's root, linked when they open a workspace (chat-design).</summary>
public sealed class ChatsTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    private readonly ConversationFixture _f = new();

    private HubState State => _f.Hub.State;

    private AgentSessionInfo SessionOf(Guid id) => Assert.Single(State.Sessions, s => s.SessionId == id);

    // A new workspace whose sessions, as sforge list reports them, include the given id.
    private static WorkspaceInfo Opened(string id, string sessionId) =>
        Ws(id) with { Sessions = new ListedSessions([new ListedSession(sessionId, AgentActivity.Running, Now)]) };

    private void ListWith(WorkspaceInfo workspace) => _f.Hub.Apply(new WorkspacesListed([_f.W, workspace], Now));

    private async Task<Guid> StartChatAsync(string text)
    {
        var id = await _f.Conversations.StartChatAsync(text);
        Assert.NotNull(id);
        return id.Value;
    }

    // A chat as the hub sees it after the conversations started it: no workspace, in the repository's root.
    private void OpenChat(Guid id, string text)
    {
        _f.Hub.Apply(new AgentSessionOpened(id, null, "chat-20261211-120000", Now) { IsChat = true, WorkingDirectory = Repo });
        _f.Hub.Apply(new MessageSent(id, text, Now));
    }

    [Fact]
    [Trait("AC", "chats.new-in-main")]
    public async Task StartChat_StartsANewSession_InTheRepositoryRoot_WithoutAWorkspace()
    {
        var id = await StartChatAsync("look at X\nmore");

        var claude = Assert.Single(_f.Launcher.Created);
        Assert.Equal(id, claude.Spec.SessionId);
        Assert.Equal(Repo, claude.Spec.WorkingDirectory);
        Assert.False(claude.Spec.Resume);
        Assert.Matches(@"^chat-\d{8}-\d{6}$", claude.Spec.Name);
        Assert.True(claude.Started);
        Assert.Equal(["look at X\nmore"], claude.Sent);

        var session = SessionOf(id);
        Assert.Equal(((string?)null, true, (string?)Repo, AgentSessionState.Running), (session.WorkspaceId, session.IsChat, session.WorkingDirectory, session.State));
        Assert.True(State.Transcripts[id].TurnRunning);
        Assert.Equal("look at X\nmore", Assert.IsType<DeveloperMessage>(Assert.Single(State.Transcripts[id].Entries)).Text);
    }

    [Fact]
    [Trait("AC", "chats.new-in-main")]
    public async Task StartChat_GivesEveryChatANewSessionId()
    {
        var first = await StartChatAsync("one");
        var second = await StartChatAsync("two");

        Assert.NotEqual(first, second);
        Assert.DoesNotContain(_f.W.Id, State.Sessions.Select(s => s.WorkspaceId));
    }

    [Fact]
    [Trait("AC", "chats.new-in-main")]
    public async Task ASecondChat_StartsAtOnce_WhileTheFirstRuns()
    {
        var first = await StartChatAsync("one");
        Assert.True(State.Transcripts[first].TurnRunning);

        var second = (await _f.Conversations.StartChatAsync("two").WaitAsync(Limit))!.Value;

        Assert.Equal(2, _f.Launcher.Created.Count);
        Assert.All(_f.Launcher.Created, c => Assert.True(c.Started));
        Assert.Equal(["two"], _f.Launcher.Created[1].Sent);
        Assert.Equal([AgentSessionState.Running, AgentSessionState.Running], new[] { SessionOf(first).State, SessionOf(second).State });
        Assert.True(State.Transcripts[first].TurnRunning);
        Assert.True(State.Transcripts[second].TurnRunning);
    }

    [Fact]
    [Trait("AC", "chats.link-workspace")]
    public void AListThatNamesTheChat_UnderANewWorkspace_LinksIt()
    {
        var s = Guid.Parse("5b900000-0000-0000-0000-000000000001");
        OpenChat(s, "make X");
        var changes = new List<HubChange>();
        _f.Hub.Changed += (_, e) => changes.AddRange(e.Changes);
        var w = Opened("20261216-type-filter", s.ToString());

        ListWith(w);

        var session = SessionOf(s);
        Assert.Equal((w.Id, true), (session.WorkspaceId, session.IsChat));
        Assert.Contains(new ChatLinked(s, w.Id), changes);
        Assert.Equal(s, WorkspaceSessions.Find(State, w.Id)?.SessionId);
    }

    [Fact]
    [Trait("AC", "chats.link-workspace")]
    public void AListThatNamesAnIdTheChatsClaudeReported_LinksIt()
    {
        var s = Guid.Parse("5b900000-0000-0000-0000-000000000002");
        OpenChat(s, "make X");
        _f.Hub.Apply(new ChatEventReceived(new SessionInitialized(s, "9f2e0000-aaaa-bbbb-cccc-000000000002", "haiku"), Now));
        var w = Opened("20261216-type-filter", "9f2e0000-aaaa-bbbb-cccc-000000000002");

        ListWith(w);

        Assert.Equal(w.Id, SessionOf(s).WorkspaceId);
        Assert.Equal(s, WorkspaceSessions.Find(State, w.Id)?.SessionId);
    }

    [Fact]
    [Trait("AC", "chats.link-workspace")]
    public async Task ALinkedChatsWorkspace_HasTheChatAsItsConversation()
    {
        var s = await StartChatAsync("make X");
        _f.Answer();

        ListWith(Opened("20261216-type-filter", s.ToString()));

        Assert.Equal(s, WorkspaceSessions.Find(State, "20261216-type-filter")?.SessionId);
        Assert.Equal(SessionActivity.Idle, WorkspaceSessions.ActivityOf(State, "20261216-type-filter"));
    }

    [Fact]
    [Trait("AC", "chats.link-workspace")]
    public async Task AfterTheAgentStops_AMessageToTheChat_ResumesItInTheRepositoryRoot()
    {
        var s = await StartChatAsync("make X");
        _f.Answer();
        var w = Opened("20261216-type-filter", s.ToString());
        ListWith(w);
        _f.Claude.Raise(new SessionEnded(s, true, 0, string.Empty));

        var sent = await _f.Conversations.SendToSessionAsync(s, "next");

        Assert.True(sent);
        Assert.Equal(2, _f.Launcher.Created.Count);
        var resumed = _f.Launcher.Created[1];
        Assert.Equal((s, true, Repo), (resumed.Spec.SessionId, resumed.Spec.Resume, resumed.Spec.WorkingDirectory));
        Assert.NotEqual(w.Path, resumed.Spec.WorkingDirectory);
        Assert.Equal(["next"], resumed.Sent);
    }

    [Fact]
    [Trait("AC", "chats.link-workspace")]
    public async Task AfterTheAgentStops_AMessageToItsWorkspace_ResumesTheChatInTheRepositoryRoot()
    {
        var s = await StartChatAsync("make X");
        _f.Answer();
        var w = Opened("20261216-type-filter", s.ToString());
        ListWith(w);
        _f.Claude.Raise(new SessionEnded(s, true, 0, string.Empty));

        var sent = await _f.Conversations.SendAsync(w.Id, "next");

        Assert.True(sent);
        var resumed = _f.Launcher.Created[^1];
        Assert.Equal((s, true, Repo), (resumed.Spec.SessionId, resumed.Spec.Resume, resumed.Spec.WorkingDirectory));
    }

    [Fact]
    [Trait("AC", "chats.delete")]
    public async Task DeletingAFinishedChat_TakesItOutOfTheHub()
    {
        var s = await StartChatAsync("review PR #18");
        _f.Answer();

        await _f.Conversations.DeleteChatAsync(s).WaitAsync(Limit);

        Assert.DoesNotContain(State.Sessions, x => x.SessionId == s);
        Assert.False(State.Transcripts.ContainsKey(s));
    }

    [Fact]
    [Trait("AC", "chats.delete")]
    public async Task DeletingARunningChat_StopsItsTurnFirst_ThenTakesItOut()
    {
        var s = await StartChatAsync("analyse the hub");
        Assert.True(State.Transcripts[s].TurnRunning);

        var deleting = _f.Conversations.DeleteChatAsync(s);
        Assert.Equal(1, _f.Claude.Interrupts);
        _f.Claude.Raise(new TurnCompleted(s, "error_during_execution", true, null, 0.1m, 0.1m) { Interrupted = true });
        await deleting.WaitAsync(Limit);

        Assert.DoesNotContain(State.Sessions, x => x.SessionId == s);
        Assert.False(State.Transcripts.ContainsKey(s));
    }

    [Fact]
    [Trait("AC", "chats.delete")]
    public async Task DeletingALinkedChat_OnlyHidesItFromTheChats_ItsWorkspaceKeepsIt()
    {
        var s = await StartChatAsync("make X");
        _f.Answer();
        var w = Opened("20261216-type-filter", s.ToString());
        ListWith(w);

        await _f.Conversations.DeleteChatAsync(s).WaitAsync(Limit);

        var session = SessionOf(s);
        Assert.Equal((true, w.Id), (session.HiddenFromChats, session.WorkspaceId));
        Assert.Equal(s, WorkspaceSessions.Find(State, w.Id)?.SessionId);
        Assert.True(State.Transcripts.ContainsKey(s));
    }

    [Fact]
    [Trait("AC", "chats.failed-readonly")]
    public async Task RetryOfAFailedChat_ResumesTheSameSession_InTheRepositoryRoot()
    {
        var s = await StartChatAsync("why is the text blurry");
        await _f.AnswerAndEndAsync();
        Assert.Equal(AgentSessionState.Failed, SessionOf(s).State);

        await _f.Sessions.RestartAsync(s);

        Assert.Equal(2, _f.Launcher.Created.Count);
        var resumed = _f.Launcher.Created[1];
        Assert.Equal((s, true, Repo), (resumed.Spec.SessionId, resumed.Spec.Resume, resumed.Spec.WorkingDirectory));
        Assert.Equal(_f.Launcher.Created[0].Spec.Name, resumed.Spec.Name);
        Assert.Equal(AgentSessionState.Running, SessionOf(s).State);
    }
}
