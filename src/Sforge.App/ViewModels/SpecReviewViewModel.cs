using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Review;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The line comments of the 規格 tab (feature F, mockup spec-review-v1 layout A): the commentable lines with their
/// threads and change marks, and the review bar (drafts, 只看變更, 送出 review). Kept in the worktree's review.json.
/// </summary>
public sealed partial class SpecReviewViewModel : ObservableObject
{
    // The quoted line text of a sent comment is cut here, so a long Decision does not fill the message.
    private const int QuoteLength = 60;

    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> NoReplies =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

    private readonly ForgeHub _hub;
    private readonly IReviewStore? _store;
    private readonly IConversations? _conversations;
    private readonly INotificationService? _notifications;
    private readonly IChatPanel? _chat;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;
    private readonly IReviewStopStore? _stops;

    // The shown workspace and its repository: an id alone may name a workspace in each repository of a group.
    private RepositoryHome _home;
    private string? _workspaceId;
    private string? _worktree;
    private ReqView? _req;
    private WorkspaceDetail? _loadedFrom;
    private DecisionGroupViewModel? _group;
    private ReviewFile _review = ReviewFile.Empty;
    private IReadOnlyDictionary<string, IReadOnlyList<string>> _replies = NoReplies;

    // The spec stop shown in the stop row and the developer's answer to it (review-files); null without one.
    private ReviewStop? _stop;
    private ReviewStopAnswer? _stopAnswer;

    // The worktrees whose review or approval is on its way; the page may show another one until it has arrived.
    private readonly HashSet<string> _sending = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _approving = new(StringComparer.OrdinalIgnoreCase);

    // The low-confidence items in spec order: the anchor to scroll to and the name the approve names; LowConfidenceNext
    // goes to _lowAt next. _lowCases holds the cases among them, whose every line 只看要確認 shows.
    private List<(string Anchor, string Name)> _low = [];
    private HashSet<string> _lowCases = new(StringComparer.Ordinal);
    private int _lowAt;

    // The view models stay by key across rebuilds, so an open comment box or edit keeps its text and focus.
    private Dictionary<string, SpecLineViewModel> _lines = new(StringComparer.Ordinal);
    private Dictionary<string, CommentThreadViewModel> _threads = new(StringComparer.Ordinal);
    private Dictionary<string, CommentViewModel> _comments = new(StringComparer.Ordinal);
    private Dictionary<string, SpecCaseViewModel> _cases = new(StringComparer.Ordinal);

