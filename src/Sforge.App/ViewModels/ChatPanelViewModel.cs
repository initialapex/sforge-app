using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Theming;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The chat beside the workspace list (chat-place decision): the conversation of one workspace's agent, or of a chat that
/// has no workspace yet (a new task's, after-send), drawn by the chat web page (the protocol is
/// <see cref="ConversationPageClient"/>'s). <see cref="RightSide"/> says whether it shows.
/// </summary>
public partial class ChatPanelViewModel : ConversationPageClient, IChatPanel
{
    /// <summary>What the start state's composer holds (start-message decision).</summary>
    private const string StartText = "/sforge:forge";

    private readonly IConversations? _conversations;
    private readonly IAgentSessions? _sessions;

    private readonly RightSide _right;
    private readonly TimeProvider? _time;

    // What the page shows; the title stays when the workspace leaves the list (panel-gone).
    private string? _repository;
    private string? _title;

    // The shown chat while it has no workspace; null when the panel shows a workspace or nothing. Once the chat links,
    // the panel shows it as its workspace's conversation.
    private Guid? _sessionId;

    public ChatPanelViewModel(ThemeService theme, Localizer localizer)
        : base(theme, localizer, null, null, null, null)
    {
        _stateText = localizer.Get("chat.state.none");
        _right = new RightSide();
    }

    /// <summary>The app's constructor: it shows the conversation of one workspace from <paramref name="hub"/>.</summary>
    public ChatPanelViewModel(
        ThemeService theme,
        Localizer localizer,
        ForgeHub hub,
        IConversations conversations,
        IAgentSessions sessions,
        ILinkOpener links,
        TimeProvider time,
        IClipboardService? clipboard = null,
        QuestionDesk? desk = null,
        RightSide? right = null)
        : base(theme, localizer, hub ?? throw new ArgumentNullException(nameof(hub)), sessions, links, time ?? throw new ArgumentNullException(nameof(time)), conversations, clipboard, desk)
    {
        _stateText = localizer.Get("chat.state.none");
        _conversations = conversations;
        _sessions = sessions;
        _time = time;
        _right = right ?? new RightSide();
        _repository = hub.State.RepositoryPath;
    }

    /// <summary>The shown workspace; null before any is picked.</summary>
    [ObservableProperty]
    private string? _workspaceId;

    /// <summary>The state of the shown workspace's agent: none, working, waiting, idle, or failed .</summary>
    [ObservableProperty]
    private string _stateKey = "none";

    [ObservableProperty]
    private string _stateText;

    public void Show(string workspaceId, ChatFocus focus = ChatFocus.None)
    {
        ShowWorkspace(ConversationIn(workspaceId), focus);
        _right.Open(RightSideKind.Chat, AddressOf(workspaceId, null));
    }

    public void ShowToStart(string workspaceId)
    {
        ShowWorkspace(workspaceId, ChatFocus.None);
        _right.Open(RightSideKind.Chat, AddressOf(workspaceId, null));
    }

    private WaitAddress AddressOf(string? workspaceId, Guid? sessionId) => new(Hub?.State.RepositoryPath ?? string.Empty, workspaceId, sessionId);

    // visiting-agent-link: a workspace without a conversation of its own shows the one of the app's chat that is in it.
    private string ConversationIn(string workspaceId) =>
        Hub?.State is { } state
        && WorkspaceSessions.Find(state, workspaceId) is null
        && state.Workspaces.FirstOrDefault(w => string.Equals(w.Id, workspaceId, StringComparison.Ordinal)) is { } workspace
            ? WorkspaceSessions.VisitorOf(state, workspace)?.WorkspaceId ?? workspaceId
            : workspaceId;

    /// <summary>The keyboard belongs in the chat: its web page has the focus on the message box already.</summary>
    public event EventHandler? KeyboardRequested;

