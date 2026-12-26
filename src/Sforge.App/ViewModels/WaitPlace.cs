using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;

namespace Sforge.App.ViewModels;

/// <summary>
/// What waits at one address, as the detail page and an expanded row show it: the card, what the failed or stopped agent
/// left, and what was sent last. Its owner gives it every snapshot; what the developer has begun is in the hub.
/// </summary>
public sealed partial class WaitPlace : ObservableObject
{
    private readonly WaitDesk _desk;
    private readonly ForgeHub _hub;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;
    private readonly Action _refresh;
    private readonly Action<string> _tell;

    // The countdown in the line of the card; the card has its own.
    private readonly Countdowns? _lineCountdowns;

    // The limit's reset comes from a timer thread; the screen changes on the thread that made it.
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;

    private RepositoryHome _home;
    private string? _workspaceId;

    // Of a chat or a new task, which has no workspace.
    private Guid? _sessionId;

    // The reply box: it outlives the stop it was made for, so what is typed is never lost to a change.
    private PausedAgentViewModel? _reply;

    // Runs out when the shown usage limit resets.
    private ITimer? _limitReset;

    // The failure that Failure shows; the same one keeps its unfolded output over the hub's changes.
    private (Guid Session, int ExitCode, string? Output)? _failed;

    // The developer opened it and its first content is still to come: the cards already there do not arrive by themselves
    // (arrival-guard).
    private bool _isOpening;

    // The Open entries to answer on the card; null while there are none, or while a review stop is what waits.
    private OpenAnswersViewModel? _openAnswers;

    // How many review stops wait, and the manual cases as one where the card does not show them: what waits beside the
    // card's own items.
    private int _waitingElsewhere;

    // The manual cases as an item of the card; null on the detail page, whose 驗收 tab has them.
    private ManualChecksItem? _manual;

    // What was sent from the Open entries of the card, and when: the hub's receipts are those of prompts.
    private (ReceiptViewModel Receipt, DateTimeOffset At)? _openReceipt;

    private bool _isReplyTypedHere;

    /// <param name="refresh">Gives the snapshot again: a usage limit has reset.</param>
    /// <param name="tell">Says a send that failed after the developer went somewhere else.</param>
    internal WaitPlace(WaitDesk desk, Action refresh, Action<string> tell)
    {
        _desk = desk;
        _hub = desk.Hub;
        _localizer = desk.Localizer;
        _time = desk.Time;
        _refresh = refresh;
        _tell = tell;
        _home = RepositoryHome.Of(_hub);
        _lineCountdowns = desk.Questions is { } questions ? new Countdowns(questions, _hub, _time, _localizer) : null;
        WaitCard = new WaitCardViewModel(_localizer);
    }

    /// <summary>Leaves out of what waits, most urgent first, what the card must not show now; null shows the first.</summary>
    internal Func<IReadOnlyList<IWaitItem>, IReadOnlyList<IWaitItem>>? Choose { get; init; }

    /// <summary>Hears that the developer does something here that ends what waits, and that it did not work.</summary>
    internal Action<bool>? Acted { get; init; }

    /// <summary>
    /// The prompts that the app's session waits on, oldest first (card-place, card-scope, permission-in-workshop).
    /// </summary>
    public ObservableCollection<AgentCardViewModel> AgentCards { get; } = [];

    /// <summary>The questions that were cancelled with an answer begun, until 關閉 (cancelled-leaves).</summary>
    public ObservableCollection<CancelledQuestionsViewModel> CancelledCards { get; } = [];

    /// <summary>The card, which shows one of what waits (one-place-card).</summary>
    public WaitCardViewModel WaitCard { get; }

    /// <summary>The receipt of the session's last answered question, until its next prompt; null otherwise.</summary>
    [ObservableProperty]
    private ReceiptViewModel? _receipt;

    /// <summary>What the failed agent left behind (DetailFailure); null while the agent has not failed.</summary>
    [ObservableProperty]
    private FailureOutputViewModel? _failure;