    public SpecReviewViewModel(
        ForgeHub hub,
        IReviewStore? store,
        IConversations? conversations,
        INotificationService? notifications,
        IChatPanel? chat,
        Localizer localizer,
        TimeProvider time,
        IReviewStopStore? stops = null)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(time);
        _hub = hub;
        _home = RepositoryHome.Of(hub);
        _store = store;
        _conversations = conversations;
        _notifications = notifications;
        _chat = chat;
        _localizer = localizer;
        _time = time;
        _stops = stops;
        Texts = new SpecReviewTexts(localizer);
        _changesOnlyText = Texts.ChangesOnly;
        _confirmText = OtherAgentTexts.Question(localizer, OtherAgent.Terminal);
    }

    /// <summary>The fixed labels of the review UI.</summary>
    public SpecReviewTexts Texts { get; }

    /// <summary>Every line in spec order, removed (ghost) lines included; <see cref="SpecLineViewModel.IsShown"/> filters them.</summary>
    public ObservableCollection<SpecLineViewModel> Lines { get; } = [];

    /// <summary>The Goal line; null before the details are read.</summary>
    [ObservableProperty]
    private SpecLineViewModel? _goalLine;

    /// <summary>The Decision lines in order, removed ones included.</summary>
    public ObservableCollection<SpecLineViewModel> DecisionLines { get; } = [];

    /// <summary>The acceptance cases with their Given and step lines, removed cases included.</summary>
    public ObservableCollection<SpecCaseViewModel> Cases { get; } = [];

    /// <summary>Unresolved threads whose line is gone since an earlier submit (過時的留言 at the bottom).</summary>
    public ObservableCollection<CommentThreadViewModel> OutdatedThreads { get; } = [];

    /// <summary>The section chips of the review bar: Goal, 待決定, Decisions, Acceptance.</summary>
    [ObservableProperty]
    private IReadOnlyList<SectionChipViewModel> _sections = [];

    /// <summary>Draft comments, follow-ups included.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    private int _draftCount;

    /// <summary>Picked Open answers that differ from the ones last sent.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand))]
    private int _answerCount;

    /// <summary>True when the workspace has an agent session the review can go to.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand), nameof(RetryCommand))]
    private bool _hasSession;

    /// <summary>只看變更: hides the lines without a change and without a new reply.</summary>
    [ObservableProperty]
    private bool _changesOnly;

    /// <summary>Lines added, changed or removed since the last submit.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    private int _changeCount;

    /// <summary>True once something changed since the last submit: 只看變更 can be turned on.</summary>
    public bool HasChanges => ChangeCount > 0;

    /// <summary>Lines 只看變更 hides now; 0 when it is off.</summary>
    [ObservableProperty]
    private int _hiddenCount;

    /// <summary>"Goal 沒變更，已隱藏" in place of the Goal (HiddenCount-Goal); null when the Goal shows.</summary>
    [ObservableProperty]
    private string? _hiddenGoalText;

    /// <summary>"另有 N 個沒變更，已隱藏" under the Decisions; null when none is hidden.</summary>
    [ObservableProperty]
    private string? _hiddenDecisionsText;

    /// <summary>
    /// Under the Acceptance: the hidden cases and the hidden lines of the shown cases ("另有 N 個 case 沒變更，已隱藏");
    /// null when nothing of the Acceptance is hidden.
    /// </summary>
    [ObservableProperty]
    private string? _hiddenAcceptanceText;

    /// <summary>只看變更, with the change count once there is one.</summary>
    [ObservableProperty]
    private string _changesOnlyText;

    /// <summary>The toggle's tooltip: what it shows, or that nothing changed.</summary>
    [ObservableProperty]
    private string? _changesOnlyTip;

    [ObservableProperty]
    private bool _isSubmitPanelOpen;

    /// <summary>The optional overall comment of the submit panel.</summary>
    [ObservableProperty]
    private string _overallComment = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SubmitCommand), nameof(ConfirmSubmitCommand), nameof(RetryCommand))]
    private bool _isSending;

    /// <summary>True while the confirmation beside another agent waits (the inbox's send-beside-terminal rule).</summary>
    [ObservableProperty]
    private bool _isConfirming;

    /// <summary>The confirmation's question, which names whose agent works there already.</summary>
    [ObservableProperty]
    private string _confirmText;

    /// <summary>Set when the last submit did not reach the agent; the drafts stay.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand))]
    private string? _errorText;

    /// <summary>The review bar's status (ReviewStatus): 送出中…, 已送出 · 等 agent 回覆, agent 已回覆, or the hint.</summary>
    [ObservableProperty]
    private string? _statusText;

    /// <summary>"n 則留言 · m 個回答" (ReviewDraftCount); empty when nothing waits.</summary>
    [ObservableProperty]
    private string _draftCountText = string.Empty;

    /// <summary>"n 草稿" on the 規格 tab label (SpecTabDraftCount); null when nothing waits.</summary>
    [ObservableProperty]
    private string? _tabCountText;

    /// <summary>The tab label count's accessible name: both counts, as <see cref="DraftCountText"/>.</summary>
    [ObservableProperty]
    private string? _tabCountName;

    /// <summary>The submit button's tooltip: the shortcut, or why it is disabled and what to press instead.</summary>
    [ObservableProperty]
    private string? _submitTip;

    /// <summary>What the submit panel will send, one line each.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _panelLines = [];

    /// <summary>The no-session line (ReviewNoSession): shown when a workspace is open without an agent session.</summary>
    [ObservableProperty]
    private bool _showsNoSession;

    /// <summary>True while the 待決定 section shows (not under 只看變更).</summary>
    public bool ShowsOpen => !ChangesOnly;

    // ---------- the review stop (spec-review-stop, spec-review-signal; mockup spec-review-v3) ----------

    /// <summary>
    /// The view scrolls to the element of this AutomationId and flashes it: a line anchor (Decision-&lt;name&gt;, a case
    /// line), a thread (Thread-c&lt;n&gt;), or an Open card (InboxCard-&lt;workspace&gt;-&lt;slug&gt;).
    /// </summary>
    public event EventHandler<string>? ScrollRequested;

    // The comment whose thread the developer asked to see, until a view scrolled to it.
    private string? _pendingThread;

    /// <summary>
    /// The thread a view still has to scroll to (Thread-c&lt;n&gt;), for a view created after <see cref="ScrollRequested"/>
    /// was raised, as from the inbox; null when there is none or the req is not read yet.
    /// </summary>
    public string? PendingScroll => _req is not null && _pendingThread is { } id ? "Thread-" + id : null;

    /// <summary>The view scrolled, or the developer left: <see cref="PendingScroll"/> is over.</summary>
    internal void ClearPendingScroll() => _pendingThread = null;

    /// <summary>True while review-stop.json has a spec stop for this workspace (SpecReviewStop); false without one.</summary>
    [ObservableProperty]
    private bool _showsStop;

    /// <summary>True for a spec-mid stop, false for a spec-final one.</summary>
    [ObservableProperty]
    private bool _isMidStop;

    /// <summary>The round of the shown spec stop.</summary>
    [ObservableProperty]
    private int _stopRound;

    /// <summary>Line 1 of the stop row (SpecReviewPrompt).</summary>
    [ObservableProperty]
    private string? _stopPromptText;

    /// <summary>
    /// Line 2 of the stop row: what to do while the stop waits, what the agent does next once it is answered; null when
    /// there is nothing to say (an approved spec-mid stop).
    /// </summary>
    [ObservableProperty]
    private string? _stopDetailText;

    /// <summary>SpecApprove: 規格 OK，開始 at a spec-final stop, 這幾項 OK，繼續 at a spec-mid stop.</summary>
    [ObservableProperty]
    private string _approveText = string.Empty;

    /// <summary>Why SpecApprove is disabled (SpecApproveBlocked), one reason at a time; null when it is not blocked.</summary>
    [ObservableProperty]
    private string? _approveBlockedText;

    /// <summary>True when <see cref="ApproveBlockedText"/> is the 還有 N 項待決定 link (SpecApproveBlockedLink).</summary>
    [ObservableProperty]
    private bool _isApproveBlockedLink;

    /// <summary>SpecApproveState after an approve (你已核可規格 · HH:mm) or a submitted review (已送出 review（第 N 輪）· 等 agent 回覆).</summary>
    [ObservableProperty]
    private string? _approveStateText;

    /// <summary>True once the developer approved the shown stop (green).</summary>
    [ObservableProperty]
    private bool _isApproved;

    /// <summary>True once a review went out for the shown stop's round (gray), until the lead writes the next round.</summary>
    [ObservableProperty]
    private bool _isReviewed;

    /// <summary>True when 送出 review (ReviewSubmit) is the primary button: drafts or answers wait at a stop, or every thread is
    /// resolved after an answered one.</summary>
    [ObservableProperty]
    private bool _isSubmitPrimary;

    /// <summary>The Decisions and cases marked review: needed (LowConfidenceNext shows the count).</summary>
    [ObservableProperty]
    private int _lowConfidenceCount;

    /// <summary>只看要確認 (LowConfidenceOnlyToggle): only the low-confidence items show; on by default at a spec-mid stop.</summary>
    [ObservableProperty]
    private bool _lowConfidenceOnly;

    /// <summary>"只看要確認（N）", the toggle's text.</summary>
    [ObservableProperty]
    private string _lowConfidenceOnlyText = string.Empty;

    /// <summary>"要確認 N", the review bar's chip (SectionNav-LowConfidence) that goes to the next item to check.</summary>
    [ObservableProperty]
    private string _lowConfidenceNavText = string.Empty;

    /// <summary>The developer answered the shown stop (approved or reviewed): the page reads the answers again.</summary>
    internal event EventHandler? StopAnswered;

    /// <summary>SpecApprove: records approved in review-stop-answers.json and tells the agent.</summary>
    [RelayCommand(CanExecute = nameof(CanApprove))]
    private async Task ApproveAsync()
    {
        if (_stop is not { } stop || _workspaceId is not { } id || _worktree is not { } worktree)
        {
            return;
        }

        // approve-scope: one click checks every item; at a spec-mid stop the message names them.
        var text = stop.Kind == ReviewStopKind.SpecMid
            ? _localizer.Format("specStop.approve.midMessage", string.Join(_localizer.Get("ask.headerSep"), _low.Select(l => l.Name)))
            : _localizer.Get("specStop.approve.final");
        var home = _home;
        var resolved = _review.Comments.Where(c => c is { ReplyTo: null, Resolved: true, ResolvedTold: false }).Select(c => c.Id).ToList();
        _approving.Add(worktree);
        UpdateBar();
        bool isSent;
        try
        {
            isSent = _conversations is not null && await _conversations.SendAsync(home.Repository, id, text).ConfigureAwait(true);
        }
        finally
        {
            _approving.Remove(worktree);
        }

        // The answer is recorded only once the agent has the message, so the two never disagree.
        if (!isSent)
        {
            _notifications?.Show(_localizer.Format("inbox.send.error", DecisionGroupViewModel.FailureReason(home, id, _localizer)));
            UpdateBar();
            return;
        }

        // An approve settles the resolved threads too (resolved-told).
        if (resolved.Count > 0)
        {
            if (IsShown(id, worktree))
            {
                Change(WithTold(_review, resolved));
            }
            else if (_store is not null)
            {
                _store.Save(worktree, WithTold(_store.Load(worktree), resolved));
            }
        }

        Record(worktree, stop, ReviewStopAnswerState.Approved);
        DecisionGroupViewModel.ShowSent(_notifications, _localizer, _localizer.Get("specStop.approved.toast"), home, () => _chat?.Show(id, ChatFocus.End));
    }

    private bool CanApprove() =>
        _stop is not null && _stopAnswer is null && ApproveBlockedText is null && !IsSending && !_approving.Contains(_worktree ?? string.Empty);

    /// <summary>SpecApproveBlockedLink: scrolls to the first unanswered Open card (its thread's card when it has one).</summary>
    [RelayCommand]
    private void GoToBlocking()
    {
        var cards = _group?.Cards ?? [];
        if ((cards.FirstOrDefault(c => !c.IsAnswered && !c.IsLocked) ?? cards.FirstOrDefault(c => !c.IsAnswered)) is not { } card)
        {
            return;
        }

        RequestScroll(card.CommentId is { } comment && _threads.ContainsKey(comment) ? "ThreadDecision-" + card.Slug : "InboxCard-" + card.Key);
    }

    /// <summary>LowConfidenceNext: scrolls to the next low-confidence item, in spec order.</summary>
    [RelayCommand]
    private void NextLowConfidence()
    {
        if (_low.Count == 0)
        {
            return;
        }

        var at = _lowAt % _low.Count;
        _lowAt = at + 1;
        RequestScroll(_low[at].Anchor);
    }

    internal void RequestScroll(string automationId) => ScrollRequested?.Invoke(this, automationId);

    /// <summary>到規格 of the stop's banner: the first item to check, when there is one.</summary>
    internal void GoToStop()
    {
        _lowAt = 0;
        NextLowConfidence();
    }

    /// <summary>
    /// The thread of <paramref name="commentId"/> (Thread-c&lt;n&gt;), shown first when a filter hides its line; once the
    /// req is read when it is not yet.
    /// </summary>
    internal void ScrollToThread(string commentId)
    {
        _pendingThread = commentId;
        RequestPendingScroll();
    }

    private void RequestPendingScroll()
    {
        if (PendingScroll is not { } target)
        {
            return;
        }

        if (_threads.GetValueOrDefault(_pendingThread!) is not { } thread)
        {
            ClearPendingScroll();
            return;
        }

        if (_lines.GetValueOrDefault(thread.Anchor) is { IsShown: false })
        {
            ChangesOnly = false;
            LowConfidenceOnly = false;
        }

        RequestScroll(target);
    }

    partial void OnLowConfidenceOnlyChanged(bool value) => Filter();

    // Appends the developer's answer to the shown stop; the page reads the answers again for its banner and badges.
    private void Record(string worktree, ReviewStop stop, ReviewStopAnswerState state)
    {
        var answer = new ReviewStopAnswer(stop.Id, state, null, stop.Round, _time.GetUtcNow());
        _stops?.AppendAnswer(worktree, answer, _notifications, _localizer);
        if (ReferenceEquals(_stop, stop))
        {
            _stopAnswer = answer;
            SetStop();
            Rebuild();
        }

        StopAnswered?.Invoke(this, EventArgs.Empty);
    }

    // The parts of the stop row that follow from the stop and its answer alone.
    private void SetStop()
    {
        var stop = _stop;
        ShowsStop = stop is not null;
        IsMidStop = stop?.Kind == ReviewStopKind.SpecMid;
        StopRound = stop?.Round ?? 0;
        IsApproved = _stopAnswer?.State == ReviewStopAnswerState.Approved;
        IsReviewed = _stopAnswer?.State == ReviewStopAnswerState.Reviewed;
        ApproveText = stop is null ? string.Empty : _localizer.Get(IsMidStop ? "specStop.approve.mid" : "specStop.approve.final");
        StopDetailText = stop is null ? null : StopDetail();
        ApproveStateText = IsApproved
            ? _localizer.Format("specStop.approved", TimeZoneInfo.ConvertTime(_stopAnswer!.At, _time.LocalTimeZone).ToString("HH:mm", CultureInfo.InvariantCulture))
            : IsReviewed ? _localizer.Format("specStop.reviewed", StopRound)
            : null;
    }

    // The spec gate follows an approved spec-final stop only; after a spec-mid stop the discussion just goes on.
    private string? StopDetail() =>
        IsReviewed ? _localizer.Get("specStop.reviewed.detail")
        : IsApproved ? (IsMidStop ? null : _localizer.Get("specStop.approved.detail"))
        : _localizer.Get(IsMidStop ? "specStop.mid.detail" : "specStop.final.detail");

    // The parts of the stop row that follow from the drafts, the Open cards and the session: one reason at a time.
    private void UpdateStopBar()
    {
        StopPromptText = _stop is null ? null
            : IsMidStop ? _localizer.Format("specStop.mid.prompt", _low.Count)
            : _localizer.Format("specStop.final.prompt", StopRound);

        var cards = _group?.Cards ?? [];
        var unanswered = cards.Count(c => !c.IsAnswered);
        string? blocked = null;
        var isLink = false;
        if (_stop is null || _stopAnswer is not null)
        {
            blocked = null;
        }
        else if (DraftCount > 0)
        {
            blocked = _localizer.Format("specStop.blocked.drafts", DraftCount);
        }
        else if (AnswerCount > 0)
        {
            blocked = _localizer.Format("specStop.blocked.answers", AnswerCount);
        }
        else if (!IsMidStop && unanswered > 0)
        {
            blocked = _localizer.Format("specStop.blocked.open", unanswered);
            isLink = true;
        }
        else if (!IsMidStop && cards.Count > 0)
        {
            // Answered and sent: the stop waits until the agent moves them into Decisions.
            blocked = _localizer.Get("specStop.blocked.sentAnswers");
        }
        else if (!HasSession)
        {
            blocked = _localizer.Get("specStop.blocked.noSession");
        }

        ApproveBlockedText = blocked;
        IsApproveBlockedLink = isLink;
        IsSubmitPrimary = _stop is not null && HasSession && (IsStopWaiting ? DraftCount + AnswerCount > 0 : ResolvedToTell().Count > 0);
        ApproveCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The name of the line of <paramref name="anchor"/>: a Decision's slug, a case's id, or the anchor itself.</summary>
    internal static string LineName(string anchor) =>
        anchor.StartsWith("Decision-", StringComparison.Ordinal) ? anchor["Decision-".Length..]
        : SpecLineViewModel.CaseOf(anchor) ?? anchor;

    /// <summary>"來自（規格）留言 c&lt;n&gt; · &lt;line&gt;" of an Open card from a comment; without the comment's line, its id only.</summary>
    internal static string SourceText(Localizer localizer, string key, string commentId, string? anchor) =>
        anchor is null
            ? localizer.Format(key, commentId, string.Empty).TrimEnd(' ', '·')
            : localizer.Format(key, commentId, LineName(anchor));

    /// <summary>The line of <paramref name="anchor"/>; throws when there is none.</summary>
    public SpecLineViewModel Line(string anchor) => Lines.Single(l => l.Anchor == anchor);

    /// <summary>
    /// Takes the workspace, its req and the shared Open group from a new snapshot. The review file and the agent's
    /// replies are read again when another workspace opens or its details were read again.
    /// </summary>
    internal void Update(
        HubState state,
        WorkspaceInfo workspace,
        WorkspaceDetail detail,
        ReqView req,
        DecisionGroupViewModel? group,
        ReviewStop? stop = null,
        ReviewStopAnswer? stopAnswer = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(workspace);
        var another = !IsShown(workspace.Id, workspace.Path);
        if (another)
        {
            ChangesOnly = false;
            LowConfidenceOnly = false;
            IsSubmitPanelOpen = IsConfirming = false;
            ErrorText = null;
            OverallComment = string.Empty;
            IsSending = _sending.Contains(workspace.Path);

            // Both specs have a Goal line: a comment being written stays with its own.
            _lines = [];
            _threads = [];
            _comments = [];
            _cases = [];
        }

        _home = new RepositoryHome(_hub, state.RepositoryPath);
        _workspaceId = workspace.Id;
        _worktree = workspace.Path;
        _req = req;
        _group = group;
        if (another || !ReferenceEquals(_loadedFrom, detail))
        {
            _loadedFrom = detail;
            _review = _store?.Load(workspace.Path) ?? (another ? ReviewFile.Empty : _review);
            _replies = _store?.ReadReplies(workspace.Path) ?? NoReplies;
        }

        // A new stop or round starts over: a spec-mid stop asks about its items only, so they show alone at first.
        var isNewStop = stop is not null && (_stop is null || _stop.Id != stop.Id || _stop.Round != stop.Round);
        _stop = stop;
        _stopAnswer = stopAnswer;
        SetStop();
        HasSession = WorkspaceSessions.Find(state, workspace.Id) is not null;
        AnswerCount = group?.UnsentCount ?? 0;
        if (isNewStop)
        {
            _lowAt = 0;
            LowConfidenceOnly = stop!.Kind == ReviewStopKind.SpecMid && stopAnswer is null;
        }

        Rebuild();
        RequestPendingScroll();
    }

    private bool IsShown(string id, string worktree) =>
        string.Equals(_workspaceId, id, StringComparison.Ordinal) && RepositoryPaths.Same(_worktree, worktree);

    /// <summary>Nothing to show: the workspace is gone or its details are not read.</summary>
    internal void Clear()
    {
        _workspaceId = _worktree = null;
        _req = null;
        _loadedFrom = null;
        _group = null;
        _review = ReviewFile.Empty;
        _replies = NoReplies;
        _stop = null;
        _stopAnswer = null;
        SetStop();
        HasSession = false;
        AnswerCount = 0;
        IsSubmitPanelOpen = IsConfirming = false;
        ErrorText = null;
        Rebuild();
    }

    partial void OnChangesOnlyChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowsOpen));
        Filter();
    }

    // ---------- the review bar ----------

    /// <summary>Opens the submit panel; enabled with a session, something to send, and no send running.</summary>
    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private void Submit() => IsSubmitPanelOpen = true;

    private bool CanSubmit() => HasSession && !IsSending && (DraftCount > 0 || AnswerCount > 0 || (!IsStopWaiting && ResolvedToTell().Count > 0));

    private bool IsStopWaiting => _stop is not null && _stopAnswer is null;

    // when-all-resolved: the resolved threads the agent does not know of, once every thread is resolved and no draft or
    // answer waits; empty otherwise. At a waiting stop the approve tells them, without one the review does.
    private IReadOnlyList<string> ResolvedToTell()
    {
        var roots = _review.Comments.Where(c => c.ReplyTo is null).ToList();
        return DraftCount + AnswerCount == 0 && roots.All(c => c.Resolved) ? [.. roots.Where(c => !c.ResolvedTold).Select(c => c.Id)] : [];
    }

    // A thread opened again while the message was on its way is not told.
    private static ReviewFile WithTold(ReviewFile review, IReadOnlyList<string> ids) =>
        review with { Comments = [.. review.Comments.Select(c => c.Resolved && ids.Contains(c.Id) ? c with { ResolvedTold = true } : c)] };

    // send-beside-terminal: beside another agent the developer confirms first, as the inbox does.
    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task ConfirmSubmitAsync()
    {
        if (_workspaceId is { } id && _home.OtherAgentActiveIn(id) is not OtherAgent.None and var other)
        {
            ConfirmText = OtherAgentTexts.Question(_localizer, other);
            IsConfirming = true;
            return;
        }

        await DeliverAsync().ConfigureAwait(true);
    }

    private bool CanSend() => !IsSending;

    [RelayCommand]
    private void CancelSubmit() => IsSubmitPanelOpen = false;

    /// <summary>仍要送出 beside another agent.</summary>
    [RelayCommand]
    private async Task ConfirmSendAsync()
    {
        IsConfirming = false;
        await DeliverAsync().ConfigureAwait(true);
    }

    [RelayCommand]
    private void CancelConfirm() => IsConfirming = false;

    [RelayCommand(CanExecute = nameof(CanRetry))]
    private async Task RetryAsync() => await DeliverAsync().ConfigureAwait(true);

    private bool CanRetry() => ErrorText is not null && HasSession && !IsSending;

    /// <summary>啟動 lead: the chat panel of the workspace, where a session starts.</summary>
    [RelayCommand]
    private void StartSession()
    {
        if (_workspaceId is { } id)
        {
            _chat?.ShowToStart(id);
        }
    }

    // One message with every draft, the Open answers, the overall comment and where to reply, or with the resolved
    // threads when nothing else waits; on success the drafts are sent, the resolved threads are told, a round is
    // recorded and the spec now is the base of the next changes view.
    private async Task DeliverAsync()
    {
        if (_workspaceId is not { } id || _worktree is not { } worktree || _req is not { } req)
        {
            return;
        }

        var home = _home;
        var round = _review.Rounds.Count + 1;
        var drafts = _review.Comments.Where(c => c.State == CommentState.Draft).ToList();
        var answers = AnswerCount > 0 ? _group?.Answered() : null;
        var overall = string.IsNullOrWhiteSpace(OverallComment) ? null : OverallComment.Trim();
        var waiting = _stopAnswer is null ? _stop : null;
        var resolved = waiting is null ? ResolvedToTell() : [];

        ErrorText = null;
        IsSubmitPanelOpen = false;

        // The panel or the retry outlived what it was for, such as a stop that arrived since: the bar says what is next.
        if (drafts.Count == 0 && answers is null && resolved.Count == 0)
        {
            return;
        }

        var text = Message(id, round, drafts, answers is null ? [] : _group!.AnswerLines(), resolved, overall);
        _sending.Add(worktree);
        IsSending = true;
        UpdateBar();
        bool isSent;
        try
        {
            isSent = _conversations is not null && await _conversations.SendAsync(home.Repository, id, text).ConfigureAwait(true);
        }
        finally
        {
            _sending.Remove(worktree);
            IsSending = _worktree is { } shown && _sending.Contains(shown);
        }

        // The page may show another workspace by now, of another repository even one with the same id.
        var same = IsShown(id, worktree);

        if (!isSent)
        {
            var error = _localizer.Format("review.error", DecisionGroupViewModel.FailureReason(home, id, _localizer));
            if (same)
            {
                ErrorText = error;
                UpdateBar();
            }
            else
            {
                _notifications?.Show(error);
            }

            return;
        }

        // The review of a workspace that is not shown any more is changed on disk.
        var current = WithTold(same ? _review : _store?.Load(worktree) ?? ReviewFile.Empty, resolved);
        var sentIds = drafts.Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
        var now = _time.GetUtcNow();
        var updated = current with
        {
            Comments = [.. current.Comments.Select(c => c.State == CommentState.Draft && sentIds.Contains(c.Id) ? c with { State = CommentState.Sent, Round = round } : c)],
            Rounds = [.. current.Rounds, new ReviewRound(round, now, overall)],
            Snapshot = SpecLines.From(req),
        };
        _store?.Save(worktree, updated);
        if (same)
        {
            _review = updated;
            OverallComment = string.Empty;

            // The marks of this round are cleared, so there is nothing left for 只看變更 to show.
            ChangesOnly = false;
            Rebuild();
            waiting = _stopAnswer is null ? _stop : null;
        }

        // A review at a waiting spec stop answers its round; the lead writes the next round after its changes. A stop
        // that arrived while the resolved threads were on their way still waits for the approve.
        if (waiting is not null && resolved.Count == 0)
        {
            Record(worktree, waiting, ReviewStopAnswerState.Reviewed);
        }

        // The answers count as sent, as the inbox's send records them (open-cards-in-review: one shared draft).
        if (answers is { Count: > 0 })
        {
            _hub.Apply(new DraftSent(id, answers, now) { Repository = home.Repository });
        }

        DecisionGroupViewModel.ShowSent(_notifications, _localizer, _localizer.Get("review.sent.toast"), home, () => _chat?.Show(id, ChatFocus.End));
    }

    private string Message(string id, int round, IReadOnlyList<ReviewComment> drafts, IReadOnlyList<string> answers, IReadOnlyList<string> resolved, string? overall)
    {
        var lines = new List<string> { _localizer.Format("review.send.header", id, round) };
        foreach (var draft in drafts)
        {
            var quote = Shorten(draft.LineText);
            lines.Add(draft.ReplyTo is { } root
                ? _localizer.Format("review.send.followUp", draft.Id, root, draft.Anchor, quote, draft.Text)
                : _localizer.Format("review.send.line", draft.Id, draft.Anchor, quote, draft.Text));
        }

        if (answers.Count > 0)
        {
            lines.Add(_localizer.Get("review.send.answers"));
            lines.AddRange(answers);
        }

        if (resolved.Count > 0)
        {
            lines.Add(_localizer.Format("review.send.resolved", string.Join(_localizer.Get("ask.headerSep"), resolved)));
        }

        if (overall is not null)
        {
            lines.Add(_localizer.Format("review.send.overall", overall));
        }

        lines.Add(resolved.Count > 0 ? _localizer.Get("review.send.goOn") : _localizer.Format("review.send.instruction", ReviewPaths.RepliesRelative));
        return string.Join("\n", lines);
    }

    private static string Shorten(string text)
    {
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length <= QuoteLength ? line : string.Concat(line.AsSpan(0, QuoteLength), "…");
    }

    // ---------- changes by the developer: each is saved at once ----------

    internal void AddComment(SpecLineViewModel line, string text)
    {
        if (_worktree is null || string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var comment = new ReviewComment(NextId(), line.Anchor, line.Text, text.Trim(), CommentState.Draft, null, false, _time.GetUtcNow(), null);
        Change(_review with { NextId = _review.NextId + 1, Comments = [.. _review.Comments, comment] });
    }

    internal void AddFollowUp(string rootId, string text)
    {
        if (_worktree is null || string.IsNullOrWhiteSpace(text) || Find(rootId) is not { } root)
        {
            return;
        }

        var lineText = _lines.GetValueOrDefault(root.Anchor)?.Text ?? root.LineText;
        var followUp = new ReviewComment(NextId(), root.Anchor, lineText, text.Trim(), CommentState.Draft, root.Id, false, _time.GetUtcNow(), null);

        // A reply on a resolved thread opens it again.
        Change(_review with
        {
            NextId = _review.NextId + 1,
            Comments = [.. _review.Comments.Select(c => c.Id == rootId ? c with { Resolved = false, ResolvedTold = false } : c), followUp],
        });
    }

    internal void EditComment(string id, string text)
    {
        if (string.IsNullOrWhiteSpace(text) || Find(id) is not { State: CommentState.Draft })
        {
            return;
        }

        Change(_review with { Comments = [.. _review.Comments.Select(c => c.Id == id ? c with { Text = text.Trim() } : c)] });
    }

    // A deleted draft root takes its follow-ups with it.
    internal void DeleteComment(string id)
    {
        if (Find(id) is not { State: CommentState.Draft })
        {
            return;
        }

        Change(_review with { Comments = [.. _review.Comments.Where(c => c.Id != id && c.ReplyTo != id)] });
    }

    // resolve-silent: resolving itself sends nothing; an all-resolved review or an approve settles it later.
    internal void SetResolved(string rootId, bool resolved) =>
        Change(_review with { Comments = [.. _review.Comments.Select(c => c.Id == rootId ? c with { Resolved = resolved, ResolvedTold = false } : c)] });

    private ReviewComment? Find(string id) => _review.Comments.FirstOrDefault(c => c.Id == id);

    private string NextId() => "c" + _review.NextId.ToString(CultureInfo.InvariantCulture);

    private void Change(ReviewFile review)
    {
        _review = review;
        if (_worktree is { } worktree)
        {
            _store?.Save(worktree, review);
        }

        Rebuild();
    }

    // ---------- building the lines ----------

    private void Rebuild()
    {
        if (_req is not { } req)
        {
            _lines = [];
            _threads = [];
            _comments = [];
            _cases = [];
            Lines.Clear();
            DecisionLines.Clear();
            Cases.Clear();
            OutdatedThreads.Clear();
            GoalLine = null;
            ChangeCount = DraftCount = 0;
            _low = [];
            _lowCases = new(StringComparer.Ordinal);
            LowConfidenceCount = 0;
            UpdateBar();
            return;
        }

        var current = SpecLines.From(req);
        var changes = _review.Snapshot is { } snapshot
            ? SpecDiff.Compare(snapshot, current)
            : [.. current.Select(l => new LineChange(l.Anchor, ChangeKind.Unchanged, l, l, [], []))];

        var byAnchor = req.Decisions.ToDictionary(d => "Decision-" + d.Name, d => d.By, StringComparer.Ordinal);
        var lines = new Dictionary<string, SpecLineViewModel>(StringComparer.Ordinal);
        foreach (var change in changes)
        {
            var line = _lines.GetValueOrDefault(change.Anchor) ?? new SpecLineViewModel(this, change.Anchor, _localizer);
            line.Set(change, byAnchor.GetValueOrDefault(change.Anchor));
            lines[change.Anchor] = line;
        }

        _lines = lines;
        Collections.Sync(Lines, [.. lines.Values]);
        GoalLine = lines.GetValueOrDefault("Goal");
        Collections.Sync(DecisionLines, [.. lines.Values.Where(l => l.Kind == SpecLineKind.Decision)]);
        BuildCases(req);
        BuildThreads();
        MarkLowConfidence(req);
        ShowSources();
        ChangeCount = lines.Values.Count(l => l.Change != ChangeKind.Unchanged);
        DraftCount = _review.Comments.Count(c => c.State == CommentState.Draft);
        Filter();
    }

    // decision-review-field: a Decision or case with review: needed is marked 要確認 on its first line, the Decision
    // with its review-why; after the approve the marks read ✓ 已確認 and nothing is left to check.
    private void MarkLowConfidence(ReqView req)
    {
        var low = new List<(string Anchor, string Name)>();
        var why = new Dictionary<string, string?>(StringComparer.Ordinal);
        var cases = new HashSet<string>(StringComparer.Ordinal);
        foreach (var decision in req.Decisions.Where(d => IsNeeded(d.Fields?.GetValueOrDefault("review"))))
        {
            var anchor = "Decision-" + decision.Name;
            if (_lines.GetValueOrDefault(anchor) is { IsRemoved: false })
            {
                low.Add((anchor, decision.Name));
                why[anchor] = decision.Fields.GetValueOrDefault("review-why");
            }
        }

        foreach (var item in req.Acceptance.Where(c => IsNeeded(c.Review) || IsNeeded(c.Fields?.GetValueOrDefault("review"))))
        {
            if (_lines.Values.FirstOrDefault(l => l.CaseId == item.Id && !l.IsRemoved) is { } first)
            {
                low.Add((first.Anchor, item.Id));
                cases.Add(item.Id);
            }
        }

        _low = low;
        _lowCases = cases;
        var marked = low.Select(l => l.Anchor).ToHashSet(StringComparer.Ordinal);
        foreach (var line in _lines.Values)
        {
            var isLow = marked.Contains(line.Anchor);
            line.IsLowConfidence = isLow;
            line.IsLowConfidenceChecked = isLow && IsApproved;
            line.LowConfidenceText = !isLow ? null : _localizer.Get(IsApproved ? "lowConfidence.done" : "lowConfidence.mark");
            line.LowConfidenceWhy = isLow && !IsApproved && why.GetValueOrDefault(line.Anchor) is { Length: > 0 } reason
                ? _localizer.Format("lowConfidence.why", reason)
                : null;
        }

        LowConfidenceCount = IsApproved ? 0 : low.Count;
        LowConfidenceOnlyText = _localizer.Format("lowConfidence.only", LowConfidenceCount);
        LowConfidenceNavText = _localizer.Format("lowConfidence.nav", LowConfidenceCount);
        if (LowConfidenceCount == 0)
        {
            LowConfidenceOnly = false;
        }
    }

    private static bool IsNeeded(string? review) => string.Equals(review?.Trim(), "needed", StringComparison.OrdinalIgnoreCase);

    // line-question: an Open card from a line comment names it and links to its thread (OpenCardSource-<slug>).
    private void ShowSources()
    {
        foreach (var card in _group?.Cards ?? [])
        {
            if (card.CommentId is not { } comment)
            {
                card.SetSource(null, null, null);
                continue;
            }

            var anchor = Find(comment)?.Anchor;
            card.SetSource(SourceText(_localizer, "openCard.source", comment, anchor), "OpenCardSource-" + card.Slug, () => ScrollToThread(comment));
        }
    }

    // The case lines grouped by case, in line order; a case the agent removed keeps its ghost lines.
    private void BuildCases(ReqView req)
    {
        var info = req.Acceptance.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var cases = new Dictionary<string, SpecCaseViewModel>(StringComparer.Ordinal);
        var order = new List<SpecCaseViewModel>();
        var members = new Dictionary<string, List<SpecLineViewModel>>(StringComparer.Ordinal);
        foreach (var line in _lines.Values.Where(l => l.CaseId is not null))
        {
            var id = line.CaseId!;
            if (!cases.TryGetValue(id, out var group))
            {
                group = _cases.GetValueOrDefault(id) ?? new SpecCaseViewModel(id);
                cases[id] = group;
                order.Add(group);
                members[id] = [];
            }

            members[id].Add(line);
        }

        foreach (var group in order)
        {
            var known = info.GetValueOrDefault(group.Id);
            group.Set(known?.Level, known?.Evidence, known is null, members[group.Id], _localizer);
        }

        _cases = cases;
        Collections.Sync(Cases, order);
    }

    private void BuildThreads()
    {
        var threads = new Dictionary<string, CommentThreadViewModel>(StringComparer.Ordinal);
        var comments = new Dictionary<string, CommentViewModel>(StringComparer.Ordinal);
        var onLine = new Dictionary<string, List<CommentThreadViewModel>>(StringComparer.Ordinal);
        var outdated = new List<CommentThreadViewModel>();
        foreach (var root in _review.Comments.Where(c => c.ReplyTo is null))
        {
            var line = _lines.GetValueOrDefault(root.Anchor);

            // A resolved thread whose line is gone has nothing left to say.
            if (line is null && root.Resolved)
            {
                continue;
            }

            var members = new List<CommentViewModel>();
            var followUps = 0;
            foreach (var comment in _review.Comments.Where(c => c.Id == root.Id || c.ReplyTo == root.Id))
            {
                var view = _comments.GetValueOrDefault(comment.Id) ?? new CommentViewModel(this, comment.Id, _localizer);
                var isFollowUp = comment.ReplyTo is not null;
                view.Set(comment, _replies.GetValueOrDefault(comment.Id) ?? [], root.Id, isFollowUp ? ++followUps : 0, root.Resolved);
                comments[comment.Id] = view;
                members.Add(view);
            }

            var thread = _threads.GetValueOrDefault(root.Id) ?? new CommentThreadViewModel(this, root.Id, _localizer);
            thread.Set(root, members, line is null || line.Change == ChangeKind.Removed);

            // line-question: the Open entries of the comment as cards under the reply, the decided ones as receipts.
            thread.SetDecisions(
                [.. (_group?.Cards ?? []).Where(c => c.CommentId == root.Id)],
                [.. (_req?.Decisions ?? []).Where(d => string.Equals(d.Fields?.GetValueOrDefault("comment")?.Trim(), root.Id, StringComparison.Ordinal))]);
            threads[root.Id] = thread;
            if (line is null)
            {
                outdated.Add(thread);
            }
            else
            {
                if (!onLine.TryGetValue(line.Anchor, out var list))
                {
                    list = [];
                    onLine[line.Anchor] = list;
                }

                list.Add(thread);
            }
        }

        _threads = threads;
        _comments = comments;
        foreach (var line in _lines.Values)
        {
            Collections.Sync(line.Threads, onLine.GetValueOrDefault(line.Anchor) ?? []);
            line.HasThreads = line.Threads.Count > 0;
        }

        Collections.Sync(OutdatedThreads, outdated);
    }

    // 只看變更: a line shows when it changed, or has an unresolved thread whose latest comment was sent and answered.
    // 只看要確認: a low-confidence Decision line shows, and every line of a low-confidence case.
    private void Filter()
    {
        foreach (var line in _lines.Values)
        {
            line.IsShown = (!ChangesOnly || line.Change != ChangeKind.Unchanged || line.Threads.Any(t => t.HasNewReply))
                && (!LowConfidenceOnly || line.IsLowConfidence || (line.CaseId is { } id && _lowCases.Contains(id)));
        }

        foreach (var group in Cases)
        {
            group.IsShown = group.Lines.Any(l => l.IsShown);
        }

        HiddenCount = ChangesOnly ? _lines.Values.Count(l => !l.IsShown) : 0;
        var hiddenDecisions = ChangesOnly ? DecisionLines.Count(l => !l.IsShown) : 0;
        var hiddenCases = ChangesOnly ? Cases.Count(c => !c.IsShown) : 0;
        var hiddenCaseLines = ChangesOnly ? Cases.Where(c => c.IsShown).Sum(c => c.Lines.Count(l => !l.IsShown)) : 0;
        HiddenGoalText = ChangesOnly && GoalLine is { IsShown: false } ? _localizer.Get("review.hidden.goal") : null;
        HiddenDecisionsText = hiddenDecisions > 0 ? _localizer.Format("review.hidden.decisions", hiddenDecisions) : null;
        HiddenAcceptanceText = hiddenCases > 0 && hiddenCaseLines > 0 ? _localizer.Format("review.hidden.casesAndLines", hiddenCases, hiddenCaseLines)
            : hiddenCases > 0 ? _localizer.Format("review.hidden.acceptance", hiddenCases)
            : hiddenCaseLines > 0 ? _localizer.Format("review.hidden.lines", hiddenCaseLines)
            : null;
        UpdateBar();
    }

    private void UpdateBar()
    {
        // First: the hint of the resolved threads names the reason that blocks the approve.
        UpdateStopBar();
        ChangesOnlyText = ChangeCount > 0 ? _localizer.Format("review.changesOnlyCount", ChangeCount) : Texts.ChangesOnly;
        ChangesOnlyTip = _localizer.Get(ChangeCount > 0 ? "review.changesOnlyTip" : "review.noChangesTip");

        var waiting = DraftCount + AnswerCount;
        var parts = new List<string>();
        if (DraftCount > 0)
        {
            parts.Add(_localizer.Format("comments.count", DraftCount));
        }

        if (AnswerCount > 0)
        {
            parts.Add(_localizer.Format("review.count.answers", AnswerCount));
        }

        DraftCountText = string.Join(" · ", parts);
        TabCountText = waiting > 0 ? _localizer.Format("review.tabCount", waiting) : null;
        TabCountName = waiting > 0 ? _localizer.Format("review.tabCountName", TabCountText!, DraftCountText) : null;
        var resolved = ResolvedToTell().Count;
        var hint = resolved == 0 || !HasSession ? null
            : !IsStopWaiting ? _localizer.Get("review.resolved.send")
            : ApproveBlockedText is { } reason ? _localizer.Format("review.resolved.blocked", reason)
            : _localizer.Format("review.resolved.approve", ApproveText);
        StatusText = Status(hint);
        SubmitTip = !HasSession ? _localizer.Get("review.submit.noSession")
            : waiting > 0 || (resolved > 0 && !IsStopWaiting) ? _localizer.Get("review.submitTip")
            : hint ?? _localizer.Get("review.submit.nothing");
        ShowsNoSession = _workspaceId is not null && _req is not null && !HasSession;

        var panel = new List<string>();
        if (DraftCount > 0)
        {
            panel.Add(_localizer.Format("comments.count", DraftCount));
        }

        if (AnswerCount > 0)
        {
            panel.Add(_localizer.Format("review.submit.answers", AnswerCount));
        }

        if (resolved > 0)
        {
            panel.Add(_localizer.Format("review.submit.resolved", resolved));
        }

        if (ChangeCount > 0)
        {
            panel.Add(_localizer.Get("review.submit.clears"));
        }

        PanelLines = panel;
        Sections = Chips();
        SubmitCommand.NotifyCanExecuteChanged();
    }

    private string? Status(string? resolvedHint)
    {
        if (IsSending)
        {
            return _localizer.Get("review.status.sending");
        }

        if (resolvedHint is not null)
        {
            return resolvedHint;
        }

        var lastRound = _review.Rounds.Count > 0 ? _review.Rounds[^1] : null;
        if (lastRound is not null)
        {
            var ofRound = _review.Comments.Where(c => c.Round == lastRound.Number).ToList();
            if (ofRound.Any(c => _replies.ContainsKey(c.Id)))
            {
                return _localizer.Get("review.status.replied");
            }

            if (ofRound.Count > 0)
            {
                var local = TimeZoneInfo.ConvertTime(lastRound.SentAt, _time.LocalTimeZone);
                return _localizer.Format("review.status.sent", local.ToString("HH:mm", CultureInfo.InvariantCulture));
            }
        }

        return _review.Comments.Count == 0 && AnswerCount == 0 ? _localizer.Get("review.status.empty") : null;
    }

    private IReadOnlyList<SectionChipViewModel> Chips()
    {
        // Open threads only: a resolved thread needs nothing more from the developer.
        int Comments(string prefix) => _review.Comments.Count(c => c.ReplyTo is null && !c.Resolved && c.Anchor.StartsWith(prefix, StringComparison.Ordinal));
        int Changes(Func<SpecLineViewModel, bool> where) => _lines.Values.Count(l => where(l) && l.Change != ChangeKind.Unchanged);

        var chips = new List<SectionChipViewModel>
        {
            new("Goal", Texts.Goal, Comments("Goal"), Changes(l => l.Kind == SpecLineKind.Goal), null),
        };
        if (_group is { } group && group.Cards.Any(c => !c.IsLocked) && !ChangesOnly)
        {
            chips.Add(new("Open", Texts.Open, 0, 0, AnswerCount > 0 ? _localizer.Format("review.count.answers", AnswerCount) : null));
        }

        chips.Add(new("Decisions", Texts.Decisions, Comments("Decision-"), Changes(l => l.Kind == SpecLineKind.Decision), null));
        chips.Add(new("Acceptance", Texts.Acceptance, Comments("Case"), Changes(l => l.CaseId is not null), null));
        return chips;
    }
}

