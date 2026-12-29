using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Mentions;
using Sforge.App.Core.Theming;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The chat beside the workspace list (chat-place decision): the conversation of one workspace's agent, or of a chat that
/// has no workspace yet (a new task's, after-send), drawn by the chat web page (the protocol is
/// <see cref="ConversationPageClient"/>'s). <see cref="RightSide"/> says whether it shows. In its place the read-only
/// conversation of one of its agents can stand (<see cref="ShowAgent"/>), or the output of a background command.
/// </summary>
public partial class ChatPanelViewModel : ConversationPageClient, IChatPanel
{
    /// <summary>What the start state's message box holds (start-message decision).</summary>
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

    // The workspace whose stage has the open agent: the shown conversation may be of a chat that visits it.
    private string? _agentHome;

    // How often the output of the open background command is read.
    private static readonly TimeSpan OutputInterval = TimeSpan.FromSeconds(0.5);

    private readonly TranscriptSource? _source;
    private readonly ICommandOutputReader? _outputs;
    private ITimer? _outputTimer;
    private CommandOutput? _output;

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
        RightSide? right = null,
        MessageBoxServices? box = null,
        SentFiles? sent = null,
        TranscriptSource? source = null,
        ICommandOutputReader? outputs = null)
        : base(theme, localizer, hub ?? throw new ArgumentNullException(nameof(hub)), sessions, links, time ?? throw new ArgumentNullException(nameof(time)), conversations, clipboard, desk, box, sent)
    {
        _stateText = localizer.Get("chat.state.none");
        _conversations = conversations;
        _sessions = sessions;
        _time = time;
        _right = right ?? new RightSide();
        _repository = hub.State.RepositoryPath;
        _source = source;
        _outputs = outputs;
    }

    /// <summary>The shown workspace; null before any is picked.</summary>
    [ObservableProperty]
    private string? _workspaceId;

    /// <summary>The state of the shown workspace's agent: none, working, waiting, idle, or failed .</summary>
    [ObservableProperty]
    private string _stateKey = "none";

    [ObservableProperty]
    private string _stateText;

    /// <summary>The agent whose conversation is open, as it was seen last; null for the lead's.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReadOnlyText))]
    [NotifyCanExecuteChangedFor(nameof(LeaveAgentCommand))]
    private StageAgent? _agent;

    public string? AgentId => Agent?.Id;

    public event EventHandler? AgentChanged;

    /// <summary>"唯讀：implementer · 共用訊息框" in place of the message box (agent-readonly); null for the lead's conversation.</summary>
    public string? ReadOnlyText => Agent is not { } agent ? null
        : agent.Task.Length == 0 ? Localizer.Format("chat.agent.readOnly", NameOf(agent))
        : Localizer.Format("chat.agent.readOnlyTask", NameOf(agent), agent.Task);

    /// <summary>回到 lead (agent-back).</summary>
    public string BackText => Localizer.Get("chat.agent.back");

    private string NameOf(StageAgent agent) => agent.Kind == StageAgentKind.Command ? Localizer.Get("stage.command") : agent.Name;

    public void ShowAgent(string? workspaceId, Guid? sessionId, string? agentId)
    {
        if (Hub is not { State: var state } || (workspaceId is null && sessionId is null))
        {
            return;
        }

        var agent = agentId is null ? null : AgentIn(state, workspaceId, sessionId, agentId);
        Select(workspaceId is null ? null : ConversationIn(workspaceId), sessionId, workspaceId, agent);
        _right.Open(RightSideKind.Chat, AddressOf(workspaceId, sessionId));
    }

    public void ShowVisitor(string workspaceId, Guid visitorId)
    {
        if (Hub?.State.Sessions.FirstOrDefault(s => s.SessionId == visitorId) is { WorkspaceId: { } home })
        {
            Select(home, null, workspaceId, null);
            _right.Open(RightSideKind.Chat, AddressOf(workspaceId, null));
        }
    }

    /// <summary>回到 lead, and Esc.</summary>
    [RelayCommand(CanExecute = nameof(HasAgent))]
    private void LeaveAgent() => Select(WorkspaceId, _sessionId, _agentHome, null);

    private bool HasAgent => Agent is not null && IsShown;

    private StageAgent? AgentIn(HubState state, string? workspaceId, Guid? sessionId, string agentId) =>
        StageSubject.Of(state, workspaceId, sessionId) is not { } subject ? null
        : AgentStage.Of(subject.State, subject.Workspace, _time!.GetUtcNow(), TimeSpan.MaxValue).Agents.Find(a => a.Id == agentId);

    private AgentConversation? OpenConversation(HubState state) =>
        Agent is { } agent && StageSubject.Of(state, _agentHome, _sessionId) is { } subject ? AgentStage.ConversationOf(subject.State, subject.Workspace, agent) : null;

    // What the page shows changes at once: it gets the whole of the new conversation, and nothing of the one before.
    private void Select(string? workspaceId, Guid? sessionId, string? agentHome, StageAgent? agent)
    {
        var isSame = string.Equals(workspaceId, WorkspaceId, StringComparison.Ordinal) && sessionId == _sessionId;
        var isSameAgent = AgentId == agent?.Id;
        if (isSame && isSameAgent)
        {
            return;
        }

        if (!isSame)
        {
            _sessionId = sessionId;
            WorkspaceId = workspaceId;
            _title = workspaceId;
        }

        _agentHome = agentHome;
        Agent = agent;
        Follow();
        SendConversation();
        if (!isSameAgent)
        {
            AgentChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // What grows by itself is read often only while it is in sight.
    private void Follow()
    {
        _source?.View(IsShown ? Agent?.ListedSessionId : null);
        _outputTimer?.Dispose();
        _outputTimer = null;
        _output = null;
        if (IsShown && Agent is { Kind: StageAgentKind.Command } command && _outputs is not null)
        {
            _outputTimer = _time!.CreateTimer(_ => ReadOutput(command.Id), null, TimeSpan.Zero, OutputInterval);
        }
    }

    // On the thread of the timer; what was read belongs to the page's.
    private void ReadOutput(string id)
    {
        var read = OpenConversation(Hub!.State)?.Run?.OutputPath is { } path ? _outputs!.Read(path) : null;
        OnContext(() =>
        {
            if (AgentId == id && read is not null && read != _output)
            {
                _output = read;
                Post(new EntryMessage(OutputEntry()));
            }
        });
    }

    private EntryView OutputEntry() => _output switch
    {
        null or { Text: "" } => new(1, EntryKind.Line, Localizer.Get("chat.output.none")),
        { Text: null } => new(1, EntryKind.Line, Localizer.Get("chat.output.gone")),
        { Text: var text } => new(1, EntryKind.Output, text, IsDetailCut: _output.IsCut),
    };

    protected override IReadOnlyList<EntryView> EntriesOf(Transcript? transcript, HubState state) =>
        Agent is { Kind: StageAgentKind.Command } ? [OutputEntry()] : base.EntriesOf(transcript, state);

    protected override IReadOnlyList<AgentRun> AgentsOf(HubState state) =>
        Agent is null ? TranscriptOf(state)?.Agents ?? [] : OpenConversation(state)?.Agents ?? [];

    // Who gave an agent its work: the lead, or the agent that started it. A terminal's lead is talked to by the developer.
    protected override string? Sender => Agent switch
    {
        null or { Kind: StageAgentKind.Terminal } => null,
        { Parent: { } parent } when AgentIn(Hub!.State, _agentHome, _sessionId, parent) is { } above => above.Name,
        _ => "lead",
    };

    protected override IEnumerable<TranscriptEntry> NamedEntries(HubChangedEventArgs e, Transcript shown)
    {
        ArgumentNullException.ThrowIfNull(e);
        return Agent is { } agent ? e.Changes.OfType<AgentEntryChanged>().Where(c => c.AgentId == agent.Id).Select(c => c.Entry) : base.NamedEntries(e, shown);
    }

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
            ShowWorkspace(linked, ChatFocus.None);
            _right.Open(RightSideKind.Chat, AddressOf(linked, null));
            RequestFocus(focus);
            return;
        }

        // The conversation of an agent stays open over a look at something else; who asks for a place in the lead's gets that.
        if (_sessionId != sessionId || focus != ChatFocus.None)
        {
            Select(null, sessionId, null, null);
        }

        // Only then: the page hears of the keyboard once it shows, and this may be its first time.
        _right.Open(RightSideKind.Chat, AddressOf(null, sessionId));
        RequestFocus(focus);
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
            var isChanged = field != value;
            field = value;
            if (!value)
            {
                ReleaseCountdown();
            }

            if (isChanged)
            {
                LeaveAgentCommand.NotifyCanExecuteChanged();
                Follow();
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
            case ShowAgentMessage show when Hub is not null:
                // The conversation of a chat that visits the workspace names agents of its own.
                var home = _agentHome ?? _right.Address?.WorkspaceId;
                ShowAgent(AgentIn(Hub.State, home, _sessionId, show.AgentId) is null ? WorkspaceId : home, _sessionId, show.AgentId);
                break;
            case LeaveAgentMessage:
                LeaveAgentCommand.Execute(null);
                break;
            case RetryMessage retry when _sessionId is { } session && retry.Conversation == SessionKey(session):
                _ = RestartAsync(session);
                break;
            case DismissFailureMessage dismiss when _sessionId is { } session && dismiss.Conversation == SessionKey(session):
                Hub?.Apply(new AgentFailureDismissed(session, _time!.GetUtcNow()));
                break;
            case StopTurnMessage stop when _sessionId is { } session && stop.Conversation == SessionKey(session):
                _ = _conversations?.StopSessionTurnAsync(session);
                break;
            case StopTurnMessage { WorkspaceId: { } stopped } stop when stopped == WorkspaceId && stop.Conversation == WorkspaceKey():
                StopTurn();
                break;
        }
    }

    public override void StopTurn()
    {
        if (WorkspaceId is { } id)
        {
            _ = _conversations?.StopTurnAsync(id);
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

    // Null without a group: the page names the conversation by its workspace id alone.
    private string? WorkspaceKey() => Hub is null ? null : InGroup(Hub.State, WorkspaceId);

    protected override Guid? ShownSession(HubState state) => _sessionId ?? (WorkspaceId is { } id ? WorkspaceSessions.Find(state, id)?.SessionId : null);

    protected override IReadOnlyList<MentionRepository> RepositoriesOf(HubState state) => MentionRepositories.OfConversation(state, WorkspaceId);

    public override async Task<MessageSendResult> SendAsync(string key, string message, bool isConfirmed)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (_conversations is null || Hub is not { State: var state })
        {
            return new MessageSendResult(false);
        }

        if (_sessionId is { } session)
        {
            return new MessageSendResult(key == SessionKey(session) && await _conversations.SendToSessionAsync(session, message).ConfigureAwait(true));
        }

        if (WorkspaceId is not { } id || key != (WorkspaceKey() ?? id) || IsGone(state))
        {
            // Written for a conversation that is not shown any more.
            return new MessageSendResult(false);
        }

        return !isConfirmed && WorkspaceSessions.OtherAgentActiveIn(state, id) is not OtherAgent.None and var other
            ? new MessageSendResult(false, OtherAgentTexts.Question(Localizer, other))
            : new MessageSendResult(await _conversations.SendAsync(_repository, id, message).ConfigureAwait(true));
    }

    // The key of a chat's unsent text and of what the page asks of it: a chat without a workspace has no workspace id.
    private static string SessionKey(Guid sessionId) => "session-" + sessionId.ToString("D");

    private void ShowWorkspace(string? workspaceId, ChatFocus focus)
    {
        if (!string.Equals(workspaceId, WorkspaceId, StringComparison.Ordinal) || _sessionId is not null || focus != ChatFocus.None)
        {
            Select(workspaceId, null, null, null);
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
            Select(linked, null, linked, Agent);
            if (_right.Address?.SessionId == shown)
            {
                _right.Rename(AddressOf(linked, null));
            }
            return;
        }

        if (AgentId is { } id && AgentIn(state, _agentHome, _sessionId, id) is { } agent)
        {
            Agent = agent;
        }

        if (WorkspaceId is not null || _sessionId is not null)
        {
            base.OnHubChanged(e);
        }
    }

    protected override Transcript? TranscriptOf(HubState state) =>
        Agent is not null ? OpenConversation(state)?.Transcript
        : _sessionId is { } shown ? state.Transcripts.GetValueOrDefault(shown)
        : WorkspaceId is { } id && WorkspaceSessions.Find(state, id) is { } session ? state.Transcripts.GetValueOrDefault(session.SessionId)
        : null;

    private bool IsGone(HubState state) => state.Loaded && !state.Workspaces.Any(w => string.Equals(w.Id, WorkspaceId, StringComparison.Ordinal));

    protected override HeaderView Header(HubState state)
    {
        if (Agent is { } agent)
        {
            var (key, text) = StateOf(agent.IsRunning && agent.Kind != StageAgentKind.Command ? SessionActivity.Working : SessionActivity.Idle, Localizer);
            var isEmpty = agent.Kind != StageAgentKind.Command && TranscriptOf(state) is null or { Entries.IsEmpty: true };
            return new HeaderView(WorkspaceId, NameOf(agent), key, text, CanStop: false, isEmpty ? Localizer.Get("chat.agent.unread") : null, "agent-" + agent.Id, AsAgent);
        }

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
            return new HeaderView(null, null, StateKey, StateText, false, Localizer.Get("chat.none"));
        }

        _title = state.Workspaces.FirstOrDefault(w => string.Equals(w.Id, id, StringComparison.Ordinal))?.Title ?? _title;
        var gone = IsGone(state);
        var started = activity != SessionActivity.None;
        var own = WorkspaceSessions.Find(state, id);
        var notice = gone ? "chat.gone" : started ? null : "chat.notStarted";
        return new HeaderView(id, _title, StateKey, StateText, CanStop: false, notice is null ? null : Localizer.Get(notice), InGroup(state, id), OfWorkspace, TypingText: TypingText(state, own));
    }

    internal override BoxView? BoxOf(HubState state)
    {
        if (Agent is not null)
        {
            return null;
        }

        if (_sessionId is { } chat)
        {
            return state.Sessions.FirstOrDefault(s => s.SessionId == chat) is { } shown
                ? new BoxView(SessionKey(chat), true, PlaceholderOf(state, shown), Localizer.Get("chat.send"), Localizer.Get("chat.composer.hint"), Mode: ModeView(chat))
                : null;
        }

        if (WorkspaceId is not { } id)
        {
            return null;
        }

        var gone = IsGone(state);
        var isStarted = WorkspaceSessions.ActivityOf(state, id) != SessionActivity.None;
        return new BoxView(
            InGroup(state, id) ?? id,
            IsEnabled: !gone,
            PlaceholderOf(state, WorkspaceSessions.Find(state, id)),
            Localizer.Get(isStarted ? "chat.send" : "chat.start"),
            Localizer.Get("chat.composer.hint"),
            isStarted ? string.Empty : StartText,
            gone ? null : OtherAgentTexts.Warning(Localizer, WorkspaceSessions.OtherAgentActiveIn(state, id)),
            ModeView(ShownSession(state)))
        {
            CanStop = !gone && IsAtWork(state, WorkspaceSessions.Find(state, id)),
        };
    }

    private string PlaceholderOf(HubState state, AgentSessionInfo? session) =>
        Localizer.Get(IsAtWork(state, session) ? "chat.composer.working" : "chat.composer.placeholder");

    // The agent itself, not its background subagents or commands: a message reaches an agent that waits for them.
    private static bool IsAtWork(HubState state, AgentSessionInfo? session) =>
        session is not null && WorkspaceSessions.TurnActivityOf(state, session) is SessionActivity.Working or SessionActivity.Waiting;

    // The title is in the header above the page, which the content has too.
    private static ChatPageView Beside { get; } = new() { HidesTitle = true };

    // The stage says what the lead does, and 停止 is beside the message box (turn-stop-place decision).
    private static ChatPageView OfWorkspace { get; } = new() { HidesTitle = true, HidesHead = true };

    private static ChatPageView AsAgent { get; } = new() { HidesTitle = true, HidesHead = true, IsAgent = true };

    // The head of a chat without a workspace: its request as the title, its state, and 停止 while it works. A chat deleted meanwhile shows nothing.
    private HeaderView SessionHeader(HubState state, Guid shown)
    {
        if (state.Sessions.FirstOrDefault(s => s.SessionId == shown) is not { } chat)
        {
            (StateKey, StateText) = StateOf(SessionActivity.None, Localizer);
            return new HeaderView(null, null, StateKey, StateText, false, Localizer.Get("chat.none"));
        }

        var activity = WorkspaceSessions.ActivityOf(state, chat);
        (StateKey, StateText) = activity == SessionActivity.Waiting && AsksQuestions(state, shown)
            ? ("waiting", Localizer.Get("chat.state.waitingAnswer"))
            : StateOf(activity, Localizer);
        return new HeaderView(null, ChatsViewModel.TitleOf(state, chat, Localizer), StateKey, StateText, CanStop: IsAtWork(state, chat), null, SessionKey(shown), Beside with { IsChat = !chat.IsNewTask, CanRetry = activity == SessionActivity.Failed }, TypingText: TypingText(state, chat));
    }
}
