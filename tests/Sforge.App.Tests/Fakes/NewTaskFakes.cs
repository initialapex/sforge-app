using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Fakes;

/// <summary>
/// Records the new tasks the start page starts; <see cref="NextIds"/> are the ids they get (a new id when empty),
/// <see cref="Result"/> false makes every start fail (null). The other members do what <see cref="FakeConversations"/> does.
/// </summary>
public sealed class FakeNewTaskConversations : IConversations
{
    /// <summary>The requests new tasks were started with, in order.</summary>
    public List<string> StartedTasks { get; } = [];

    /// <summary>The texts plain chats were started with, in order.</summary>
    public List<string> StartedChats { get; } = [];

    public Queue<Guid> NextIds { get; } = new();

    public bool Result { get; set; } = true;

    public PermissionMode DefaultPermissionMode { get; private set; } = PermissionMode.Auto;

    public Task<Guid?> StartNewTaskAsync(string request, CancellationToken cancellationToken = default)
    {
        StartedTasks.Add(request);
        return Task.FromResult(NextId());
    }

    public Task<Guid?> StartChatAsync(string text, CancellationToken cancellationToken = default)
    {
        StartedChats.Add(text);
        return Task.FromResult(NextId());
    }

    public void Use(string sforgeExe)
    {
    }

    public Task<bool> SendAsync(string workspaceId, string text, CancellationToken cancellationToken = default) => Task.FromResult(Result);

    public Task StopTurnAsync(string workspaceId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task StopAllTurnsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<bool> SendToSessionAsync(Guid sessionId, string text, CancellationToken cancellationToken = default) => Task.FromResult(Result);

    public Task StopSessionTurnAsync(Guid sessionId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task DeleteChatAsync(Guid sessionId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public void SaveDefaultPermissionMode(PermissionMode mode) => DefaultPermissionMode = mode;

    public PermissionMode? PermissionModeOf(Guid sessionId) => null;

    public Task SetPermissionModeAsync(Guid sessionId, PermissionMode mode, CancellationToken cancellationToken = default) => Task.CompletedTask;

    private Guid? NextId() => Result ? (NextIds.Count > 0 ? NextIds.Dequeue() : Guid.NewGuid()) : null;
}

/// <summary>Records what other screens asked the chat panel to show: workspaces and sessions without one.</summary>
public sealed class FakeSessionChatPanel : IChatPanel
{
    /// <summary>When set, a chat that is shown stands beside the list, as the real one does; <see cref="Repository"/> says whose it is.</summary>
    public RightSide? Right { get; init; }

    public Func<string?>? Repository { get; init; }

    public List<(string WorkspaceId, ChatFocus Focus)> Shown { get; } = [];

    public List<Guid> ShownSessions { get; } = [];

    public void Show(string workspaceId, ChatFocus focus = ChatFocus.None)
    {
        Shown.Add((workspaceId, focus));
        Open(workspaceId, null);
    }

    public void ShowSession(Guid sessionId, ChatFocus focus = ChatFocus.None)
    {
        ShownSessions.Add(sessionId);
        Open(null, sessionId);
    }

    private void Open(string? workspaceId, Guid? sessionId) =>
        Right?.Open(RightSideKind.Chat, new WaitAddress(Repository?.Invoke() ?? string.Empty, workspaceId, sessionId));
}

/// <summary>Whether the environment check found Claude Code, as a test sets it.</summary>
public sealed class FakeClaudeAvailability(bool isAvailable) : IClaudeAvailability
{
    public event EventHandler? Changed;

    public bool IsAvailable { get; private set; } = isAvailable;

    /// <summary>Another check ended with <paramref name="isAvailable"/>.</summary>
    public void Set(bool isAvailable)
    {
        IsAvailable = isAvailable;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>
/// The start page and the workspaces page over a hub of repository <see cref="Repo"/>, a fixed clock and the fakes
/// the box and the pending rows use, with the hub inputs a new task's chat goes through.
/// </summary>
public sealed class NewTaskHarness
{
    public const string Repo = @"C:\work\repo";
    public static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.FromHours(8));

    public FakeTimeProvider Time { get; } = new(Now);

    public ForgeHub Hub { get; } = new(null);

    public FakeWorkspaceSource Source { get; } = new();

    public FakeWorkspaceOpener Opener { get; } = new();

    public FakeSessionChatPanel Panel { get; } = new();

    public FakeNewTaskConversations Conversations { get; } = new();

    public FakeAgentSessions Sessions { get; } = new();

    public FakeClaudeAvailability Claude { get; } = new(isAvailable: true);

    public WorkspacesViewModel Create(AppLocale locale = AppLocale.TraditionalChinese) =>
        new(Hub, Source, new Localizer(locale), Time, Opener, Panel, null);

    public HomeViewModel CreateHome(AppLocale locale = AppLocale.TraditionalChinese) => new(Hub, new Localizer(locale), Conversations, Claude);

    public static WorkspaceInfo Ws(string id, AgentActivity activity = AgentActivity.Idle) =>
        new(id, "Title " + id, "feat", "spec", "feat/" + id, Repo + @"\.claude\worktrees\" + id, activity, activity == AgentActivity.Idle ? null : Now);

    public void OpenRepository()
    {
        if (Hub.State.RepositoryPath is null)
        {
            Hub.Apply(new RepositoryOpened(Repo, Time.GetUtcNow()));
        }
    }

    /// <summary>Opens the repository once and lists the workspaces.</summary>
    public void List(params WorkspaceInfo[] workspaces)
    {
        OpenRepository();
        Hub.Apply(new WorkspacesListed(workspaces, Time.GetUtcNow()));
    }

    /// <summary>A new task's chat as the conversations start it: opened in the repository's root, its first message sent.</summary>
    public void OpenNewTask(Guid id, string request, DateTimeOffset at)
    {
        Hub.Apply(new AgentSessionOpened(id, null, "chat-" + id.ToString("N")[..4], at) { IsChat = true, IsNewTask = true, WorkingDirectory = Repo });
        Hub.Apply(new MessageSent(id, NewTaskPrompt.Compose(request), at));
    }

    /// <summary>A new task's chat whose claude did not start: its first message, then the end with the error.</summary>
    public void FailNewTask(Guid id, string request, string error, DateTimeOffset at)
    {
        Hub.Apply(new AgentSessionOpened(id, null, "chat-" + id.ToString("N")[..4], at) { IsChat = true, IsNewTask = true, WorkingDirectory = Repo });
        Hub.Apply(new MessageSent(id, NewTaskPrompt.Compose(request), at));
        Hub.Apply(new AgentSessionEnded(id, false, -1, error, at));
    }

    /// <summary>The agent answered and its first turn ended.</summary>
    public void EndTurn(Guid id, DateTimeOffset at)
    {
        Hub.Apply(new ChatEventReceived(new AssistantText(id, "Which file do you mean?"), at));
        Hub.Apply(new ChatEventReceived(new TurnCompleted(id, "success", false, "ok", 0.1m, 0.1m), at));
    }

    /// <summary>The chat's agent entered the worktree of <paramref name="workspace"/> (EnterWorktree).</summary>
    public void EnterWorktree(Guid id, WorkspaceInfo workspace) =>
        Hub.Apply(new ChatEventReceived(new WorktreeEntered(id, workspace.Path), Time.GetUtcNow()));
}