/// <summary>The fixed labels of the 規格 tab's review UI, read once.</summary>
public sealed class SpecReviewTexts(Localizer localizer)
{
    public string AddLabel { get; } = localizer.Get("review.addLabel");

    /// <summary>下一個要確認 of the stop row (LowConfidenceNext).</summary>
    public string LowConfidenceNext { get; } = localizer.Get("lowConfidence.next");

    public string BoxPlaceholder { get; } = localizer.Get("review.boxPlaceholder");

    public string ReplyPlaceholder { get; } = localizer.Get("review.replyPlaceholder");

    public string Add { get; } = localizer.Get("review.add");

    public string Cancel { get; } = localizer.Get("review.cancel");

    public string AddHint { get; } = localizer.Get("review.addHint");

    public string EditHint { get; } = localizer.Get("review.editHint");

    public string Save { get; } = localizer.Get("review.save");

    public string Edit { get; } = localizer.Get("review.edit");

    public string Delete { get; } = localizer.Get("review.delete");

    public string You { get; } = localizer.Get("review.you");

    public string Agent { get; } = localizer.Get("review.agent");

    public string Outdated { get; } = localizer.Get("review.outdated");

    public string Reply { get; } = localizer.Get("review.reply");

    public string Resolve { get; } = localizer.Get("review.resolve");

