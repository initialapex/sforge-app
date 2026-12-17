using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The app keeps a chat until the developer deletes it (keep-chats, delete-linked).</summary>
public sealed class ChatHistoryTests : IDisposable
{
    private const string W = "20261216-type-filter";

    private static readonly Guid C1 = Guid.Parse("c1000000-0000-0000-0000-000000000001");
    private static readonly Guid C2 = Guid.Parse("c2000000-0000-0000-0000-000000000002");

    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly List<SessionHistory> _open = [];

    public void Dispose()
    {
        _open.ForEach(h => h.Dispose());
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    private string Folder(Guid id) => Path.Combine(_data, "sessions", id.ToString());

    private (ForgeHub Hub, SessionHistory History) StartApp()
    {
        var hub = new ForgeHub(null);
        var history = new SessionHistory(hub, _data, new FakeTimeProvider(Now));
        _open.Add(history);
        hub.Apply(new RepositoryOpened(Repo, Now));
        return (hub, history);
    }

    private static void List(ForgeHub hub, params WorkspaceInfo[] workspaces) => hub.Apply(new WorkspacesListed(workspaces, Now));

    // W as sforge list shows it once the chat's session entered its worktree.
    private static WorkspaceInfo Linking(Guid chat) =>
        Ws(W) with { Sessions = new ListedSessions([new ListedSession(chat.ToString(), AgentActivity.Running, Now)]) };

    private static void Chat(ForgeHub hub, Guid id, string text)
    {
        hub.Apply(new AgentSessionOpened(id, null, "chat-" + id.ToString("N")[..4], Now) { IsChat = true, WorkingDirectory = Repo });
        hub.Apply(new MessageSent(id, text, Now));
        hub.Apply(new ChatEventReceived(new Sforge.App.Core.Chat.AssistantText(id, "answer of " + text), Now));
        hub.Apply(new ChatEventReceived(new Sforge.App.Core.Chat.TurnCompleted(id, "success", false, "ok", 0.1m, 0.1m), Now));
    }

    private static string FirstMessage(ForgeHub hub, Guid id) =>
        hub.State.Transcripts[id].Entries.OfType<DeveloperMessage>().First().Text;

    // A chat without a workspace, and a chat linked to W, whose workspace is then closed.
    private async Task TwoChatsThenWClosedAsync()
    {
        var (hub, history) = StartApp();
        List(hub, Ws("20261212-other"));
        Chat(hub, C1, "explain sforge guard");
        Chat(hub, C2, "filter the workspace list by type");
        List(hub, Ws("20261212-other"), Linking(C2));
        Assert.Equal(W, hub.State.Sessions.Single(s => s.SessionId == C2).WorkspaceId);
        List(hub, Ws("20261212-other"));
        await history.FlushAsync();
        history.Dispose();
    }

    [Fact]
    [Trait("AC", "chats.kept")]
    public async Task AClosedWorkspace_DoesNotTakeAChatsHistoryWithIt()
    {
        await TwoChatsThenWClosedAsync();

        Assert.True(Directory.Exists(Folder(C1)));
        Assert.True(Directory.Exists(Folder(C2)));
    }

    [Fact]
    [Trait("AC", "chats.kept")]
    public async Task AfterARestart_BothChatsComeBack_WithTheirConversations()
    {
        await TwoChatsThenWClosedAsync();

        var (hub, history) = StartApp();
        List(hub, Ws("20261212-other"));
        await history.FlushAsync();

        Assert.True(hub.State.Sessions.Single(s => s.SessionId == C1).IsChat);
        Assert.True(hub.State.Sessions.Single(s => s.SessionId == C2).IsChat);
        Assert.Null(hub.State.Sessions.Single(s => s.SessionId == C1).WorkspaceId);
        Assert.Equal("explain sforge guard", FirstMessage(hub, C1));
        Assert.Equal("filter the workspace list by type", FirstMessage(hub, C2));
        Assert.True(Directory.Exists(Folder(C1)));
        Assert.True(Directory.Exists(Folder(C2)));
    }

    [Fact]
    [Trait("AC", "chats.delete")]
    public async Task DeletingAChatWithoutAWorkspace_RemovesItsHistoryFolder()
    {
        var (hub, history) = StartApp();
        List(hub, Ws("20261212-other"));
        Chat(hub, C1, "review PR #18");
        await history.FlushAsync();
        Assert.True(Directory.Exists(Folder(C1)));

        hub.Apply(new ChatDeleted(C1, Now));
        await history.FlushAsync();

        Assert.False(Directory.Exists(Folder(C1)));
        Assert.DoesNotContain(hub.State.Sessions, s => s.SessionId == C1);
    }

    [Fact]
    [Trait("AC", "chats.delete")]
    public async Task ADeletedLinkedChat_StaysHiddenAfterARestart_AndItsWorkspaceKeepsIt()
    {
        var (before, writing) = StartApp();
        List(before, Ws("20261212-other"));
        Chat(before, C2, "filter the workspace list by type");
        List(before, Ws("20261212-other"), Linking(C2));
        before.Apply(new ChatHidden(C2, Now));
        await writing.FlushAsync();
        writing.Dispose();
        Assert.True(Directory.Exists(Folder(C2)));

        var (hub, history) = StartApp();
        List(hub, Ws("20261212-other"), Linking(C2));
        await history.FlushAsync();

        var session = hub.State.Sessions.Single(s => s.SessionId == C2);
        Assert.Equal((true, (string?)W), (session.HiddenFromChats, session.WorkspaceId));
        Assert.Equal(C2, WorkspaceSessions.Find(hub.State, W)?.SessionId);
    }
}
