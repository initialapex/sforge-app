using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>A new task's chat and its removed row survive an app restart (pending-model, pending-remove).</summary>
public sealed class NewTaskHistoryTests : IDisposable
{
    private const string W = "20261218-readme-title";

    private static readonly Guid Pending = Guid.Parse("9e170000-0000-4000-8000-0000000000a1");
    private static readonly Guid Entered = Guid.Parse("9e170000-0000-4000-8000-0000000000a2");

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

    // W as sforge list shows it before any hook of the chat wrote its session.
    private static WorkspaceInfo Workspace => Ws(W) with { Sessions = new ListedSessions([]) };

    private (ForgeHub Hub, SessionHistory History) StartApp()
    {
        var hub = new ForgeHub(null);
        var history = new SessionHistory(hub, _data, new FakeTimeProvider(Now));
        _open.Add(history);
        hub.Apply(new RepositoryOpened(Repo, Now));
        return (hub, history);
    }

    private static void List(ForgeHub hub, params WorkspaceInfo[] workspaces) => hub.Apply(new WorkspacesListed(workspaces, Now));

    // A chat started from the workspaces page, whose first turn ended without a workspace.
    private static void NewTask(ForgeHub hub, Guid id, string request)
    {
        hub.Apply(new AgentSessionOpened(id, null, "chat-" + id.ToString("N")[..4], Now) { IsChat = true, IsNewTask = true, WorkingDirectory = Repo });
        hub.Apply(new MessageSent(id, request, Now));
        hub.Apply(new ChatEventReceived(new AssistantText(id, "which title?"), Now));
        hub.Apply(new ChatEventReceived(new TurnCompleted(id, "success", false, "which title?", 0.1m, 0.1m), Now));
    }

    private static AgentSessionInfo SessionOf(ForgeHub hub, Guid id) => Assert.Single(hub.State.Sessions, s => s.SessionId == id);

    private async Task<ForgeHub> RestartAsync(params WorkspaceInfo[] workspaces)
    {
        var (hub, history) = StartApp();
        List(hub, workspaces);
        await history.FlushAsync();
        return hub;
    }

    [Fact]
    [Trait("AC", "workspaces.pending-remove")]
    public async Task ARemovedPendingRow_StaysRemovedAfterARestart_AndTheChatStays()
    {
        var (before, writing) = StartApp();
        List(before);
        NewTask(before, Pending, "把 README 的標題改成中文");
        before.Apply(new PendingTaskRemoved(Pending, Now));
        await writing.FlushAsync();
        writing.Dispose();

        var hub = await RestartAsync();

        var session = SessionOf(hub, Pending);
        Assert.Equal((true, true, true), (session.HiddenFromPending, session.IsNewTask, session.IsChat));
    }

    [Fact]
    [Trait("AC", "workspaces.pending-kept")]
    public async Task ANewTaskChat_IsStillANewTaskAfterARestart()
    {
        var (before, writing) = StartApp();
        List(before);
        NewTask(before, Pending, "把 README 的標題改成中文");
        await writing.FlushAsync();
        writing.Dispose();

        var hub = await RestartAsync();

        var session = SessionOf(hub, Pending);
        Assert.Equal(((string?)null, true, true, false), (session.WorkspaceId, session.IsChat, session.IsNewTask, session.HiddenFromPending));
    }

    [Fact]
    [Trait("AC", "workspaces.pending-kept")]
    public async Task ANewTaskChatLinkedByEnteringTheWorktree_RestoresLinkedToItsWorkspace()
    {
        var (before, writing) = StartApp();
        List(before, Workspace);
        NewTask(before, Entered, "把 README 的標題改成中文");
        before.Apply(new ChatEventReceived(new WorktreeEntered(Entered, Workspace.Path), Now));
        Assert.Equal(W, SessionOf(before, Entered).WorkspaceId);
        await writing.FlushAsync();
        writing.Dispose();

        var hub = await RestartAsync(Workspace);

        var session = SessionOf(hub, Entered);
        Assert.Equal(((string?)W, true), (session.WorkspaceId, session.IsNewTask));
        Assert.Equal(Entered, WorkspaceSessions.Find(hub.State, W)?.SessionId);
    }
}