    public string Reopen { get; } = localizer.Get("review.reopen");

    public string ChangesOnly { get; } = localizer.Get("review.changesOnly");

    public string Submit { get; } = localizer.Get("review.submit");

    public string OverallPlaceholder { get; } = localizer.Get("review.overallPlaceholder");

    public string SubmitHint { get; } = localizer.Get("review.submit.hint");

    public string Send { get; } = localizer.Get("review.submit.send");

    public string Retry { get; } = localizer.Get("review.retry");

    public string NoSession { get; } = localizer.Get("review.noSession");

    public string StartSession { get; } = localizer.Get("review.startSession");

    public string OutdatedTitle { get; } = localizer.Get("review.outdatedTitle");

    public string OpenHint { get; } = localizer.Get("review.openHint");

    public string ConfirmSend { get; } = localizer.Get("inbox.confirm.send");

    public string ConfirmCancel { get; } = localizer.Get("chat.confirm.no");

    public string Goal { get; } = localizer.Get("wsSpec.goal");

    public string Open { get; } = localizer.Get("wsSummary.open");

    public string Decisions { get; } = localizer.Get("wsSpec.decisions");

    public string Acceptance { get; } = localizer.Get("wsSpec.acceptance");

    public string Given { get; } = localizer.Get("wsChecks.given");

