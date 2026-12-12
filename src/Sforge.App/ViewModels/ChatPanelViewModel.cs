using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Theming;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The collapsible chat panel on the right: the conversation of one workspace's agent, drawn by the chat web page.
/// The page sends <c>ready</c>, this answers <c>init</c>, the page answers <c>init-ack</c>; from then on the page gets
/// the whole conversation when the shown one changes, and one message per changed entry or head.
/// </summary>
public partial class ChatPanelViewModel : ObservableObject, IWebPageClient, IChatPanel
{
    /// <summary>What the start state's composer holds (start-message decision).</summary>
    private const string StartText = "/sforge:forge";

    /// <summary>Growing text reaches the page at most this often.</summary>
    private static readonly TimeSpan TextInterval = TimeSpan.FromMilliseconds(50);

    private readonly ThemeService _theme;
    private readonly Localizer _localizer;
    private readonly ForgeHub? _hub;
    private readonly IConversations? _conversations;
    private readonly IAgentSessions? _sessions;
    private readonly ILinkOpener? _links;
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private readonly ITimer? _textTimer;
    private IWebBridge? _page;

    // What the page shows; the title stays when the workspace leaves the list (panel-gone).
    private string? _repository;
    private string? _title;
    private Transcript? _transcript;
    private HeaderView? _header;

    // Asked for before the page was connected.
    private ChatFocus _waitingFocus;

    // Growing text that came within the interval after the last one; a following entry sends it at once.
    private AgentMessage? _heldText;
    private bool _textJustSent;

    public ChatPanelViewModel(ThemeService theme, Localizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _theme = theme;
        _localizer = localizer;
        ToggleText = localizer.Get("chatPanel.toggle");
        _status = localizer.Get("chatPanel.connecting");
        _stateText = localizer.Get("chat.state.none");
    }

    /// <summary>The app's constructor: the panel shows the conversation of one workspace from <paramref name="hub"/>.</summary>
    public ChatPanelViewModel(
        ThemeService theme,
        Localizer localizer,
        ForgeHub hub,
        IConversations conversations,
        IAgentSessions sessions,
        ILinkOpener links,
        TimeProvider time)
        : this(theme, localizer)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(time);
        _hub = hub;
        _conversations = conversations;
        _sessions = sessions;
        _links = links;
        _textTimer = time.CreateTimer(_ => OnContext(SendHeldText), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _repository = hub.State.RepositoryPath;
        hub.Changed += (_, e) => OnHubChanged(e);
    }

    /// <summary>The shown workspace; null before any is picked.</summary>
    [ObservableProperty]
    private string? _workspaceId;

    /// <summary>The state of the shown workspace's agent: none, working, waiting, idle, or failed (the collapsed edge's dot).</summary>
    [ObservableProperty]
    private string _stateKey = "none";

    [ObservableProperty]
    private string _stateText;

    public void Follow(string workspaceId) => ShowWorkspace(workspaceId, ChatFocus.None);

    public void Show(string workspaceId, ChatFocus focus = ChatFocus.None)
    {
        IsExpanded = true;
        ShowWorkspace(workspaceId, focus);
    }

    public Uri Source => WebPages.Chat;

    public string ToggleText { get; }

    [ObservableProperty]
    private bool _isExpanded = true;

    [ObservableProperty]
    private string _status;

    /// <summary>True while the page is there and answers; the panel shows <see cref="Status"/> otherwise.</summary>
    [ObservableProperty]
    private bool _isConnected;

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;

    public void Attach(IWebBridge bridge)
    {
        if (_page is not null)
        {
            _page.MessageReceived -= OnPageMessage;
        }

        IsConnected = false;
        _page = bridge;
        _page.MessageReceived += OnPageMessage;
    }

    public void OnLoadFailed(string reason)
    {
        IsConnected = false;
        Status = _localizer.Format("chatPanel.failed", reason);
    }