    /// <summary>What the agent said when it stopped, with the reply box; null when nothing is about a stop.</summary>
    [ObservableProperty]
    private PausedAgentViewModel? _paused;

    /// <summary>The Open entries of the workspace, locked entries included (open-group-shared); null without any.</summary>
    [ObservableProperty]
    private DecisionGroupViewModel? _openGroup;

    /// <summary>The developer goes to a workspace: nothing that comes with its first content arrives by itself.</summary>
    internal void Open(RepositoryHome home, string? workspaceId, Guid? sessionId = null)
    {
        if (!IsAt(home, workspaceId) || _sessionId != sessionId)
        {
            // A reply that was typed on the page does not outlive the page's change to another workspace; one of a row does.
            if (_isReplyTypedHere && !IsRow && _workspaceId is not null)
            {
                _desk.KeepReply(Key, string.Empty);
            }

            Paused = _reply = null;
            _isReplyTypedHere = false;
            _openReceipt = null;
        }

        (_home, _workspaceId, _sessionId) = (home, workspaceId, sessionId);
        _isOpening = true;
    }

    /// <summary>Nothing is shown any more.</summary>
    internal void Close()
    {
        (_workspaceId, _sessionId) = (null, null);
        Clear();
    }

    /// <summary>Nothing is known of what waits there, for now.</summary>
    internal void Clear()
    {
        Failure = null;
        _failed = null;
        Paused = null;
        StopWaitingForReset();
        AgentCards.Clear();
        CancelledCards.Clear();
        _openAnswers = null;
        _manual = null;
        _waitingElsewhere = 0;
        WaitCard.Clear();
        Receipt = null;
        OpenGroup = null;
    }

    /// <param name="req">What was read of the workspace.</param>
    /// <param name="comments">The line comments of the 規格 tab that were not sent.</param>
    internal void Update(HubState state, WorkspaceInfo workspace, WorkspaceAttention attention, ReqView req, int comments)
    {
        OpenGroup = OpenGroupOf(state, workspace, attention, req.Open);
        ShowPaused(attention.Pause, attention.Rule);
        ShowFailure(state, attention.Rule is AttentionRule.Failed or AttentionRule.Paused ? WorkspaceSessions.Find(state, workspace.Id) : null);
        _openAnswers = OpenAnswersOf(state, workspace, attention, req, comments);
        _waitingElsewhere = attention.Stops.Count + (attention.ManualCases > 0 ? 1 : 0);
        ShowCards(state, workspace, req);
        _isOpening = false;
    }

    /// <summary>The same for a row of a list, which may have no workspace.</summary>
    /// <param name="manual">The manual cases, when they wait.</param>
    /// <param name="comments">As above; asked for only when it shows.</param>
    internal void Update(HubState state, WorkRow row, ManualChecksItem? manual, Func<int> comments)
    {
        var workspace = row.WorkspaceId is null ? null : state.Workspaces.FirstOrDefault(w => w.Id == row.WorkspaceId);
        var req = workspace is null ? null : state.Details.GetValueOrDefault(workspace.Id)?.Req;
        var attention = row.Attention;
        var rule = attention?.Rule
            ?? (row.Activity == SessionActivity.Failed ? AttentionRule.Failed
                : row.IsWaiting ? AttentionRule.Prompt
                : row.Activity == SessionActivity.Working ? AttentionRule.Working
                : row.Pause is not null ? AttentionRule.Paused
                : AttentionRule.Idle);
        ShowPaused(row.Pause, rule);
        ShowFailure(state, rule is AttentionRule.Failed or AttentionRule.Paused ? WaitDesk.SessionAt(state, _workspaceId, _sessionId) : null, showsStart: true);
        OpenGroup = workspace is null || attention is null || req is null ? null : OpenGroupOf(state, workspace, attention, req.Open);
        _openAnswers = OpenGroup is null ? null : OpenAnswersOf(state, workspace!, attention!, req!, comments());
        _manual = manual;
        _waitingElsewhere = attention?.Stops.Count ?? 0;
        ShowCards(state, workspace, req);
        _isOpening = false;
    }

