using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Theming;
using Sforge.App.Services;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Fakes;

/// <summary>Records what the panel asks of the conversations; <see cref="Result"/> is what each send answers.</summary>
public sealed class FakeConversations : IConversations
{
    public List<string> Used { get; } = [];

    public List<(string WorkspaceId, string Text)> Sent { get; } = [];

    public List<string> Stopped { get; } = [];

    public int StopAlls { get; private set; }

    public bool Result { get; set; } = true;

    /// <summary>When set, <see cref="StopAllTurnsAsync"/> ends only after it completes.</summary>
    public TaskCompletionSource? StopAllGate { get; set; }

    /// <summary>When set, each send answers only when it completes (with its value), so a test sees a send in flight.</summary>
    public TaskCompletionSource<bool>? SendGate { get; set; }

    public void Use(string sforgeExe) => Used.Add(sforgeExe);

    public Task<bool> SendAsync(string workspaceId, string text, CancellationToken cancellationToken = default)
    {
        Sent.Add((workspaceId, text));
        return SendGate?.Task ?? Task.FromResult(Result);
    }

    /// <summary>The repository that each message to a workspace of the group names, in order.</summary>
    public List<string?> SentIn { get; } = [];

    /// <summary>Hears each message to a workspace of the group that arrives, before its send ends.</summary>
    public Action<string?, string, string>? OnSent { get; set; }

    public Task<bool> SendAsync(string? repository, string workspaceId, string text, CancellationToken cancellationToken = default)
    {
        SentIn.Add(repository);
        if (Result)
        {
            OnSent?.Invoke(repository, workspaceId, text);
        }

        return SendAsync(workspaceId, text, cancellationToken);
    }

    public Task StopTurnAsync(string workspaceId, CancellationToken cancellationToken = default)
    {
        Stopped.Add(workspaceId);
        return Task.CompletedTask;
    }

    public Task StopAllTurnsAsync(CancellationToken cancellationToken = default)
    {
        StopAlls++;
        return StopAllGate?.Task ?? Task.CompletedTask;
    }

    /// <summary>The texts new chats were started with, in order.</summary>
    public List<string> StartedChats { get; } = [];

    /// <summary>The ids the next new chats get, in order; a new id when empty.</summary>
    public Queue<Guid> NextChatIds { get; } = new();

    public List<(Guid SessionId, string Text)> SentToSessions { get; } = [];

    public List<Guid> StoppedSessions { get; } = [];

    public List<Guid> DeletedChats { get; } = [];

    public Task<Guid?> StartChatAsync(string text, CancellationToken cancellationToken = default)
    {
        StartedChats.Add(text);
        return Task.FromResult<Guid?>(Result ? (NextChatIds.Count > 0 ? NextChatIds.Dequeue() : Guid.NewGuid()) : null);
    }

    public Task<bool> SendToSessionAsync(Guid sessionId, string text, CancellationToken cancellationToken = default)
    {
        SentToSessions.Add((sessionId, text));
        return Task.FromResult(Result);
    }

    public Task StopSessionTurnAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        StoppedSessions.Add(sessionId);
        return Task.CompletedTask;
    }

    public Task DeleteChatAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        DeletedChats.Add(sessionId);
        return Task.CompletedTask;
    }

    // The set that waits for claude's answer: CompleteModeSet or FailModeSet gives it. Continuations run on the
    // thread that answers, so a test sees their effect at once.
    private (Guid SessionId, PermissionMode Mode, TaskCompletionSource Answer)? _modeSet;

    public PermissionMode DefaultPermissionMode { get; set; } = PermissionMode.Auto;

    /// <summary>The defaults saved, in order.</summary>
    public List<PermissionMode> SavedDefaults { get; } = [];

    /// <summary>The mode each running claude runs in; a session without an entry has no running claude.</summary>
    public Dictionary<Guid, PermissionMode> Modes { get; } = [];

    /// <summary>The mode switches asked of running claudes, in order.</summary>
    public List<(Guid SessionId, PermissionMode Mode)> ModeSets { get; } = [];

    public void SaveDefaultPermissionMode(PermissionMode mode)
    {
        SavedDefaults.Add(mode);
        DefaultPermissionMode = mode;
    }

    public PermissionMode? PermissionModeOf(Guid sessionId) => Modes.TryGetValue(sessionId, out var mode) ? mode : null;

    public Task SetPermissionModeAsync(Guid sessionId, PermissionMode mode, CancellationToken cancellationToken = default)
    {
        ModeSets.Add((sessionId, mode));
        var answer = new TaskCompletionSource();
        _modeSet = (sessionId, mode, answer);
        return answer.Task;
    }

    /// <summary>claude answers the last switch with success: the session runs in that mode from now on.</summary>
    public void CompleteModeSet()
    {
        var (sessionId, mode, answer) = _modeSet ?? throw new InvalidOperationException("No mode switch waits.");
        _modeSet = null;
        Modes[sessionId] = mode;
        answer.SetResult();
    }

    /// <summary>claude refuses the last switch with <paramref name="reason"/>: the session keeps its mode.</summary>
    public void FailModeSet(string reason)
    {
        var (_, _, answer) = _modeSet ?? throw new InvalidOperationException("No mode switch waits.");
        _modeSet = null;
        answer.SetException(new PermissionModeException(reason));
    }
}

