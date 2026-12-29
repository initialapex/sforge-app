using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Mentions;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Theming;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The app side of one chat web page (src/Sforge.App.Web/chat) that shows one conversation of the hub. The page sends
/// <c>ready</c>, this answers <c>init</c>, the page answers <c>init-ack</c>; from then on the page gets the whole
/// conversation when the shown one changes, and one message per changed entry or head. The message box under the page is the
/// app's own (<see cref="Box"/>). What is shown, its head, its box, and what the page asks of it belong to the subclass: the
/// chat panel or the 對話 page.
/// </summary>
public abstract partial class ConversationPageClient : ObservableObject, IWebPageClient, IMessageBoxOwner
{
    /// <summary>Growing text reaches the page at most this often.</summary>
    private static readonly TimeSpan TextInterval = TimeSpan.FromMilliseconds(50);

    private readonly ThemeService _theme;
    private readonly IAgentSessions? _sessions;
    private readonly IConversations? _conversations;
    private readonly ILinkOpener? _links;
    private readonly IClipboardService? _clipboard;
    private readonly QuestionDesk? _desk;
    private readonly SentFiles? _sent;
    private readonly TimeProvider _time;
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private readonly ITimer? _textTimer;
    private IWebBridge? _page;

    // What the page shows.
    private Transcript? _transcript;
    private HeaderView? _header;

    // The withdrawn questions whose answers the page shows.
    private IReadOnlyList<CancelledQuestions> _cancelled = [];

    // The prompt whose countdown the pointer or the focus of the page is on; null when it is on none.
    private string? _heldPrompt;

    // Asked for before the page was connected.
    private ChatFocus _waitingFocus;

    // Growing text that came within the interval after the last one; a following entry sends it at once.
    private AgentMessage? _heldText;
    private bool _textJustSent;

    // The mode switches of running claudes that are not settled: in flight (Error null) or failed with claude's reason;
    // a switch that succeeded leaves. The menu's entries are one list, so an unchanged head stays equal.
    private readonly Dictionary<Guid, (PermissionMode Target, string? Error)> _modeSwitches = [];
    private readonly IReadOnlyList<PermissionModeChoice> _modeChoices;

    protected ConversationPageClient(
        ThemeService theme, Localizer localizer, ForgeHub? hub, IAgentSessions? sessions, ILinkOpener? links, TimeProvider? time, IConversations? conversations = null,
        IClipboardService? clipboard = null, QuestionDesk? desk = null, MessageBoxServices? box = null, SentFiles? sent = null)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _theme = theme;
        Localizer = localizer;
        Hub = hub;
        _sessions = sessions;
        _conversations = conversations;
        _modeChoices = [.. Enum.GetValues<PermissionMode>().Select(m => new PermissionModeChoice(m, ConversationText.ModeName(m, localizer), ConversationText.ModeDetail(m, localizer)))];
        _links = links;
        _clipboard = clipboard;
        _sent = sent;
        _desk = desk ?? (hub is null || sessions is null || time is null ? null : new QuestionDesk(hub, sessions, time));
        _time = time ?? TimeProvider.System;
        _status = localizer.Get("chatPage.connecting");
        Box = new MessageBoxViewModel(box ?? MessageBoxServices.TextOnly(localizer), this);
        if (hub is not null && time is not null)
        {
            _textTimer = time.CreateTimer(_ => OnContext(SendHeldText), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            hub.Changed += (_, e) => OnHubChanged(e);
        }
    }

    /// <summary>The page this client talks to.</summary>
    public virtual Uri Source => WebPages.Chat;

    [ObservableProperty]
    private string _status;

    /// <summary>True while the page is there and answers; the view shows <see cref="Status"/> otherwise.</summary>
    [ObservableProperty]
    private bool _isConnected;

    /// <summary>The message box of the shown conversation.</summary>
    public MessageBoxViewModel Box { get; }

    /// <summary>False where there is nothing to write to: nothing is shown, or a conversation that can only be read.</summary>
    [ObservableProperty]
    private bool _hasBox;

    /// <summary>The keyboard belongs in the message box.</summary>
    public event EventHandler? KeyboardRequested;

    IReadOnlyList<MentionRepository> IMessageBoxOwner.Repositories => Hub is null ? [] : RepositoriesOf(Hub.State);

    bool IMessageBoxOwner.NeedsText => false;

    bool IMessageBoxOwner.NamesRepositories => false;