    /// <summary>A text that was still written when the agent asked is the background of its question once it is complete.</summary>
    internal void UpdateBackgrounds(HubState state) => ShowWaiting(state, SyncQuestions(state));

    internal void ShowComments(int comments) => _openAnswers?.ShowComments(comments);

    /// <summary>It goes out of sight: a countdown that the pointer was on goes on (undo-on-leave).</summary>
    /// <remarks>Each one let go changes the hub, so this is not for a handler of its changes.</remarks>
    internal void Release()
    {
        _lineCountdowns?.Release();
        foreach (var card in AgentCards.OfType<QuestionItemViewModel>().ToList())
        {
            card.Release();
        }
    }

    /// <summary>不用處理 of the stop: what was typed for it goes too.</summary>
    internal void ForgetReply()
    {
        _reply = null;
        _desk.KeepReply(Key, string.Empty);
    }

    /// <summary>send-beside-terminal: the question before a message starts a second agent; null when none works there.</summary>
    internal string? OtherAgentQuestion() => _desk.OtherAgentQuestion(_home, _workspaceId);

    /// <summary>Sends to the workspace also when another one is shown meanwhile; a failure is told outside the page then.</summary>
    internal Func<string, Task<string?>> SenderTo(string id)
    {
        var home = _home;
        return async text =>
        {
            var error = await _desk.SendAsync(home, id, text).ConfigureAwait(true);
            if (error is not null && !IsAt(home, id))
            {
                _tell(error);
            }

            return error;
        };
    }

    // Where the row is that shows it.
    private WaitKey Key => new(_home.Repository, _workspaceId, _sessionId);

    // The replies to the agent of a row: a failure that comes after the row was collapsed is told on it.
    private Func<string, Task<string?>> ReplierTo()
    {
        var (home, id, session, key) = (_home, _workspaceId, _sessionId, Key);
        return async text =>
        {
            Acted?.Invoke(true);
            _desk.ShowError(key, null);
            var error = id is null ? await _desk.SendAsync(session!.Value, text).ConfigureAwait(true) : await _desk.SendAsync(home, id, text).ConfigureAwait(true);
            if (error is not null)
            {
                Acted?.Invoke(false);
                _desk.ShowError(key, _desk.ReasonAt(home, id));
            }

            return error;
        };
    }

    private bool IsAt(RepositoryHome home, string? id) =>
        string.Equals(_workspaceId, id, StringComparison.Ordinal) && RepositoryPaths.Same(home.Repository, _home.Repository);

    // The strip of the stopped agent. It also stays over a reply that is on its way or did not get there: a start that
    // fails makes the agent failed, and the reply would go with the strip.
    private void ShowPaused(AgentPause? stopped, AttentionRule rule)
    {
        StopWaitingForReset();
        if (stopped is not { } pause)
        {
            if (rule == AttentionRule.Working)
            {
                _reply?.ForgetError();
            }

            Paused = rule is AttentionRule.Failed or AttentionRule.Idle && _reply is { HoldsReply: true } ? _reply : null;
            return;
        }

        _reply ??= NewReply();
        _reply.ReplyText = _desk.ReplyAt(Key);
        _reply.Show(pause, IsRow);
        Paused = _reply;

        // limit-after-reset: the page turns over by itself. A timer takes no more than some weeks, so a longer wait goes in steps.
        if (pause.Limit?.ResetsAt - _time.GetUtcNow() is { } left && left > TimeSpan.Zero)
        {
            var due = left < TimeSpan.FromDays(30) ? left : TimeSpan.FromDays(30);
            _limitReset = _time.CreateTimer(_ => Post(_refresh), null, due, Timeout.InfiniteTimeSpan);
        }
    }