    public string Why { get; } = localizer.Get("wsSpec.why");
}

/// <summary>A chip of the review bar (SectionNav-{Key}): the section, its comments and changes, or the picked answers.</summary>
public sealed record SectionChipViewModel(string Key, string Label, int Comments, int Changes, string? Extra)
{
    public bool HasComments => Comments > 0;

    public bool HasChanges => Changes > 0;
}

/// <summary>An acceptance case of the 規格 tab: its id, level and evidence, and its Given and step lines.</summary>
public sealed partial class SpecCaseViewModel(string id) : ObservableObject
{
    public string Id { get; } = id;

    public ObservableCollection<SpecLineViewModel> Lines { get; } = [];

    [ObservableProperty]
    private string? _level;

    [ObservableProperty]
    private string? _evidence;

    /// <summary>True when the agent removed the case since the last submit: its lines are ghost lines.</summary>
    [ObservableProperty]
    private bool _isRemoved;

    /// <summary>新, 改 or 已刪 on the case; null when nothing of it changed.</summary>
    [ObservableProperty]
    private string? _markText;

    [ObservableProperty]
    private string? _removedText;

    /// <summary>False when 只看變更 hides every line of the case.</summary>
    [ObservableProperty]
    private bool _isShown = true;

    internal void Set(string? level, string? evidence, bool removed, IReadOnlyList<SpecLineViewModel> lines, Localizer localizer)
    {
        Level = level;
        Evidence = evidence;
        IsRemoved = removed;
        RemovedText = removed ? localizer.Get("review.caseRemoved") : null;
        Collections.Sync(Lines, lines);
        MarkText = removed ? localizer.Get("review.mark.removed")
            : lines.All(l => l.Change == ChangeKind.Added) ? localizer.Get("review.mark.added")
            : lines.Any(l => l.Change != ChangeKind.Unchanged) ? localizer.Get("review.mark.changed")
            : null;
    }
}