    /// <summary>The state of a workspace's agent, the same on every screen that shows it (session-state decision).</summary>
    internal static (string Key, string Text) StateOf(SessionActivity activity, Localizer localizer)
    {
        var key = activity.ToString().ToLowerInvariant();
        return (key, localizer.Get("chat.state." + key));
    }

    private void OnPageMessage(object? sender, BridgeMessage message)
    {
        switch (message)
        {
            case ReadyMessage when _page is not null:
                IsConnected = false;
                _page.Post(new InitMessage(_theme.Current, _localizer.Locale.ToTag(), _localizer.Table()));
                _theme.Attach(_page);
                break;
            case InitAckMessage ack:
                Status = _localizer.Format("chatPanel.connected", ack.StringCount, ack.Locale, ack.Theme.ToWire());
                IsConnected = true;
                SendConversation();
                SendFocus();
                break;
            case SendMessage send:
                // Never throws: SendAsync of the conversations answers false instead.
                _ = SendAsync(send);
                break;
            case StopTurnMessage stop when stop.WorkspaceId == WorkspaceId:
                _ = _conversations?.StopTurnAsync(stop.WorkspaceId);
                break;
            case AnswerMessage answer:
                _sessions?.AnswerPermission(
                    answer.RequestId,
                    answer.Allow ? PermissionAnswer.AllowOnce
                        : PermissionAnswer.Deny(string.IsNullOrWhiteSpace(answer.Reason) ? null : answer.Reason.Trim()));
                break;
            case OpenLinkMessage link:
                _links?.Open(link.Url);
                break;
        }
    }

    // Every send gets exactly one answer, with the workspace it named: the page waits for it.
    private async Task SendAsync(SendMessage message)
    {
        if (_hub is null || _conversations is null || message.WorkspaceId != WorkspaceId || IsGone(_hub.State) || string.IsNullOrWhiteSpace(message.Text))
        {
            Post(new SendResultMessage(message.WorkspaceId, false));
            return;
        }

        if (!message.Confirmed && WorkspaceSessions.IsTerminalAgentActive(_hub.State, message.WorkspaceId))
        {
            Post(new ConfirmStartMessage(message.WorkspaceId, _localizer.Get("chat.confirm.question")));
            return;
        }

        var sent = await _conversations.SendAsync(message.WorkspaceId, message.Text).ConfigureAwait(true);
        Post(new SendResultMessage(message.WorkspaceId, sent));
    }

    private void ShowWorkspace(string? workspaceId, ChatFocus focus)
    {
        if (!string.Equals(workspaceId, WorkspaceId, StringComparison.Ordinal))
        {
            WorkspaceId = workspaceId;
            _title = workspaceId;
            SendConversation();
        }

        _waitingFocus = focus;
        SendFocus();
    }

    private void SendFocus()
    {
        if (IsConnected && _waitingFocus != ChatFocus.None)
        {
            SendHeldText();
            Post(new FocusMessage(_waitingFocus));
            _waitingFocus = ChatFocus.None;
        }
    }

    private void OnHubChanged(HubChangedEventArgs e)
    {
        var state = e.State;
        if (!string.Equals(state.RepositoryPath, _repository, StringComparison.OrdinalIgnoreCase))
        {
            _repository = state.RepositoryPath;
            ShowWorkspace(null, ChatFocus.None);
            return;
        }

        if (WorkspaceId is null)
        {
            return;
        }

        var transcript = TranscriptOf(state);
        if (transcript?.SessionId != _transcript?.SessionId)
        {
            SendConversation();
            return;
        }

        var before = _transcript;
        _transcript = transcript;
        foreach (var entry in ChangedEntries(before, transcript, e))
        {
            SendEntry(entry);
        }

        var header = Header(state);
        if (header != _header)
        {
            _header = header;
            Post(new HeaderMessage(header));
        }
    }

