using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Theming;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The collapsible chat panel on the right: the conversation of one workspace's agent, drawn by the chat web page
/// (the protocol is <see cref="ConversationPageClient"/>'s).
/// </summary>
public partial class ChatPanelViewModel : ConversationPageClient, IChatPanel
{
    /// <summary>What the start state's composer holds (start-message decision).</summary>
    private const string StartText = "/sforge:forge";

    private readonly IConversations? _conversations;

    // What the page shows; the title stays when the workspace leaves the list (panel-gone).
    private string? _repository;
    private string? _title;

    public ChatPanelViewModel(ThemeService theme, Localizer localizer)
        : base(theme, localizer, null, null, null, null)
    {
        ToggleText = localizer.Get("chatPanel.toggle");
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
        : base(theme, localizer, hub ?? throw new ArgumentNullException(nameof(hub)), sessions, links, time ?? throw new ArgumentNullException(nameof(time)), conversations)
    {
        ToggleText = localizer.Get("chatPanel.toggle");
        _stateText = localizer.Get("chat.state.none");
        _conversations = conversations;
        _repository = hub.State.RepositoryPath;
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

    public string ToggleText { get; }

    [ObservableProperty]
    private bool _isExpanded = true;

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;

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
            case SendMessage send:
                // Never throws: SendAsync of the conversations answers false instead.
                _ = SendAsync(send);
                break;
            case StopTurnMessage { WorkspaceId: { } stopped } when stopped == WorkspaceId:
                _ = _conversations?.StopTurnAsync(stopped);
                break;
            case PermissionModeMessage pick:
                PickPermissionMode(pick);
                break;
            case PermissionModeRetryMessage retry:
                RetryPermissionMode(retry);
                break;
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

    private Guid? ShownSessionId(HubState state) => WorkspaceId is { } id ? WorkspaceSessions.Find(state, id)?.SessionId : null;

    // Every send gets exactly one answer, with the workspace it named: the page waits for it.
    private async Task SendAsync(SendMessage message)
    {
        if (Hub is null || _conversations is null || message.WorkspaceId is not { } id || id != WorkspaceId || IsGone(Hub.State) || string.IsNullOrWhiteSpace(message.Text))
        {
            Post(new SendResultMessage(message.WorkspaceId, false));
            return;
        }

        if (!message.Confirmed && WorkspaceSessions.IsTerminalAgentActive(Hub.State, id))
        {
            Post(new ConfirmStartMessage(id, Localizer.Get("chat.confirm.question")));
            return;
        }

        var sent = await _conversations.SendAsync(id, message.Text).ConfigureAwait(true);
        Post(new SendResultMessage(id, sent));
    }

    private void ShowWorkspace(string? workspaceId, ChatFocus focus)
    {
        if (!string.Equals(workspaceId, WorkspaceId, StringComparison.Ordinal))
        {
            WorkspaceId = workspaceId;
            _title = workspaceId;
            SendConversation();
        }

        RequestFocus(focus);
    }

    protected override void OnHubChanged(HubChangedEventArgs e)
    {
        var state = e.State;
        if (!string.Equals(state.RepositoryPath, _repository, StringComparison.OrdinalIgnoreCase))
        {
            _repository = state.RepositoryPath;
            ShowWorkspace(null, ChatFocus.None);
            return;
        }

        if (WorkspaceId is not null)
        {
            base.OnHubChanged(e);
        }
    }

    protected override Transcript? TranscriptOf(HubState state) =>
        WorkspaceId is { } id && WorkspaceSessions.Find(state, id) is { } session ? state.Transcripts.GetValueOrDefault(session.SessionId) : null;

    private bool IsGone(HubState state) => state.Loaded && !state.Workspaces.Any(w => string.Equals(w.Id, WorkspaceId, StringComparison.Ordinal));

    protected override HeaderView Header(HubState state)
    {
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
        // The agent itself, not its background subagents: a message reaches an agent that waits for them.
        var own = WorkspaceSessions.Find(state, id);
        var atWork = own is not null
            && WorkspaceSessions.TurnActivityOf(state, own) is SessionActivity.Working or SessionActivity.Waiting;
        var notice = gone ? "chat.gone" : started ? null : "chat.notStarted";
        var composer = new ComposerView(
            IsEnabled: !gone,
            Localizer.Get(atWork ? "chat.composer.working" : "chat.composer.placeholder"),
            Localizer.Get(started ? "chat.send" : "chat.start"),
            started ? null : StartText,
            !gone && WorkspaceSessions.IsTerminalAgentActive(state, id) ? Localizer.Get("chat.terminalWarning") : null,
            Mode: ModeView(ShownSessionId(state)));
        return new HeaderView(id, _title, StateKey, StateText, CanStop: atWork, notice is null ? null : Localizer.Get(notice), composer, TypingText: TypingText(state, own));
    }
}