/// <summary>One commentable line: its text, change mark and word diff, its threads, and the new-comment box.</summary>
public sealed partial class SpecLineViewModel : ObservableObject
{
    private readonly SpecReviewViewModel _owner;
    private readonly Localizer _localizer;

    internal SpecLineViewModel(SpecReviewViewModel owner, string anchor, Localizer localizer)
    {
        _owner = owner;
        _localizer = localizer;
        Anchor = anchor;
        CaseId = CaseOf(anchor);
        Slug = anchor.StartsWith("Decision-", StringComparison.Ordinal) ? anchor["Decision-".Length..] : null;
    }

    public string Anchor { get; }

    public SpecReviewTexts Texts => _owner.Texts;

    /// <summary>The case of a CaseGiven or CaseStep line; null otherwise.</summary>
    public string? CaseId { get; }

    /// <summary>The slug of a Decision line; null otherwise.</summary>
    public string? Slug { get; }

    [ObservableProperty]
    private SpecLineKind _kind;

    [ObservableProperty]
    private string _text = string.Empty;

    [ObservableProperty]
    private string? _detail;

    /// <summary>A Decision's by; null otherwise.</summary>
    [ObservableProperty]
    private string? _by;

    /// <summary>"Given" or "n." before a case line; null on Goal and Decision lines.</summary>
    [ObservableProperty]
    private string? _label;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanComment), nameof(IsChanged), nameof(IsRemoved), nameof(IsAdded))]
    [NotifyCanExecuteChangedFor(nameof(StartCommentCommand))]
    private ChangeKind _change;

    /// <summary>新, 改 or 已刪 (ChangeMark-{anchor}); null on an unchanged line.</summary>
    [ObservableProperty]
    private string? _markText;

    [ObservableProperty]
    private IReadOnlyList<DiffToken> _textDiff = [];

    [ObservableProperty]
    private IReadOnlyList<DiffToken> _detailDiff = [];

    /// <summary>False when 只看變更 hides the line.</summary>
    [ObservableProperty]
    private bool _isShown = true;

    [ObservableProperty]
    private bool _hasThreads;

    /// <summary>True on the line of a Decision or case marked review: needed (LowConfidenceMark-&lt;anchor&gt;).</summary>
    [ObservableProperty]
    private bool _isLowConfidence;

    /// <summary>要確認, or ✓ 已確認 after the approve; null on other lines.</summary>
    [ObservableProperty]
    private string? _lowConfidenceText;

    /// <summary>為什麼：&lt;review-why&gt; (LowConfidenceWhy-&lt;anchor&gt;); null without a review-why.</summary>
    [ObservableProperty]
    private string? _lowConfidenceWhy;

    /// <summary>True on a low-confidence line once the developer approved the stop: ✓ 已確認, no longer highlighted.</summary>
    [ObservableProperty]
    private bool _isLowConfidenceChecked;

    public bool IsChanged => Change == ChangeKind.Changed;

    public bool IsAdded => Change == ChangeKind.Added;

    public bool IsRemoved => Change == ChangeKind.Removed;

    /// <summary>False on a removed (ghost) line.</summary>
    public bool CanComment => Change != ChangeKind.Removed;

    public ObservableCollection<CommentThreadViewModel> Threads { get; } = [];

    [ObservableProperty]
    private bool _isComposing;

    [ObservableProperty]
    private string _newText = string.Empty;

    internal void Set(LineChange change, string? by)
    {
        var line = change.New ?? change.Old!;
        Kind = line.Kind;
        Text = line.Text;
        Detail = line.Detail;
        By = change.New is null ? null : by;
        Change = change.Kind;
        TextDiff = change.Kind == ChangeKind.Changed && change.Old?.Text != change.New?.Text ? change.TextDiff : [];
        DetailDiff = change.Kind == ChangeKind.Changed && change.Old?.Detail != change.New?.Detail ? change.DetailDiff : [];
        // Plain conditions, not a switch: the view model rule test walks the IL and does not step over a switch table.
        MarkText = change.Kind == ChangeKind.Unchanged ? null : _localizer.Get(MarkKey(change.Kind));
        Label = line.Kind == SpecLineKind.CaseGiven ? _localizer.Get("wsChecks.given")
            : line.Kind == SpecLineKind.CaseStep ? Anchor[(Anchor.LastIndexOf('-') + 1)..] + "."
            : null;
        if (!CanComment)
        {
            IsComposing = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanComment))]
    private void StartComment() => IsComposing = true;

    /// <summary>Adds <see cref="NewText"/> as a draft comment (Ctrl+Enter, 加入 review).</summary>
    [RelayCommand]
    private void AddComment()
    {
        if (string.IsNullOrWhiteSpace(NewText))
        {
            return;
        }

        var text = NewText;
        NewText = string.Empty;
        IsComposing = false;
        _owner.AddComment(this, text);
    }

    [RelayCommand]
    private void CancelComment()
    {
        NewText = string.Empty;
        IsComposing = false;
    }

    private static string MarkKey(ChangeKind kind) =>
        kind == ChangeKind.Added ? "review.mark.added"
        : kind == ChangeKind.Removed ? "review.mark.removed"
        : "review.mark.changed";

    // CaseGiven-{id} or CaseStep-{id}-{n}: a case id may hold dashes, the step number is the last part.
    internal static string? CaseOf(string anchor)
    {
        if (anchor.StartsWith("CaseGiven-", StringComparison.Ordinal))
        {
            return anchor["CaseGiven-".Length..];
        }

        if (anchor.StartsWith("CaseStep-", StringComparison.Ordinal))
        {
            var rest = anchor["CaseStep-".Length..];
            var dash = rest.LastIndexOf('-');
            return dash > 0 ? rest[..dash] : rest;
        }

        return null;
    }
}