/// <summary>Records which conversations other screens asked the panel to show.</summary>
public sealed class FakeChatPanel : IChatPanel
{
    public List<(string WorkspaceId, ChatFocus Focus)> Shown { get; } = [];

    public void Show(string workspaceId, ChatFocus focus = ChatFocus.None) => Shown.Add((workspaceId, focus));
}

/// <summary>Records the links handed to the browser.</summary>
public sealed class FakeLinkOpener : ILinkOpener
{
    public List<string> Opened { get; } = [];

    public bool Open(string url)
    {
        Opened.Add(url);
        return true;
    }
}

/// <summary>
/// The chat panel over a hub with workspaces A (量測匯出) and B, a page that has answered the handshake, and what the
/// page shows after the messages it got.
/// </summary>
public sealed class ChatHarness : IDisposable
{
    public const string Repo = @"C:\work\repo";
    public const string A = "20261212-a";
    public const string B = "20261212-b";

    public static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 0, 0, TimeSpan.FromHours(8));
    public static readonly Guid SA = Guid.Parse("aaaaaaaa-1111-1111-1111-111111111111");
    public static readonly Guid SB = Guid.Parse("bbbbbbbb-2222-2222-2222-222222222222");

    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());

    public ChatHarness(bool connect = true)
    {
        Hub.Apply(new RepositoryOpened(Repo, Now));
        List(Ws(A, "量測匯出"), Ws(B, "設定視窗"));
        _theme.Start();
        Panel = new ChatPanelViewModel(_theme, new Localizer(AppLocale.TraditionalChinese), Hub, Conversations, Sessions, Links, Time, Clipboard, right: Right);
        Panel.Attach(Page);
        if (connect)
        {
            Connect();
        }
    }

    public ForgeHub Hub { get; } = new(null);

    public FakeTimeProvider Time { get; } = new(Now);

    public FakeConversations Conversations { get; } = new();

    public FakeAgentSessions Sessions { get; } = new();

    public FakeLinkOpener Links { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public FakeWebBridge Page { get; } = new();

    public ChatPanelViewModel Panel { get; }

    /// <summary>What stands beside the workspace list.</summary>
    public RightSide Right { get; } = new();

    /// <summary>The head the page shows now.</summary>
    public HeaderView Header => Page.Posted.Select(m => m switch
    {
        ConversationMessage c => c.Header,
        HeaderMessage h => h.Header,
        _ => null,
    }).Last(h => h is not null)!;

    /// <summary>The entries the page shows now: the last full message and the entry messages after it.</summary>
    public IReadOnlyList<EntryView> Entries
    {
        get
        {
            var at = Page.Posted.FindLastIndex(m => m is ConversationMessage);
            var entries = ((ConversationMessage)Page.Posted[at]).Entries.ToList();
            foreach (var entry in Page.Posted.Skip(at + 1).OfType<EntryMessage>().Select(m => m.Entry))
            {
                var known = entries.FindIndex(e => e.Id == entry.Id);
                if (known < 0)
                {
                    entries.Add(entry);
                }
                else
                {
                    entries[known] = entry;
                }
            }

            return entries;
        }
    }

    public void Dispose() => _theme.Dispose();

    public void Connect()
    {
        Page.Receive(new ReadyMessage());
        Page.Receive(new InitAckMessage(AppTheme.Light, "zh-TW", 1));
    }

    public static WorkspaceInfo Ws(string id, string title, AgentActivity activity = AgentActivity.Idle) =>
        new(id, title, "feat", "implement", "feat/" + id, Repo + @"\.claude\worktrees\" + id, activity, activity == AgentActivity.Idle ? null : Now);

    public void List(params WorkspaceInfo[] workspaces) => Hub.Apply(new WorkspacesListed(workspaces, Now));

    public void Open(Guid session, string workspace) => Hub.Apply(new AgentSessionOpened(session, workspace, workspace + "-lead", Now));

    public void Say(Guid session, string text) => Hub.Apply(new MessageSent(session, text, Now));

    public void Chat(ChatEvent e) => Hub.Apply(new ChatEventReceived(e, Now));

    public void EndTurn(Guid session, bool interrupted = false) =>
        Chat(new TurnCompleted(session, "success", false, "ok", 0.1m, 0.1m) { Interrupted = interrupted });
}