    // The conversation's own inputs name the entries they touched; a prompt's and a session's end name the inbox's
    // changes only, so those entries are found by comparing.
    private static IEnumerable<TranscriptEntry> ChangedEntries(Transcript? before, Transcript? after, HubChangedEventArgs e)
    {
        if (after is null || ReferenceEquals(before, after))
        {
            return [];
        }

        return e.IsConversationOnly
            ? e.Changes.OfType<TranscriptEntryChanged>().Select(c => c.Entry)
            : after.Entries.Where((entry, at) => before is null || at >= before.Entries.Count || !ReferenceEquals(entry, before.Entries[at]));
    }

    private void SendConversation()
    {
        _heldText = null;
        if (_hub is null)
        {
            return;
        }

        _transcript = TranscriptOf(_hub.State);
        _header = Header(_hub.State);
        Post(new ConversationMessage(_header, [.. (_transcript?.Entries ?? []).Select(e => ConversationText.Entry(e, _localizer))]));
    }

    private void SendEntry(TranscriptEntry entry)
    {
        if (entry is AgentMessage { IsComplete: false } text)
        {
            if (_textJustSent)
            {
                _heldText = text;
                return;
            }

            SendText(text);
            return;
        }

        if (_heldText?.Id == entry.Id)
        {
            _heldText = null;
        }

        if (_heldText is { } held)
        {
            SendText(held);
        }

        Post(new EntryMessage(ConversationText.Entry(entry, _localizer)));
    }

    private void SendText(AgentMessage text)
    {
        _heldText = null;
        _textJustSent = true;
        _textTimer?.Change(TextInterval, Timeout.InfiniteTimeSpan);
        Post(new EntryMessage(ConversationText.Entry(text, _localizer)));
    }

    private void SendHeldText()
    {
        _textJustSent = false;
        if (_heldText is { } held)
        {
            SendText(held);
        }
    }

    // The page hears nothing before its handshake: it gets the whole conversation after it.
    private void Post(BridgeMessage message)
    {
        if (IsConnected)
        {
            _page?.Post(message);
        }
    }

    private Transcript? TranscriptOf(HubState state) =>
        WorkspaceId is { } id && WorkspaceSessions.Find(state, id) is { } session ? state.Transcripts.GetValueOrDefault(session.SessionId) : null;

    private bool IsGone(HubState state) => state.Loaded && !state.Workspaces.Any(w => string.Equals(w.Id, WorkspaceId, StringComparison.Ordinal));

    private HeaderView Header(HubState state)
    {
        var activity = WorkspaceId is { } shown ? WorkspaceSessions.ActivityOf(state, shown) : SessionActivity.None;
        (StateKey, StateText) = StateOf(activity, _localizer);
        if (WorkspaceId is not { } id)
        {
            return new HeaderView(null, null, StateKey, StateText, false, _localizer.Get("chat.none"), null);
        }

        _title = state.Workspaces.FirstOrDefault(w => string.Equals(w.Id, id, StringComparison.Ordinal))?.Title ?? _title;
        var gone = IsGone(state);
        var started = activity != SessionActivity.None;
        var atWork = activity is SessionActivity.Working or SessionActivity.Waiting;
        var notice = gone ? "chat.gone" : started ? null : "chat.notStarted";
        var composer = new ComposerView(
            IsEnabled: !gone,
            _localizer.Get(atWork ? "chat.composer.working" : "chat.composer.placeholder"),
            _localizer.Get(started ? "chat.send" : "chat.start"),
            started ? null : StartText,
            !gone && WorkspaceSessions.IsTerminalAgentActive(state, id) ? _localizer.Get("chat.terminalWarning") : null);
        return new HeaderView(id, _title, StateKey, StateText, CanStop: atWork, notice is null ? null : _localizer.Get(notice), composer);
    }

    // The timer fires on its own thread; the panel and the page belong to the thread that created the panel.
    private void OnContext(Action action)
    {
        if (_context is null || SynchronizationContext.Current == _context)
        {
            action();
        }
        else
        {
            _context.Post(_ => action(), null);
        }
    }
}