    // What was typed for the same agent on another screen is in the box, and stays for the next one.
    private PausedAgentViewModel NewReply()
    {
        var key = Key;
        var reply = new PausedAgentViewModel(_localizer, OtherAgentQuestion, IsRow ? ReplierTo() : SenderTo(_workspaceId!)) { ReplyText = _desk.ReplyAt(key) };
        reply.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PausedAgentViewModel.ReplyText))
            {
                _isReplyTypedHere |= reply.ReplyText != _desk.ReplyAt(key);
                _desk.KeepReply(key, reply.ReplyText);
            }
        };
        return reply;
    }

    private bool IsRow => Choose is not null;

    private void StopWaitingForReset()
    {
        _limitReset?.Dispose();
        _limitReset = null;
    }

    private void Post(Action action)
    {
        if (_context is null)
        {
            action();
        }
        else
        {
            _context.Post(_ => action(), null);
        }
    }

    // failure-places: below the banner of a failed agent. A restart that could not even start claude left no output of its
    // own, so what the agent left before stays; the error of the restart says what is new.
    private void ShowFailure(HubState state, AgentSessionInfo? session, bool showsStart = false)
    {
        (Guid, int, string?)? failed = null;
        if (session is { State: AgentSessionState.Failed })
        {
            failed = session.ExitCode is { } code && !ConversationText.IsStartFailure(code, session.StdErrTail)
                ? (session.SessionId, code, session.StdErrTail)
                : state.Transcripts.GetValueOrDefault(session.SessionId)?.Entries.OfType<SessionFailedEntry>()
                    .LastOrDefault(e => !ConversationText.IsStartFailure(e.ExitCode, e.StdErrTail)) is { } before
                    ? (session.SessionId, before.ExitCode, before.StdErrTail)
                    // A row has no banner that says why the start failed.
                    : showsStart ? (session.SessionId, session.ExitCode ?? -1, session.StdErrTail)
                    : null;
        }

        if (failed == _failed)
        {
            return;
        }

        _failed = failed;
        Failure = failed is var (_, exitCode, output) ? new FailureOutputViewModel(exitCode, output, _localizer, _desk.Clipboard) : null;
    }

    // The prompts that the app's session waits on, each kept while it waits so its reason box stays; then the receipt of
    // its last answered question. Beside them stay the cancelled ones, which wait for nothing (cancelled-leaves).
    private void ShowCards(HubState state, WorkspaceInfo? workspace, ReqView? req)
    {
        var session = _desk.Sessions is null ? null : WaitDesk.SessionAt(state, _workspaceId, _sessionId);
        var cancelled = _workspaceId is { } id ? CancelledQuestions.In(state, id) : state.CancelledQuestions.Where(c => c.Ask.SessionId == _sessionId);
        Collections.Sync(CancelledCards, [.. cancelled.Select(q =>
            CancelledCards.FirstOrDefault(c => c.RequestId == q.Ask.RequestId) ?? new CancelledQuestionsViewModel(q, _hub, _desk.Clipboard, _localizer, _time))]);
        if (session is null)
        {
            AgentCards.Clear();
            Receipt = null;
            ShowWaiting(state, []);
            return;
        }

        var baseBranch = req?.Frontmatter.GetValueOrDefault("base");
        var shown = AgentCards.ToDictionary(c => c.RequestId, StringComparer.Ordinal);
        List<AgentCardViewModel> cards = [];
        HashSet<object> changed = [];
        foreach (var pending in state.Permissions.Concat(state.Refused).Where(p => p.Ask.SessionId == session.SessionId).OrderBy(p => p.At))
        {
            var item = new PermissionItem(pending, _workspaceId);
            var card = shown.GetValueOrDefault(pending.Ask.RequestId) ?? (pending.Ask.Questions is null
                ? new PermissionItemViewModel(item, AnswererOf(pending.Ask.RequestId), _hub, _localizer, _time, DismissRefused)
                : new QuestionItemViewModel(item, _desk.Questions!, _hub, _localizer, _time, new MergeTarget(workspace?.Branch, baseBranch), _desk.Links));
            card.TimeText = WorkspacesViewModel.Ago(_localizer, _time, pending.At);
            if (card is PermissionItemViewModel { IsRefused: false } prompt && state.Refused.Contains(pending))
            {
                prompt.MarkRefused();

                // The second click of a double click on 允許 must not press 關閉, nor a card below that moved with the change.
                changed.Add(card);
            }

            (card as PermissionItemViewModel)?.Sync(state);
            cards.Add(card);
        }

        Collections.Sync(AgentCards, cards);
        changed.UnionWith(SyncQuestions(state));
        var answered = state.Receipts.FirstOrDefault(r => r.Ask.SessionId == session.SessionId);
        if (state.Permissions.Any(p => p.Ask.SessionId == session.SessionId) || answered?.At > _openReceipt?.At)
        {
            _openReceipt = null;
        }

        Receipt = _openReceipt is var (sent, _) ? sent
            : answered is null ? null
            : Receipt is { } same && same.RequestId == answered.Ask.RequestId ? same
            : ReceiptOf(answered, baseBranch);
        ShowWaiting(state, changed);
    }

    // What the developer picks, undoes or types changes no card's place, so it is no arrival, wherever it was done.
    private void ShowWaiting(HubState state, IReadOnlyCollection<object> changed)
    {
        List<IWaitItem> waiting = [];
        var ended = CancelledCards.Select(c => new AgentPromptEnd(c.RequestId, c, c.TitleText)).ToList();
        foreach (var card in AgentCards)
        {
            if (card is PermissionItemViewModel { IsRefused: true })
            {
                ended.Add(new AgentPromptEnd(card.RequestId, card, card.KindText));
            }
            else
            {
                waiting.Add(card);
            }
        }

        if (_openAnswers is { } open)
        {
            waiting.Add(open);
        }

        if (_manual is { } manual)
        {
            waiting.Add(manual);
        }

        WaitCard.Update(Choose?.Invoke(waiting) ?? waiting, ended, _waitingElsewhere, changed, _isOpening);
        WaitCard.Countdown = WaitCard.Item is QuestionItemViewModel question ? _lineCountdowns?.Of(state, question.RequestId, "DetailBannerCountdown") : null;
        WaitCard.Sent = WaitCard.Item is null || Receipt is not { } receipt ? null
            : receipt.ByApp ? new SentLine(receipt.RequestId, receipt.TitleText)
            : new SentLine(receipt.RequestId, _localizer.Format("waitCard.sent", string.Join(_localizer.Get("ask.headerSep"), receipt.Lines)));
    }

    // card-scope: the Open entries that can be answered now, when a session can take the answers. A review stop, whose
    // banner goes to its tab, or a question of the agent comes before them, unless the card shows already
    // (card-never-replaced); a failed agent needs its own banner. What was just
    // sent waits for nothing, and the banner sends again what the agent did not take.
    private OpenAnswersViewModel? OpenAnswersOf(HubState state, WorkspaceInfo workspace, WorkspaceAttention attention, ReqView req, int comments)
    {
        var canCome = attention is { UnlockedOpen: > 0, Rule: AttentionRule.Open or AttentionRule.Prompt };
        if (OpenGroup is not { IsAnswerable: true } group || attention.Rule == AttentionRule.Failed || (!canCome && WaitCard.Item is not OpenAnswersViewModel))
        {
            return null;
        }

        var sent = group.Cards.Where(c => c.IsSent).Select(c => c.Slug).ToHashSet(StringComparer.Ordinal);
        List<OpenView> open = [.. WorkspaceAttention.ToAnswer(state, workspace.Id, req).Where(o => !sent.Contains(o.Name))];
        if (open.All(o => attention.NotTaken.Contains(o.Name, StringComparer.Ordinal)))
        {
            return null;
        }

        var shown = _openAnswers is { } same && IsOfThis(same.Group, workspace) ? same : NewOpenAnswers(workspace.Id);
        shown.Update(state, workspace, open, attention, comments);
        return shown;
    }

    private OpenAnswersViewModel NewOpenAnswers(string id)
    {
        var home = _home;
        var group = new DecisionGroupViewModel(id, _hub, _desk.Folders, _localizer, _time, "DetailOpenCard");
        var key = Key;
        return new OpenAnswersViewModel(group, _localizer, _time, DeliverAsync, OtherAgentQuestion, (answers, texts) =>
        {
            Acted?.Invoke(true);
            var at = _time.GetUtcNow();
            if (IsAt(home, id))
            {
                _openReceipt = (new ReceiptViewModel(
                    OpenAnswersViewModel.ReceiptId, _localizer.Get("detailCard.answered"), [.. group.Cards.Where(c => texts.ContainsKey(c.Slug)).Select(c => _localizer.Format("detailCard.answerLine", c.AccessibleName, texts[c.Slug]))], null, false), at);
            }

            _hub.Apply(new DraftSent(id, answers, at) { Repository = home.Repository, Texts = texts });
        });

        async Task<string?> DeliverAsync(string text)
        {
            var reason = await _desk.DeliverAsync(home, id, text).ConfigureAwait(true);
            if (IsRow)
            {
                _desk.ShowError(key, reason);
            }

            return reason;
        }
    }

    // The same group stays while the same workspace is shown, so its cards keep their controls.
    private DecisionGroupViewModel? OpenGroupOf(HubState state, WorkspaceInfo workspace, WorkspaceAttention attention, IReadOnlyList<OpenView> open)
    {
        if (open.Count == 0)
        {
            return null;
        }

        var group = OpenGroup is { } shown && IsOfThis(shown, workspace)
            ? shown
            : new DecisionGroupViewModel(workspace.Id, _hub, _desk.Folders, _localizer, _time);
        group.Update(state, workspace, open, attention);
        return group;
    }

    private bool IsOfThis(DecisionGroupViewModel group, WorkspaceInfo workspace) =>
        string.Equals(group.WorkspaceId, workspace.Id, StringComparison.Ordinal) && RepositoryPaths.Same(group.Home?.Repository, _home.Repository);

    // By the address of the card, whichever repository is the current one by then (action-address decision).
    private Action<PermissionAnswer> AnswererOf(string requestId)
    {
        var (home, id, session) = (_home, _workspaceId, _sessionId);
        return answer =>
        {
            Acted?.Invoke(true);
            if (_desk.Answer(home, id, session, requestId, answer) is { } error)
            {
                Acted?.Invoke(false);
                if (IsRow && AgentCards.FirstOrDefault(c => c.RequestId == requestId) is PermissionItemViewModel { IsRefused: false } card)
                {
                    card.HintText = _localizer.Format("inbox.send.error", error);
                }
            }
        };
    }

    // The cards whose options moved with it, though the developer did nothing.
    private List<QuestionItemViewModel> SyncQuestions(HubState state) =>
        [.. AgentCards.OfType<QuestionItemViewModel>().ToList().Where(card => card.Sync(state))];

    // 關閉: the prompt leaves every screen and the chat panel (refused-in-hub).
    private void DismissRefused(string requestId) => _hub.Apply(new RefusedPermissionDismissed(requestId, _time.GetUtcNow()));

    // 你回答了, or app 已替你回答 <header> 卡 with when it saw the merge (receipt decision); one "header → answer" per question.
    private ReceiptViewModel ReceiptOf(AnsweredQuestions answered, string? baseBranch)
    {
        var questions = answered.Ask.Questions ?? [];
        var answers = answered.Answer.Answers ?? new Dictionary<string, string>();
        var lines = questions
            .Where(q => answers.ContainsKey(q.Question))
            .Select(q => _localizer.Format("detailCard.answerLine", q.Header, answers[q.Question]))
            .ToList();
        if (!answered.Answer.ByApp)
        {
            return new ReceiptViewModel(answered.Ask.RequestId, _localizer.Get("detailCard.answered"), lines, null, false);
        }

        var card = PrCard.Read(questions);
        var title = _localizer.Format("detailCard.answeredByApp", questions.Count > 0 ? questions[0].Header : string.Empty);
        var merged = card?.Name is { } name
            ? _localizer.Format(
                "detailCard.merged",
                WorkspacesViewModel.Local(_time, answered.At).ToString("HH:mm", CultureInfo.InvariantCulture),
                name,
                baseBranch ?? string.Empty)
            : null;
        return new ReceiptViewModel(answered.Ask.RequestId, title, lines, merged, true);
    }
}