    string? IMessageBoxOwner.AgentFolder =>
        Hub?.State.Sessions.FirstOrDefault(s => s.SessionId == ShownSession(Hub.State))?.WorkingDirectory
        ?? (((IMessageBoxOwner)this).Repositories is [var own, ..] ? own.Folder : null);

    protected Localizer Localizer { get; }

    protected ForgeHub? Hub { get; }

    public void Attach(IWebBridge bridge)
    {
        ArgumentNullException.ThrowIfNull(bridge);
        if (_page is not null)
        {
            _page.MessageReceived -= OnPageMessage;
        }

        IsConnected = false;
        ReleaseCountdown();
        _page = bridge;
        _page.MessageReceived += OnPageMessage;
    }

    public void OnLoadFailed(string reason)
    {
        IsConnected = false;
        ReleaseCountdown();
        Status = Localizer.Format("chatPage.failed", reason);
    }

    /// <summary>The transcript of the shown conversation; null when there is none.</summary>
    protected abstract Transcript? TranscriptOf(HubState state);

    /// <summary>The agents whose rows in the shown conversation lead to their own; none where they cannot be opened.</summary>
    protected virtual IReadOnlyList<AgentRun> AgentsOf(HubState state) => [];

    /// <summary>Who writes to the agent of the shown conversation; null for the developer.</summary>
    protected virtual string? Sender => null;