    /// <summary>Shows the session's conversation, with the keyboard in its message box when it just started (after-start).</summary>
    public void ShowSession(Guid sessionId, ChatFocus focus = ChatFocus.None)
    {
        var session = Hub?.State.Sessions.FirstOrDefault(s => s.SessionId == sessionId);
        if (session is not null && !IsOfShownRepository(Hub!.State, session))
        {
            // It was started before the developer switched to another repository of the group; it waits in its own.
            return;
        }

        if (session is { WorkspaceId: { } linked })
        {
            ShowWorkspace(linked, focus);
            _right.Open(RightSideKind.Chat, AddressOf(linked, null));
            RequestKeyboard(focus);
            return;
        }

        if (_sessionId != sessionId)
        {
            _sessionId = sessionId;
            WorkspaceId = null;
            _title = null;
            SendConversation();
        }

        RequestFocus(focus);
        _right.Open(RightSideKind.Chat, AddressOf(null, sessionId));
        RequestKeyboard(focus);
    }

    private void RequestKeyboard(ChatFocus focus)
    {
        if (focus == ChatFocus.Composer)
        {
            KeyboardRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    // The id of a linked session's workspace may name another workspace here.
    private static bool IsOfShownRepository(HubState state, AgentSessionInfo session) =>
        state.Others.Count == 0 || state.Owns(session);

    /// <summary>True while it is in sight; the workspaces page sets it.</summary>
    public bool IsShown
    {
        get;
        set
        {
            field = value;
            if (!value)
            {
                ReleaseCountdown();
            }
        }
    }

    /// <summary>The state of a workspace's agent, the same on every screen that shows it (session-state decision).</summary>
    internal static (string Key, string Text) StateOf(SessionActivity activity, Localizer localizer)
    {
        var key = activity.ToString().ToLowerInvariant();
        return (key, localizer.Get("chat.state." + key));
    }

    /// <summary>The session's waiting prompt is an AskUserQuestion card, so it waits for answers, not a permission (ask-mockup).</summary>
    internal static bool AsksQuestions(HubState state, Guid sessionId) =>
        state.Permissions.FirstOrDefault(p => p.Ask.SessionId == sessionId)?.Ask.Questions is not null;

    protected override void Receive(BridgeMessage message)
    {
        switch (message)
        {
            case RetryMessage retry when _sessionId is { } session && retry.Conversation == SessionKey(session):
                _ = RestartAsync(session);
                break;
            case DismissFailureMessage dismiss when _sessionId is { } session && dismiss.Conversation == SessionKey(session):
                Hub?.Apply(new AgentFailureDismissed(session, _time!.GetUtcNow()));
                break;
            case SendMessage send when _sessionId is { } session && send.Conversation == SessionKey(session):
                // Never throws: SendToSessionAsync of the conversations answers false instead.
                _ = SendToSessionAsync(session, send);
                break;
            case StopTurnMessage stop when _sessionId is { } session && stop.Conversation == SessionKey(session):
                _ = _conversations?.StopSessionTurnAsync(session);
                break;
            case PermissionModeMessage pick when _sessionId is { } session && pick.Conversation == SessionKey(session):
                PickMode(session, pick.Mode);
                break;
            case PermissionModeRetryMessage retry when _sessionId is { } session && retry.Conversation == SessionKey(session):
                RetryMode(session);
                break;
            case SendMessage send when send.Conversation != WorkspaceKey():
                // Written for a conversation that is not shown any more.
                Post(new SendResultMessage(send.WorkspaceId, false, send.Conversation));
                break;
            case SendMessage send:
                // Never throws: SendAsync of the conversations answers false instead.
                _ = SendAsync(send);
                break;
            case StopTurnMessage { WorkspaceId: { } stopped } stop when stopped == WorkspaceId && stop.Conversation == WorkspaceKey():
                _ = _conversations?.StopTurnAsync(stopped);
                break;
            case PermissionModeMessage pick when pick.Conversation == WorkspaceKey():
                PickPermissionMode(pick);
                break;
            case PermissionModeRetryMessage retry when retry.Conversation == WorkspaceKey():
                RetryPermissionMode(retry);
                break;
        }
    }

    // 再試一次 on the failure card of a chat without a workspace, such as a new task that did not start (pending-retry).
    private async Task RestartAsync(Guid session)
    {
        try
        {
            await (_sessions?.RestartAsync(session) ?? Task.CompletedTask).ConfigureAwait(true);
        }
        catch (InvalidOperationException)
        {
            // Nothing is left to restart: the chat still says that it failed.
        }
    }

    // mode-switch: the pick becomes the default; a running claude of the shown workspace switches to it.
    private void PickPermissionMode(PermissionModeMessage pick)
    {
        if (Hub is not null && pick.WorkspaceId is { } id && id == WorkspaceId)
        {
            PickMode(ShownSessionId(Hub.State), pick.Mode);
        }
    }

    // 再試一次: the switch that failed is sent again.
    private void RetryPermissionMode(PermissionModeRetryMessage retry)
    {
        if (Hub is not null && retry.WorkspaceId is { } id && id == WorkspaceId)
        {
            RetryMode(ShownSessionId(Hub.State));
        }
    }

    // Null without a group: the page names the conversation by its workspace id alone.
    private string? WorkspaceKey() => Hub is null ? null : InGroup(Hub.State, WorkspaceId);

    private Guid? ShownSessionId(HubState state) => WorkspaceId is { } id ? WorkspaceSessions.Find(state, id)?.SessionId : null;

    // Every send gets exactly one answer, with the workspace it named: the page waits for it.
    private async Task SendAsync(SendMessage message)
    {
        if (Hub is null || _conversations is null || message.WorkspaceId is not { } id || id != WorkspaceId || IsGone(Hub.State) || string.IsNullOrWhiteSpace(message.Text))
        {
            Post(new SendResultMessage(message.WorkspaceId, false, message.Conversation));
            return;
        }

        if (!message.Confirmed && WorkspaceSessions.OtherAgentActiveIn(Hub.State, id) is not OtherAgent.None and var other)
        {
            Post(new ConfirmStartMessage(id, OtherAgentTexts.Question(Localizer, other), message.Conversation));
            return;
        }

        var sent = await _conversations.SendAsync(_repository, id, message.Text).ConfigureAwait(true);
        Post(new SendResultMessage(id, sent, message.Conversation));
    }

    // The send of a chat without a workspace gets its answer under the chat's key.
    private async Task SendToSessionAsync(Guid session, SendMessage message)
    {
        var sent = _conversations is not null
            && !string.IsNullOrWhiteSpace(message.Text)
            && await _conversations.SendToSessionAsync(session, message.Text).ConfigureAwait(true);
        Post(new SendResultMessage(null, sent, message.Conversation));
    }

    // The key the page writes a chat's drafts and sends under: a chat without a workspace has no workspace id.
    private static string SessionKey(Guid sessionId) => "session-" + sessionId.ToString("D");

    private void ShowWorkspace(string? workspaceId, ChatFocus focus)
    {
        if (!string.Equals(workspaceId, WorkspaceId, StringComparison.Ordinal) || _sessionId is not null)
        {
            _sessionId = null;
            WorkspaceId = workspaceId;
            _title = workspaceId;
            SendConversation();
        }

        RequestFocus(focus);
    }

    protected override void OnHubChanged(HubChangedEventArgs e)
    {
        var state = e.State;
        if (!RepositoryPaths.Same(state.RepositoryPath, _repository))
        {
            _repository = state.RepositoryPath;
            ShowWorkspace(null, ChatFocus.None);
            return;
        }

        // The shown chat linked (ChatLinked): from now on it is its workspace's conversation.
        if (_sessionId is { } shown && state.Sessions.FirstOrDefault(s => s.SessionId == shown) is { WorkspaceId: { } linked })
        {
            ShowWorkspace(linked, ChatFocus.None);
            if (_right.Address?.SessionId == shown)
            {
                _right.Rename(AddressOf(linked, null));
            }
            return;
        }

        if (WorkspaceId is not null || _sessionId is not null)
        {
            base.OnHubChanged(e);
        }
    }

    protected override Transcript? TranscriptOf(HubState state) =>
        _sessionId is { } shown ? state.Transcripts.GetValueOrDefault(shown)
        : WorkspaceId is { } id && WorkspaceSessions.Find(state, id) is { } session ? state.Transcripts.GetValueOrDefault(session.SessionId)
        : null;

    private bool IsGone(HubState state) => state.Loaded && !state.Workspaces.Any(w => string.Equals(w.Id, WorkspaceId, StringComparison.Ordinal));

    protected override HeaderView Header(HubState state)
    {
        if (_sessionId is { } chat)
        {
            return SessionHeader(state, chat);
        }

        var activity = WorkspaceId is { } shown ? WorkspaceSessions.ActivityOf(state, shown) : SessionActivity.None;
        (StateKey, StateText) = activity == SessionActivity.Waiting
            && WorkspaceId is { } asking && WorkspaceSessions.Find(state, asking) is { } session && AsksQuestions(state, session.SessionId)
                ? ("waiting", Localizer.Get("chat.state.waitingAnswer"))
                : StateOf(activity, Localizer);
        if (WorkspaceId is not { } id)
        {
            return new HeaderView(null, null, StateKey, StateText, false, Localizer.Get("chat.none"), null);
        }

        _title = state.Workspaces.FirstOrDefault(w => string.Equals(w.Id, id, StringComparison.Ordinal))?.Title ?? _title;
        var gone = IsGone(state);
        var started = activity != SessionActivity.None;
        // The agent itself, not its background subagents or commands: a message reaches an agent that waits for them.
        var own = WorkspaceSessions.Find(state, id);
        var atWork = own is not null
            && WorkspaceSessions.TurnActivityOf(state, own) is SessionActivity.Working or SessionActivity.Waiting;
        var notice = gone ? "chat.gone" : started ? null : "chat.notStarted";
        var composer = new ComposerView(
            IsEnabled: !gone,
            Localizer.Get(atWork ? "chat.composer.working" : "chat.composer.placeholder"),
            Localizer.Get(started ? "chat.send" : "chat.start"),
            started ? null : StartText,
            gone ? null : OtherAgentTexts.Warning(Localizer, WorkspaceSessions.OtherAgentActiveIn(state, id)),
            Mode: ModeView(ShownSessionId(state)));
        return new HeaderView(id, _title, StateKey, StateText, CanStop: atWork, notice is null ? null : Localizer.Get(notice), composer, InGroup(state, id), Beside, TypingText: TypingText(state, own));
    }

    // The title is in the header above the page, which the content has too.
    private static ChatPageView Beside { get; } = new() { HidesTitle = true };

    // The head of a chat without a workspace: its request as the title, its state, 停止 while it works, and a composer
    // that continues it. A chat deleted meanwhile shows nothing.
    private HeaderView SessionHeader(HubState state, Guid shown)
    {
        if (state.Sessions.FirstOrDefault(s => s.SessionId == shown) is not { } chat)
        {
            (StateKey, StateText) = StateOf(SessionActivity.None, Localizer);
            return new HeaderView(null, null, StateKey, StateText, false, Localizer.Get("chat.none"), null);
        }

        var activity = WorkspaceSessions.ActivityOf(state, chat);
        (StateKey, StateText) = activity == SessionActivity.Waiting && AsksQuestions(state, shown)
            ? ("waiting", Localizer.Get("chat.state.waitingAnswer"))
            : StateOf(activity, Localizer);
        var atWork = WorkspaceSessions.TurnActivityOf(state, chat) is SessionActivity.Working or SessionActivity.Waiting;
        var composer = new ComposerView(
            IsEnabled: true,
            Localizer.Get(atWork ? "chat.composer.working" : "chat.composer.placeholder"),
            Localizer.Get("chat.send"),
            Mode: ModeView(shown));
        return new HeaderView(null, ChatTitle(state, chat), StateKey, StateText, CanStop: atWork, null, composer, SessionKey(shown), Beside with { IsChat = !chat.IsNewTask, CanRetry = activity == SessionActivity.Failed }, TypingText: TypingText(state, chat));
    }

    // The first line of the developer's request; a new task's chat without its /sforge:forge preamble.
    private static string ChatTitle(HubState state, AgentSessionInfo chat)
    {
        var first = state.Transcripts.GetValueOrDefault(chat.SessionId)?.Entries.OfType<DeveloperMessage>().FirstOrDefault()?.Text;
        var line = first is null ? null : NewTaskPrompt.RequestOf(first).Split('\n', 2)[0].Trim();
        return string.IsNullOrEmpty(line) ? chat.Name : line;
    }
}