/// <summary>A thread: the root comment, then its follow-ups, each with the agent's replies.</summary>
public sealed partial class CommentThreadViewModel : ObservableObject
{
    private readonly SpecReviewViewModel _owner;
    private readonly Localizer _localizer;

    internal CommentThreadViewModel(SpecReviewViewModel owner, string rootId, Localizer localizer)
    {
        _owner = owner;
        _localizer = localizer;
        RootId = rootId;
    }

    public string RootId { get; }

    public SpecReviewTexts Texts => _owner.Texts;

    public ObservableCollection<CommentViewModel> Comments { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFolded))]
    [NotifyCanExecuteChangedFor(nameof(ResolveCommand), nameof(ReopenCommand))]
    private bool _isResolved;

    /// <summary>True when the agent removed the thread's line.</summary>
    [ObservableProperty]
    private bool _isOutdated;

    /// <summary>The line's text when the comment was written: the quote of an outdated thread.</summary>
    [ObservableProperty]
    private string _quote = string.Empty;

    /// <summary>The anchor the thread hangs on.</summary>
    [ObservableProperty]
    private string _anchor = string.Empty;

    /// <summary>True once the root went out with a review: 回覆 and 解決 show.</summary>
    [ObservableProperty]
    private bool _isSent;

    /// <summary>True when the thread is open and its latest comment was sent and answered (只看變更 shows it).</summary>
    [ObservableProperty]
    private bool _hasNewReply;

    /// <summary>A resolved thread shows one dashed line until it is expanded.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFolded))]
    private bool _isExpanded;

    public bool IsFolded => IsResolved && !IsExpanded;

    /// <summary>"✓ 已解決：…" of the folded thread.</summary>
    [ObservableProperty]
    private string _foldedText = string.Empty;

    [ObservableProperty]
    private bool _isReplying;

    [ObservableProperty]
    private string _replyText = string.Empty;

    /// <summary>
    /// The Open entries whose <c>comment:</c> names this thread's root, as decision cards under the agent's reply
    /// (line-question decision; ThreadDecision-&lt;slug&gt;).
    /// </summary>
    public ObservableCollection<ThreadDecisionViewModel> Decisions { get; } = [];

    /// <summary>The Decisions whose <c>comment:</c> names this thread's root: the receipts (ThreadDecisionDone-&lt;slug&gt;).</summary>
    public ObservableCollection<ThreadDecisionDoneViewModel> DoneDecisions { get; } = [];

    /// <summary>還有待決定沒有回答，先回答再解決 while a card of the thread is unanswered (ThreadResolve is disabled); null otherwise.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ResolveCommand))]
    private string? _resolveBlockedText;

    /// <summary>
    /// Shows <paramref name="cards"/>, the Open group's cards of entries with this thread's <c>comment:</c>, and
    /// <paramref name="decided"/>, the Decisions with it; each view stays by its slug or name across rebuilds.
    /// </summary>
    internal void SetDecisions(IReadOnlyList<DecisionCardViewModel> cards, IReadOnlyList<DecisionView> decided)
    {
        var shown = Decisions.ToDictionary(d => d.Slug, StringComparer.Ordinal);
        var views = cards.Select(card =>
        {
            var view = shown.GetValueOrDefault(card.Slug) ?? new ThreadDecisionViewModel(card.Slug);
            view.Show(card, _owner, _localizer);
            return view;
        }).ToList();
        Collections.Sync(Decisions, views);

        var receipts = DoneDecisions.ToDictionary(d => d.Name, StringComparer.Ordinal);
        Collections.Sync(DoneDecisions, [.. decided.Select(decision =>
        {
            var view = receipts.GetValueOrDefault(decision.Name) ?? new ThreadDecisionDoneViewModel(decision.Name);
            view.Show(_localizer.Format("threadDecision.done", decision.Decision ?? string.Empty), _owner);
            return view;
        })]);

        // Resolving folds the thread away: not while a decision in it still waits for an answer.
        ResolveBlockedText = cards.Any(c => !c.IsAnswered) ? _localizer.Get("threadDecision.resolveBlocked") : null;
    }

    internal void Set(ReviewComment root, IReadOnlyList<CommentViewModel> comments, bool outdated)
    {
        if (!root.Resolved)
        {
            IsExpanded = false;
        }

        IsResolved = root.Resolved;
        IsOutdated = outdated;
        Quote = root.LineText;
        Anchor = root.Anchor;
        IsSent = root.State == CommentState.Sent;
        Collections.Sync(Comments, comments);
        var latest = comments[^1];
        HasNewReply = !root.Resolved && latest.State == CommentState.Sent && latest.Replies.Count > 0;
        var drafts = comments.Count(c => c.IsDraft);
        FoldedText = drafts > 0
            ? _localizer.Format("review.foldedDrafts", drafts, Shorten(root.Text))
            : _localizer.Format("review.folded", Shorten(root.Text));
    }

    private static string Shorten(string text)
    {
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length <= 40 ? line : string.Concat(line.AsSpan(0, 40), "…");
    }

    [RelayCommand(CanExecute = nameof(CanResolve))]
    private void Resolve()
    {
        IsExpanded = false;
        _owner.SetResolved(RootId, true);
    }

    private bool CanResolve() => !IsResolved && ResolveBlockedText is null;

    [RelayCommand(CanExecute = nameof(IsResolved))]
    private void Reopen() => _owner.SetResolved(RootId, false);

    /// <summary>Opens a folded thread on screen (ThreadExpand); it stays resolved.</summary>
    [RelayCommand]
    private void Expand() => IsExpanded = !IsExpanded;

    [RelayCommand]
    private void StartReply()
    {
        IsExpanded = true;
        IsReplying = true;
    }

    /// <summary>Adds <see cref="ReplyText"/> as a draft follow-up; on a resolved thread it opens the thread again.</summary>
    [RelayCommand]
    private void AddReply()
    {
        if (string.IsNullOrWhiteSpace(ReplyText))
        {
            return;
        }

        var text = ReplyText;
        ReplyText = string.Empty;
        IsReplying = false;
        _owner.AddFollowUp(RootId, text);
    }

    [RelayCommand]
    private void CancelReply()
    {
        ReplyText = string.Empty;
        IsReplying = false;
    }
}

/// <summary>One comment of a thread and the agent's replies to it.</summary>
public sealed partial class CommentViewModel : ObservableObject
{
    private readonly SpecReviewViewModel _owner;
    private readonly Localizer _localizer;

    internal CommentViewModel(SpecReviewViewModel owner, string id, Localizer localizer)
    {
        _owner = owner;
        _localizer = localizer;
        Id = id;
    }

    public string Id { get; }

    public SpecReviewTexts Texts => _owner.Texts;