    /// <summary>The entries that <paramref name="e"/> names in the shown conversation, whose transcript is <paramref name="shown"/>.</summary>
    protected virtual IEnumerable<TranscriptEntry> NamedEntries(HubChangedEventArgs e, Transcript shown)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(shown);
        return e.Changes.OfType<TranscriptEntryChanged>().Where(c => c.SessionId == shown.SessionId).Select(c => c.Entry);
    }

    /// <summary>The head of the shown conversation.</summary>
    protected abstract HeaderView Header(HubState state);

    /// <summary>The message box of the shown conversation; null when it has none.</summary>
    internal abstract BoxView? BoxOf(HubState state);

    /// <summary>The session of the shown conversation; null when it has none yet.</summary>
    protected abstract Guid? ShownSession(HubState state);

    /// <summary>What @ searches in the shown conversation.</summary>
    protected abstract IReadOnlyList<MentionRepository> RepositoriesOf(HubState state);

    /// <summary>Sends the box's message to the conversation of the key.</summary>
    public abstract Task<MessageSendResult> SendAsync(string key, string message, bool isConfirmed);

    /// <summary>A message of the page that is about the shown conversation: 停止, 再試一次, and the like.</summary>
    protected abstract void Receive(BridgeMessage message);

    /// <summary>
    /// The key of a workspace's conversation while a group is open. Its repositories may have workspaces of one id, and
    /// the box keeps unsent text and the page names what it asks by the key, so the repository is part of it.
    /// </summary>
    protected static string? InGroup(HubState state, string? key)
    {
        ArgumentNullException.ThrowIfNull(state);
        return key is not null && state.Others.Count > 0 ? key + "@" + state.RepositoryPath : null;
    }

    /// <summary>Shows the box of the conversation as the hub is now; unsent text and attachments stay with their conversation.</summary>
    protected void ShowBox(HubState state)
    {
        var view = BoxOf(state);
        HasBox = view is not null;
        if (view is null)
        {
            return;
        }

        Box.Show(view.Key, view.Prefill);
        Box.Placeholder = view.Placeholder;
        Box.ButtonText = view.ButtonText;
        Box.Hint = view.Hint;
        Box.Warning = view.Warning;
        Box.Mode = view.Mode;
        Box.IsEnabled = view.IsEnabled;
        Box.CanStop = view.CanStop;
    }

    /// <summary>Sends what the page shows from the start: the head and every entry of the shown conversation.</summary>
    protected void SendConversation()
    {
        _heldText = null;
        ReleaseCountdown();
        if (Hub?.State is not { } state)
        {
            return;
        }

        _transcript = TranscriptOf(state);
        _cancelled = state.CancelledQuestions;
        _header = Header(state);
        ShowBox(state);
        Post(new ConversationMessage(_header, EntriesOf(_transcript, state)));
    }

    /// <summary>
    /// The page is out of sight or shows something else: a countdown that the pointer was on goes on, because the page
    /// may not say that the pointer left.
    /// </summary>
    protected void ReleaseCountdown() => HoldCountdown(null);

    /// <summary>Scrolls the page to and focuses <paramref name="focus"/>, once it is connected; the message box is the app's.</summary>
    protected void RequestFocus(ChatFocus focus)
    {
        if (focus == ChatFocus.Composer)
        {
            _waitingFocus = ChatFocus.None;
            KeyboardRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        _waitingFocus = focus;
        SendFocus();
    }

    /// <summary>Shows the box again, and sends the head again when it changed.</summary>
    protected void SendHeader(HubState state)
    {
        ShowBox(state);
        var header = Header(state);
        if (header != _header)
        {
            _header = header;
            Post(new HeaderMessage(header));
        }
    }

    // The page hears nothing before its handshake: it gets the whole conversation after it.
    protected void Post(BridgeMessage message)
    {
        if (IsConnected)
        {
            _page?.Post(message);
        }
    }

    /// <summary>The shown conversation's changes: a new transcript is sent whole, otherwise each changed entry.</summary>
    protected virtual void OnHubChanged(HubChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var state = e.State;
        var transcript = TranscriptOf(state);
        if (transcript?.SessionId != _transcript?.SessionId || transcript?.Entries.Count < _transcript?.Entries.Count)
        {
            // Another conversation, or one that was read again from its start.
            SendConversation();
            return;
        }

        var before = _transcript;
        _transcript = transcript;
        var changed = ChangedEntries(before, transcript, e).ToList();
        changed.AddRange(ChangedCancelled(changed, transcript, state.CancelledQuestions));
        foreach (var entry in changed.Concat(ChangedQuestions(changed, transcript, e)))
        {
            SendEntry(entry, state);
        }

        SendHeader(state);
    }

    private void OnPageMessage(object? sender, BridgeMessage message)
    {
        switch (message)
        {
            case ReadyMessage when _page is not null:
                IsConnected = false;
                _page.Post(new InitMessage(_theme.Current, Localizer.Locale.ToTag(), Localizer.Table()));
                _theme.Attach(_page);
                break;
            case InitAckMessage ack:
                Status = Localizer.Format("chatPage.connected", ack.StringCount, ack.Locale, ack.Theme.ToWire());
                IsConnected = true;
                SendConversation();
                SendFocus();
                break;
            case AnswerMessage answer:
                _sessions?.AnswerPermission(answer.RequestId, AnswerOf(answer));
                break;
            case DenyReasonMessage denied:
                Hub?.Apply(new DenyReasonSet(denied.RequestId, denied.Reason, _time.GetUtcNow()));
                break;
            case DismissPermissionMessage dismissed:
                Hub?.Apply(new RefusedPermissionDismissed(dismissed.RequestId, _time.GetUtcNow()));
                break;
            case AskAnswerMessage ask when AnswersOf(ask) is { } answers:
                _desk?.Answer(ask.RequestId, PermissionAnswer.Answered(answers));
                break;
            case AskAnswerMessage:
                // A question without an answer, or a prompt that is gone: nothing reaches the agent.
                break;
            case AskPickMessage pick:
                _desk?.Pick(pick.RequestId, pick.Question, new QuestionPick(pick.Options, pick.Other));
                break;
            case AskUndoMessage undo:
                _desk?.Undo(undo.RequestId);
                break;
            case AskSendNowMessage now:
                _desk?.Send(now.RequestId);
                break;
            case AskHoldMessage hold when hold.Held || hold.RequestId == _heldPrompt:
                HoldCountdown(hold.Held ? hold.RequestId : null);
                break;
            case AskHoldMessage:
                // A late one of a countdown that was let go already.
                break;
            case FocusBoxMessage:
                RequestFocus(ChatFocus.Composer);
                break;
            case OpenLinkMessage link:
                _links?.Open(link.Url);
                break;
            case OpenSentMessage open when SentPart.Parse(open.Part) is { } part && PathOf(part) is { } path:
                if (part.Kind == SentPartKind.Attachment)
                {
                    _sent?.Open(path);
                }
                else
                {
                    _sent?.Show(path);
                }

                break;
            case OpenSentMessage:
                // Of a conversation that is not shown any more.
                break;
            case CopyMessage copy:
                Post(new CopyResultMessage(copy.Id, _clipboard?.TrySetText(copy.Text) ?? false));
                break;
            default:
                Receive(message);
                break;
        }
    }

    /// <summary>
    /// The typing line while the session's agent has no turn of its own but background subagents run (typing-subagent
    /// decision): the oldest one that works, by the name the workspace banner shows, and how many more work; when none
    /// works, who waits for which background command (waiting-text decision). Null otherwise, which is the page's
    /// default, agent 正在工作….
    /// </summary>
    protected string? TypingText(HubState state, AgentSessionInfo? session)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (session is null
            || WorkspaceSessions.TurnActivityOf(state, session) != SessionActivity.Idle
            || state.Transcripts.GetValueOrDefault(session.SessionId) is not { } transcript)
        {
            return null;
        }

        var working = transcript.Subagents.FindAll(s => s.WaitsFor is null);
        if (working.IsEmpty)
        {
            return ConversationText.Waits(transcript.Subagents, transcript.Commands, Localizer);
        }

        var oldest = working[0];
        var name = ConversationText.SubagentName(oldest);
        return working.Count == 1
            ? Localizer.Format("chat.typing.subagent", name, oldest.Description)
            : Localizer.Format("chat.typing.subagentMore", name, oldest.Description, working.Count - 1);
    }

    /// <summary>
    /// The permission mode button of the conversation of <paramref name="sessionId"/> (null: no session yet): the mode its
    /// claude runs in or goes on in after an idle stop, or the default when none runs, with a switch in flight or the one that failed (gui-design).
    /// </summary>
    protected PermissionModeView? ModeView(Guid? sessionId)
    {
        if (_conversations is null)
        {
            return null;
        }

        var running = sessionId is { } id ? _conversations.PermissionModeOf(id) : null;
        var mode = running ?? _conversations.DefaultPermissionMode;
        var name = ConversationText.ModeName(mode, Localizer);
        var label = Localizer.Get("chat.mode.label");
        var title = Localizer.Get("chat.mode.menuTitle");

        // A switch is about a running claude only: once it ended, the button shows the default again.
        if (running is null || !_modeSwitches.TryGetValue(sessionId!.Value, out var pending))
        {
            return new PermissionModeView(mode, label, name, false, title, _modeChoices);
        }

        var target = ConversationText.ModeName(pending.Target, Localizer);
        return pending.Error is not { } error
            ? new PermissionModeView(mode, label, Localizer.Format("chat.mode.switching", target), true, title, _modeChoices)
            : new PermissionModeView(mode, label, name, false, title, _modeChoices, Localizer.Format("chat.mode.failed", target, error, name), Localizer.Get("chat.retry"));
    }

    /// <summary>
    /// A mode picked in the menu (mode-switch, default-source): it becomes the default, and a running claude of the shown
    /// conversation switches to it. Picking the mode it runs in sends nothing.
    /// </summary>
    public void PickMode(PermissionMode mode)
    {
        if (_conversations is null || Hub is null || !HasBox)
        {
            return;
        }

        var sessionId = ShownSession(Hub.State);
        var running = sessionId is { } id ? _conversations.PermissionModeOf(id) : null;
        if (running is not null && _modeSwitches.TryGetValue(sessionId!.Value, out var pending) && pending.Error is null)
        {
            // The button is disabled while a switch is in flight.
            return;
        }

        if (mode != _conversations.DefaultPermissionMode)
        {
            _conversations.SaveDefaultPermissionMode(mode);
        }

        if (running is null)
        {
            RefreshHeader();
        }
        else if (mode != running)
        {
            SwitchMode(sessionId!.Value, mode);
        }
        else if (_modeSwitches.Remove(sessionId!.Value))
        {
            // Back to the mode it runs in: the failed switch is moot.
            RefreshHeader();
        }
    }

    /// <summary>停止 beside the button that sends; only where <see cref="BoxView.CanStop"/> shows it.</summary>
    public virtual void StopTurn()
    {
    }

    /// <summary>再試一次: the shown conversation's switch that failed is sent again.</summary>
    public void RetryMode()
    {
        if (Hub is not null
            && ShownSession(Hub.State) is { } id
            && _conversations?.PermissionModeOf(id) is not null
            && _modeSwitches.TryGetValue(id, out var failed)
            && failed.Error is not null)
        {
            SwitchMode(id, failed.Target);
        }
    }

    // claude's answer is shown in the context the pick came in (the page's thread), or at once without one.
    private void SwitchMode(Guid sessionId, PermissionMode mode)
    {
        _modeSwitches[sessionId] = (mode, null);
        RefreshHeader();
        var context = SynchronizationContext.Current;
        _ = _conversations!.SetPermissionModeAsync(sessionId, mode).ContinueWith(
            set => InContext(context, () => SwitchEnded(sessionId, mode, set)),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void SwitchEnded(Guid sessionId, PermissionMode mode, Task set)
    {
        if (set.IsCompletedSuccessfully)
        {
            _modeSwitches.Remove(sessionId);
        }
        else
        {
            // No token is passed, so a set that did not succeed failed.
            var failure = set.Exception?.InnerException;
            _modeSwitches[sessionId] = (mode, failure switch
            {
                // The app words the failures it knows; a refusal keeps claude's own words.
                PermissionModeException { Kind: PermissionModeFailure.NotRunning } => Localizer.Get("chat.mode.notRunning"),
                PermissionModeException { Kind: PermissionModeFailure.NoAnswer } => Localizer.Get("chat.mode.noAnswer"),
                PermissionModeException refused => refused.Reason,
                _ => failure?.Message ?? set.Status.ToString(),
            });
        }

        RefreshHeader();
    }

    private static void InContext(SynchronizationContext? context, Action action)
    {
        if (context is null || SynchronizationContext.Current == context)
        {
            action();
        }
        else
        {
            context.Post(_ => action(), null);
        }
    }

    private void RefreshHeader()
    {
        if (Hub is not null)
        {
            SendHeader(Hub.State);
        }
    }

    // The answers of a question card by question text (ask-answer-wire); null when the prompt is gone or any question has none.
    private IReadOnlyDictionary<string, string>? AnswersOf(AskAnswerMessage ask) =>
        Hub?.State.Permissions.FirstOrDefault(p => p.Ask.RequestId == ask.RequestId)?.Ask.Questions is { } questions
            ? QuestionAnswers.Of(questions, [.. ask.Answers.Select(a => AskUserQuestion.AnswerText(a.Picked, a.Other))])
            : null;

    // The page has one pointer and one focus, so it holds one countdown at most.
    private void HoldCountdown(string? requestId)
    {
        if (_heldPrompt is { } before && before != requestId)
        {
            _desk?.Hold(before, GetType().Name, false);
        }

        _heldPrompt = requestId;
        if (requestId is not null)
        {
            _desk?.Hold(requestId, GetType().Name, true);
        }
    }

    // 這段 session 都允許 allows with the rule the request offered; a request without one (or gone) is allowed once.
    private PermissionAnswer AnswerOf(AnswerMessage answer)
    {
        if (!answer.Allow)
        {
            return PermissionAnswer.Deny(string.IsNullOrWhiteSpace(answer.Reason) ? null : answer.Reason.Trim());
        }

        return answer.ForSession
            && Hub?.State.Permissions.FirstOrDefault(p => p.Ask.RequestId == answer.RequestId)?.Ask is { Risk: not PermissionRisk.Risky, SessionRule: { } rule }
                ? PermissionAnswer.AllowForSession(rule)
                : PermissionAnswer.AllowOnce;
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

    // The conversation's own inputs name the entries they touched; a prompt's and a session's end name
    // what waits only, so those entries are found by comparing. A row can be named that is the same: what it says of its agent
    // changed.
    private IEnumerable<TranscriptEntry> ChangedEntries(Transcript? before, Transcript? after, HubChangedEventArgs e)
    {
        if (after is null || ReferenceEquals(before, after))
        {
            return [];
        }

        var named = NamedEntries(e, after);
        if (e.IsConversationOnly)
        {
            return named;
        }

        var differing = after.Entries.Where((entry, at) => before is null || at >= before.Entries.Count || !ReferenceEquals(entry, before.Entries[at])).ToList();
        return differing.Concat(named.Where(n => !differing.Exists(d => d.Id == n.Id)));
    }

    // 關閉 on withdrawn questions, on any screen, leaves their entry the plain line.
    private List<TranscriptEntry> ChangedCancelled(IReadOnlyList<TranscriptEntry> changed, Transcript? transcript, IReadOnlyList<CancelledQuestions> now)
    {
        var before = _cancelled;
        _cancelled = now;
        if (transcript is null || ReferenceEquals(before, now))
        {
            return [];
        }

        var differ = before.Except(now).Concat(now.Except(before)).Select(c => c.Ask.RequestId).ToHashSet(StringComparer.Ordinal);
        return [.. transcript.Entries.Where(entry => entry is PermissionEntry prompt && differ.Contains(prompt.Ask.RequestId) && !changed.Contains(entry))];
    }

    // The waiting prompts that show something new although their entries are the same: their draft changed, or the text
    // before them, their background, was completed only now.
    private static IEnumerable<TranscriptEntry> ChangedQuestions(IReadOnlyList<TranscriptEntry> changed, Transcript? transcript, HubChangedEventArgs e)
    {
        var drafts = e.Changes
            .Select(c => c switch { QuestionDraftChanged question => question.RequestId, DenyReasonChanged denied => denied.RequestId, _ => null })
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        var text = changed.OfType<AgentMessage>().FirstOrDefault(m => m.IsComplete);
        if (transcript is null || (drafts.Count == 0 && text is null))
        {
            return [];
        }

        var after = text is null ? -1 : transcript.Entries.FindLastIndex(entry => entry.Id == text.Id);
        return transcript.Entries.Where((entry, at) =>
            entry is PermissionEntry { Outcome: PermissionOutcome.Waiting, Ask: var ask }
            && (drafts.Contains(ask.RequestId) || (ask.Questions is not null && text is not null && at > after))
            && !changed.Contains(entry));
    }

    private void SendEntry(TranscriptEntry entry, HubState state)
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

        Post(new EntryMessage(EntryOf(entry, state)));
    }

    /// <summary>Everything that the page shows of the conversation, from its first entry on.</summary>
    protected virtual IReadOnlyList<EntryView> EntriesOf(Transcript? transcript, HubState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var repositories = RepositoriesOf(state);
        var agents = AgentsOf(state);
        return
        [
            // The first entry of a transcript is 1.
            .. transcript is { IsCut: true } ? (EntryView[])[new(0, EntryKind.Line, Localizer.Get("chat.agent.cut"))] : [],
            .. (transcript?.Entries ?? []).Select(e => ConversationText.Entry(e, Localizer, state, transcript!.SessionId, repositories, agents, Sender)),
        ];
    }

    private EntryView EntryOf(TranscriptEntry entry, HubState state) =>
        ConversationText.Entry(entry, Localizer, state, _transcript?.SessionId ?? default, RepositoriesOf(state), AgentsOf(state), Sender);

    /// <summary>The picture of a sent message that the page shows; no other file, whatever the message says.</summary>
    public string? PictureOf(string part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return SentPart.Parse(part) is { Kind: SentPartKind.Attachment } sent && PathOf(sent) is { } path && SentMessage.IsPicture(path) ? path : null;
    }

    // The page names an entry of the shown conversation and a place in it; the path comes from the app's own transcript.
    private string? PathOf(SentPart part)
    {
        if (Hub is null || _transcript is not { } transcript || transcript.SessionId != part.SessionId
            || transcript.Entries.FirstOrDefault(e => e.Id == part.Entry) is not DeveloperMessage message)
        {
            return null;
        }

        var sent = SentMessage.Of(message.Text, []);
        if (part.Kind == SentPartKind.Attachment)
        {
            return sent.Attachments.ElementAtOrDefault(part.Index)?.Path;
        }

        // A marked file of the agent's own repository is written relative to where the agent works.
        return sent.Mentions.ElementAtOrDefault(part.Index)?.Path is not { } path ? null
            : Path.IsPathFullyQualified(path) ? path
            : ((IMessageBoxOwner)this).AgentFolder is { } folder ? Path.GetFullPath(path, folder)
            : null;
    }

    private void SendText(AgentMessage text)
    {
        _heldText = null;
        _textJustSent = true;
        _textTimer?.Change(TextInterval, Timeout.InfiniteTimeSpan);
        Post(new EntryMessage(EntryOf(text, Hub!.State)));
    }

    private void SendHeldText()
    {
        _textJustSent = false;
        if (_heldText is { } held)
        {
            SendText(held);
        }
    }

    // The timer fires on its own thread; the client and the page belong to the thread that created the client.
    protected void OnContext(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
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

/// <summary>
/// The message box of the shown conversation: <paramref name="Prefill"/> is the text it starts with (start-message),
/// <paramref name="Warning"/> shows above it (terminal-also-running), and <paramref name="Mode"/> is the permission mode button
/// at its bottom left (gui-design).
/// </summary>
internal sealed record BoxView(
    string Key,
    bool IsEnabled,
    string Placeholder,
    string ButtonText,
    string Hint,
    string Prefill = "",
    string? Warning = null,
    PermissionModeView? Mode = null)
{
    /// <summary>True while 停止 stands beside the button that sends.</summary>
    public bool CanStop { get; init; }
}