    [ObservableProperty]
    private string _text = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDraft))]
    [NotifyCanExecuteChangedFor(nameof(EditCommand), nameof(DeleteCommand))]
    private CommentState _state;

    public bool IsDraft => State == CommentState.Draft;

    /// <summary>The agent's replies to this comment, from review-replies.md.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReplies))]
    private IReadOnlyList<string> _replies = [];

    public bool HasReplies => Replies.Count > 0;

    /// <summary>The replies as one text.</summary>
    [ObservableProperty]
    private string _replyText = string.Empty;

    /// <summary>Each reply as its own block: ThreadReplyText-{id}, then ThreadReplyText-{id}-2, -3, ...</summary>
    [ObservableProperty]
    private IReadOnlyList<ReplyViewModel> _replyItems = [];

    /// <summary>草稿, 已送出 · 等 agent 回覆, 已回覆 or 已解決 (CommentState-{id}).</summary>
    [ObservableProperty]
    private string _stateText = string.Empty;

    /// <summary>True on a follow-up of a thread.</summary>
    [ObservableProperty]
    private bool _isFollowUp;

    /// <summary>CommentText-{id} on a root, FollowupText-{root}-{n} on a follow-up.</summary>
    [ObservableProperty]
    private string _textAutomationId = string.Empty;

    /// <summary>CommentDelete-{id} on a root, FollowupDelete-{root}-{n} on a follow-up.</summary>
    [ObservableProperty]
    private string _deleteAutomationId = string.Empty;

    [ObservableProperty]
    private bool _isEditing;

    [ObservableProperty]
    private string _editText = string.Empty;

    internal void Set(ReviewComment comment, IReadOnlyList<string> replies, string rootId, int followUp, bool resolved)
    {
        Text = comment.Text;
        State = comment.State;
        Replies = replies;
        ReplyText = string.Join("\n\n", replies);
        // Keep the blocks whose text did not change, so a reply the developer expanded stays expanded on a refresh.
        var shown = ReplyItems;
        ReplyItems = [.. replies.Select((text, i) =>
        {
            var automationId = i == 0 ? $"ThreadReplyText-{Id}" : $"ThreadReplyText-{Id}-{i + 1}";
            return i < shown.Count && shown[i].Text == text && shown[i].AutomationId == automationId
                ? shown[i]
                : new ReplyViewModel(text, automationId, _localizer);
        })];
        IsFollowUp = followUp > 0;
        TextAutomationId = IsFollowUp ? $"FollowupText-{rootId}-{followUp}" : $"CommentText-{Id}";
        DeleteAutomationId = IsFollowUp ? $"FollowupDelete-{rootId}-{followUp}" : $"CommentDelete-{Id}";
        StateText = _localizer.Get(
            comment.State == CommentState.Draft ? "review.state.draft"
            : resolved && !IsFollowUp ? "review.state.resolved"
            : replies.Count > 0 ? "review.state.replied"
            : "review.state.sent");
        if (!IsDraft)
        {
            IsEditing = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsDraft))]
    private void Edit()
    {
        EditText = Text;
        IsEditing = true;
    }

    [RelayCommand]
    private void SaveEdit()
    {
        IsEditing = false;
        _owner.EditComment(Id, EditText);
    }

    [RelayCommand]
    private void CancelEdit() => IsEditing = false;

    [RelayCommand(CanExecute = nameof(IsDraft))]
    private void Delete() => _owner.DeleteComment(Id);
}

/// <summary>
/// One reply of the agent to a comment, shown as its own block under the comment. A reply longer than
/// <see cref="FoldAbove"/> lines folds to its first <see cref="FoldedLines"/> lines (reply-fold decision).
/// </summary>
public sealed partial class ReplyViewModel(string text, string automationId, Localizer localizer) : ObservableObject
{
    public const int FoldAbove = 6;

    public const int FoldedLines = 4;

    /// <summary>The whole reply.</summary>
    public string Text { get; } = text;

    /// <summary>ThreadReplyText-{id}, or ThreadReplyText-{id}-{n} from the second reply.</summary>
    public string AutomationId { get; } = automationId;

    /// <summary>ThreadReplyToggle-{id}, or ThreadReplyToggle-{id}-{n}.</summary>
    public string ToggleAutomationId { get; } = automationId.Replace("ThreadReplyText-", "ThreadReplyToggle-", StringComparison.Ordinal);

    // The reply's lines; trailing line breaks do not count as lines.
    private readonly string[] _lines = text.TrimEnd().Split('\n');

    /// <summary>True when the reply is long enough to fold.</summary>
    public bool CanFold => _lines.Length > FoldAbove;

    /// <summary>The text on screen: the first lines while folded, otherwise the whole reply.</summary>
    public string ShownText => CanFold && !IsExpanded ? string.Join("\n", _lines.Take(FoldedLines).Select(l => l.TrimEnd('\r'))) : Text;

    /// <summary>展開（共 N 行） while folded, 收合 while expanded; null when the reply does not fold.</summary>
    public string? ToggleText => !CanFold ? null
        : IsExpanded ? localizer.Get("review.replyFold")
        : localizer.Format("review.replyExpand", _lines.Length);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownText))]
    [NotifyPropertyChangedFor(nameof(ToggleText))]
    private bool _isExpanded;

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;
}

/// <summary>
/// An Open entry's decision card inside the thread of its <c>comment:</c> (ThreadDecision-&lt;slug&gt;): the same answer
/// as the card in 待決定 and the inbox (the hub's draft), so a pick in either place shows in both.
/// </summary>
public sealed partial class ThreadDecisionViewModel(string slug) : ObservableObject
{
    // The card of the same entry in 待決定: a pick here picks there, and this card shows its state.
    private DecisionCardViewModel? _card;
    private SpecReviewViewModel? _owner;

    // True while the options show the card's answer: those changes are not new picks.
    private bool _syncing;

    public string Slug { get; } = slug;

    /// <summary>The radio group of the options, apart from the same card's group in 待決定.</summary>
    public string GroupName => $"ThreadDecision|{_card?.WorkspaceId}|{Slug}";

    /// <summary>決定 · &lt;slug&gt;.</summary>
    [ObservableProperty]
    private string _titleText = string.Empty;

    [ObservableProperty]
    private string _question = string.Empty;

    /// <summary>The options (ThreadDecisionOption-&lt;slug&gt;-&lt;n&gt;); checking one sets the shared draft answer.</summary>
    [ObservableProperty]
    private IReadOnlyList<CardOptionViewModel> _options = [];

    /// <summary>ThreadDecisionState: 待決定, 已選，待送出, or 已送出.</summary>
    [ObservableProperty]
    private string _stateText = string.Empty;

    /// <summary>True once an answer that counts is picked and not sent yet (blue).</summary>
    [ObservableProperty]
    private bool _isPicked;

    /// <summary>True while the picked answer is the one last sent (gray).</summary>
    [ObservableProperty]
    private bool _isSent;

    /// <summary>理由：… ; null without a why.</summary>
    [ObservableProperty]
    private string? _whyText;

    /// <summary>True without an app session: 沒有 session，現在不能回答。</summary>
    [ObservableProperty]
    private bool _isReadOnly;

    /// <summary>沒有 session，現在不能回答。 while <see cref="IsReadOnly"/>; null otherwise.</summary>
    [ObservableProperty]
    private string? _readOnlyText;

    /// <summary>也在 待決定 ›.</summary>
    [ObservableProperty]
    private string _openLinkText = string.Empty;

    /// <summary>ThreadDecisionOpenLink (也在 待決定): scrolls to the same card in 待決定.</summary>
    [RelayCommand]
    private void OpenLink()
    {
        if (_card is { } card)
        {
            _owner?.RequestScroll("InboxCard-" + card.Key);
        }
    }

    /// <summary>Shows the state of <paramref name="card"/>, the same entry's card in 待決定.</summary>
    internal void Show(DecisionCardViewModel card, SpecReviewViewModel owner, Localizer localizer)
    {
        _owner = owner;
        if (!ReferenceEquals(_card, card))
        {
            // A new card is a changed entry: its options may differ.
            _card = card;
            OnPropertyChanged(nameof(GroupName));
            Options =
            [
                .. card.Options.Select(o => new CardOptionViewModel(o.Index, o.Text, o.IsRecommended, o.RecommendText, $"ThreadDecisionOption-{Slug}-{o.Index}", Pick)),
            ];
        }

        TitleText = localizer.Format("threadDecision.title", Slug);
        OpenLinkText = localizer.Get("threadDecision.openLink");
        Question = card.Question;
        WhyText = card.WhyText;
        IsReadOnly = card.IsReadOnly;
        ReadOnlyText = card.IsReadOnly && !card.IsLocked ? localizer.Get("threadDecision.readOnly") : card.LockedText;
        IsSent = card.IsSent;
        IsPicked = card.IsAnswered && !card.IsSent;
        StateText = card.IsSent ? localizer.Get("inbox.card.sent")
            : card.IsAnswered ? localizer.Get("inbox.card.picked")
            : localizer.Get("threadDecision.waiting");
        _syncing = true;
        try
        {
            for (var i = 0; i < Options.Count && i < card.Options.Count; i++)
            {
                Options[i].IsSelected = card.Options[i].IsSelected;
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    // A pick here is the pick of the card in 待決定, which sets the hub's draft; the rebuild then shows it here.
    private void Pick(int index)
    {
        if (!_syncing && !IsReadOnly && _card is { } card && index < card.Options.Count)
        {
            card.Options[index].IsSelected = true;
        }
    }
}

/// <summary>
/// The receipt of a decision that came from this thread (ThreadDecisionDone-&lt;slug&gt;): ✓ 已決定：&lt;answer&gt;, and
/// ThreadDecisionDoneLink to the Decision.
/// </summary>
public sealed partial class ThreadDecisionDoneViewModel(string name) : ObservableObject
{
    private SpecReviewViewModel? _owner;

    /// <summary>The Decision's name.</summary>
    public string Name { get; } = name;

    /// <summary>✓ 已決定：&lt;answer&gt;，寫進 Decisions.</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>ThreadDecisionDoneLink: scrolls to the Decision's line.</summary>
    [RelayCommand]
    private void DoneLink() => _owner?.RequestScroll("Decision-" + Name);

    internal void Show(string text, SpecReviewViewModel owner)
    {
        Text = text;
        _owner = owner;
    }
}
