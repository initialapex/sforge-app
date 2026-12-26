using System.Globalization;
using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Sketches;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>Shows the detail page of one workspace (the 開啟 button of a workspace row).</summary>
public interface IWorkspaceOpener
{
    void Open(string workspaceId);

    /// <summary>The same at <paramref name="tab"/> (row-target). One that knows no tabs ignores it.</summary>
    void Open(string workspaceId, DetailTab tab) => Open(workspaceId);

    /// <summary>Shows a finished workshop of the archive read-only (finished-design).</summary>
    void OpenFinished(string taskId);
}

/// <summary>The tabs of the detail page, in their order.</summary>
public enum DetailTab
{
    Summary,
    Spec,
    Checks,

    /// <summary>草圖 (placement decision): the mockup versions and the developer's sketches.</summary>
    Sketch,
}

/// <summary>How a Progress line is marked: ☐, ☑, —, or ▶.</summary>
public enum StepMark
{
    Todo,
    Done,
    NotApplicable,
    Current,
}

/// <summary>What the 驗收 tab says about a case (case-results decision).</summary>
public enum CaseResult
{
    NotRun,
    LaterPhase,
    WaitingForYou,
    Pass,
    Fail,
    Inconclusive,
    Old,
}

/// <summary>One segment of the header's phase bar: the phase and its name in the language of the app.</summary>
public sealed record PhaseStepViewModel(string Key, string Name, PhaseSegment Segment);

/// <summary>The status banner's state, which picks its color: running blue, waiting orange, paused and idle gray, finished green, failed red.</summary>
public enum BannerState
{
    Running,
    Waiting,
    Paused,
    Idle,
    Finished,
    Failed,
}

/// <summary>
/// The status banner at the top of every tab (DetailBanner). <see cref="Text"/> is the message of the first rule
/// that applies; <see cref="ActionText"/> is its one button, set together with <see cref="ActionTab"/> or
/// <see cref="ActionFocus"/>.
/// </summary>
public sealed record BannerViewModel(BannerState State, string StateText, string Text, string? TimeText, string? ActionText)
{
    public DetailTab? ActionTab { get; init; }

    public ChatFocus? ActionFocus { get; init; }

    /// <summary>The chat of another workspace that the message is about, for the button and the last line to open; null: this workspace's own (visiting-agent-link).</summary>
    public Guid? ActionSession { get; init; }

    /// <summary>The kind of review stop the button opens (看 mockup, 到規格); null for other actions.</summary>
    public ReviewStopKind? ActionStop { get; init; }

    /// <summary>What the app knows of the PR, below the message (DetailBannerDetailText); null when there is nothing to say.</summary>
    public string? DetailText { get; init; }

    /// <summary>"另 N 個答案已送出" while other questions still wait (DetailSentCount); null otherwise.</summary>
    public string? SentCountText { get; init; }

    /// <summary>"agent 還沒收下你的答案" (DetailNotTaken), with 再送一次; null when there is none.</summary>
    public string? NotTakenText { get; init; }

    /// <summary>One "question：answer" line for each answer that 再送一次 sends.</summary>
    public IReadOnlyList<string> NotTakenLines { get; init; } = [];

    /// <summary>True when the workspace is merged: 收尾 shows (DetailClose).</summary>
    public bool CanClose { get; init; }

    /// <summary>True when its agent failed: 重新啟動 agent shows (DetailRestart).</summary>
    public bool CanRestart { get; init; }

    /// <summary>True when its agent failed or only stopped: 不用處理 shows (DetailDismiss).</summary>
    public bool CanDismiss { get; init; }
}

/// <summary>
/// The green receipt on 概要 after a question was answered (receipt decision): 你回答了 or app 已替你回答 &lt;header&gt; 卡,
/// one "header → answer" line per question, and for the app's answer <see cref="MergeText"/>.
/// </summary>
public sealed record ReceiptViewModel(string RequestId, string TitleText, IReadOnlyList<string> Lines, string? MergeText, bool ByApp);

public sealed record OptionViewModel(string Text, bool IsRecommended);

/// <summary>A read-only decision card of the 規格 tab; <see cref="LockedText"/> is set when <see cref="IsLocked"/>.</summary>
public sealed record OpenCardViewModel(string Name, string Question, IReadOnlyList<OptionViewModel> Options, string? Why, bool IsLocked, string? LockedText);

public sealed record DecisionItemViewModel(string Name, string Decision, string? Why, string? By)
{
    /// <summary>The archived meeting record of the decision's source thread (DecisionSource-&lt;name&gt;); null when none.</summary>
    public string? SourcePath { get; init; }
}

/// <summary>An acceptance case of the 規格 tab; <see cref="Steps"/> are numbered "1. …".</summary>
public sealed record CaseItemViewModel(string Id, string? Level, string? Given, IReadOnlyList<string> Steps, string? Evidence);

/// <summary>
/// A case of the 驗收 tab. <see cref="ByText"/> is "&lt;by&gt; · &lt;time&gt;" when a result is recorded;
/// <see cref="Given"/> and <see cref="Steps"/> (numbered) are shown for a manual case waiting for the developer only.
/// </summary>
public sealed record CheckCaseViewModel(
    string Id,
    string? Level,
    CaseResult Result,
    string ResultText,
    string? ByText,
    string? Note,
    string? Given,
    IReadOnlyList<string> Steps,
    string? Evidence)
{
    /// <summary>The archived evidence file or folder that 開啟證據 opens (CheckEvidenceOpen-&lt;case&gt;); null when none.</summary>
    public string? EvidencePath { get; init; }
}

/// <summary>
/// The result banner of a finished workshop (finished-design). <see cref="ResultKey"/> is merged, released or abandoned;
/// <see cref="IsSuccess"/> is true for merged and released (green); <see cref="ReasonText"/> and
/// <see cref="StoppedText"/> only for an abandoned one; <see cref="PrUrl"/> only with a PR (DetailOpenPr).
/// </summary>
public sealed record FinishedResultViewModel(
    string ResultKey,
    string ResultText,
    bool IsSuccess,
    string ClosedText,
    string? DurationText,
    string? ReasonText,
    string? StoppedText,
    string? PrUrl);

/// <summary>The list with the row that opened the detail page, and where the developer was in it.</summary>
internal sealed record DetailOrigin(InPlaceRows Rows, ListPlace Place, bool IsOverview);

/// <summary>
/// The workspace detail page (screen D, APP-16): header, tabs 概要 | 規格 | 驗收, read from the hub's workspace
/// list and details slice. A singleton that subscribes to the hub once and shows one workspace at a time
/// (page-lifetime decision).
/// </summary>
public partial class WorkspaceDetailViewModel : ObservableObject, IWorkspaceOpener
{
    private const string VerifyPhase = "verify";

    private readonly ForgeHub _hub;

    // The repository the page was opened in: its workspace id may also name one of another repository of the group.
    private RepositoryHome _home;
    private readonly IWorkspaceCloser? _closer;
    private readonly IWorkspaceDetailSource _details;
    private readonly INavigationService _navigation;
    private readonly IFolderOpener _folders;
    private readonly ITerminalLauncher _terminal;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;
    private readonly IChatPanel? _chat;
    private readonly Func<string, WorkspaceAbandonDialogViewModel>? _abandonDialogs;
    private readonly INotificationService? _notifications;
    private readonly IMotionPreference? _motion;
    private readonly IArchiveReader? _archive;
    private readonly IFileOpener? _files;
    private readonly ILinkOpener? _links;
    private readonly IAgentSessions? _sessions;
    private readonly WaitDesk _waits;

    private readonly LastLines _lastLines;

    /// <summary>The line comments of the 規格 tab (feature F).</summary>
    public SpecReviewViewModel Review { get; }

    /// <summary>The 草圖 tab: the mockup versions under review and the developer's sketches.</summary>
    public SketchTabViewModel Sketch { get; }

    // The last list row and details seen for the open workspace: they stay when it leaves the list (workspace-gone).
    private WorkspaceInfo? _workspace;
    private WorkspaceDetail? _detail;

    // The shown page's workspace ended, so the page was left: that happens once for each time it opens.
    private bool _hasLeft;

    // Keeps the developer's answers; the stops of a live workspace come with the hub's details (stop-data-flow).
    private readonly IReviewStopStore? _stops;

    // The cards of the manual cases, which outlive this page.
    private readonly ManualCheckDesk? _checkDesk;

    // What waits in the open workspace, and its card (shared-source decision).
    private readonly WaitPlace _place;

    // The version of the mockup stop that waits, which the 草圖 badge names; null when none waits.
    private int? _waitingMockup;

    public WorkspaceDetailViewModel(
        ForgeHub hub,
        IWorkspaceDetailSource details,
        INavigationService navigation,
        IFolderOpener folders,
        ITerminalLauncher terminal,
        Localizer localizer,
        TimeProvider time,
        IChatPanel? chat = null,
        Func<string, WorkspaceAbandonDialogViewModel>? abandonDialogs = null,
        IMotionPreference? motion = null)
        : this(hub, details, navigation, folders, terminal, localizer, time, chat, abandonDialogs, null, null, motion)
    {
    }

    /// <summary>
    /// The container's constructor: <paramref name="conversations"/> and <paramref name="notifications"/> let the
    /// 規格 tab send its review with the answers of the Open group (open-cards-in-review).
    /// </summary>
    public WorkspaceDetailViewModel(
        ForgeHub hub,
        IWorkspaceDetailSource details,
        INavigationService navigation,
        IFolderOpener folders,
        ITerminalLauncher terminal,
        Localizer localizer,
        TimeProvider time,
        IChatPanel? chat,
        Func<string, WorkspaceAbandonDialogViewModel>? abandonDialogs,
        IConversations? conversations,
        INotificationService? notifications,
        IMotionPreference? motion = null,
        IReviewStore? reviews = null)
        : this(hub, details, navigation, folders, terminal, localizer, time, chat, abandonDialogs, conversations, notifications, motion, null, null, null, reviews)
    {
    }

    /// <summary>
    /// The container's constructor: <paramref name="archive"/> reads a finished workshop, <paramref name="files"/> opens
    /// its archived files, <paramref name="links"/> its PR (finished-design, open-archived-files); <paramref name="reviews"/>
    /// keeps the 規格 review drafts of a live workshop; <paramref name="stops"/> keeps the developer's answers to the lead's
    /// review stops and reads those of a finished workshop, <paramref name="sketches"/> the 草圖 tab's sketches, which <paramref name="renderer"/> draws into
    /// PNGs (review-files, handoff-format), and <paramref name="capture"/> takes what MockupView shows as a sketch's base
    /// (mockup-host).
    /// </summary>
    public WorkspaceDetailViewModel(
        ForgeHub hub,
        IWorkspaceDetailSource details,
        INavigationService navigation,
        IFolderOpener folders,
        ITerminalLauncher terminal,
        Localizer localizer,
        TimeProvider time,
        IChatPanel? chat,
        Func<string, WorkspaceAbandonDialogViewModel>? abandonDialogs,
        IConversations? conversations,
        INotificationService? notifications,
        IMotionPreference? motion,
        IArchiveReader? archive,
        IFileOpener? files,
        ILinkOpener? links,
        IReviewStore? reviews = null,
        IAgentSessions? sessions = null,
        IReviewStopStore? stops = null,
        ISketchStore? sketches = null,
        ISketchRenderer? renderer = null,
        IMockupCapture? capture = null,
        IWorkspaceCloser? closer = null,
        ManualCheckDesk? checkDesk = null,
        QuestionDesk? desk = null,
        IClipboardService? clipboard = null,
        WaitDesk? waits = null,
        IOpenGroup? groups = null)
    {
        _checkDesk = checkDesk;
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(localizer);
        _hub = hub;
        _home = RepositoryHome.Of(hub);
        _details = details;
        _navigation = navigation;
        _folders = folders;
        _terminal = terminal;
        _localizer = localizer;
        _time = time;
        _chat = chat;
        _abandonDialogs = abandonDialogs;
        _notifications = notifications;
        _motion = motion;
        _archive = archive;
        _files = files;
        _links = links;
        _sessions = sessions;
        _closer = closer;
        _stops = stops;
        _waits = waits ?? new WaitDesk(
            hub, sessions, conversations, desk ?? (sessions is null ? null : new QuestionDesk(hub, sessions, time)), folders, localizer, time, checkDesk, reviews, links, clipboard);
        _place = new WaitPlace(_waits, () => Build(_hub.State), text => _notifications?.Show(text));
        _place.PropertyChanged += (_, e) => OnPropertyChanged(e);
        _lastLines = new LastLines(hub, localizer, time);
        Stall = new StallViewModel(WorkingSince, localizer, time);
        Review = new SpecReviewViewModel(hub, reviews, conversations, notifications, chat, localizer, time, stops);
        Review.StopAnswered += (_, _) => ReadStops();
        Review.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SpecReviewViewModel.DraftCount))
            {
                _place.ShowComments(Review.DraftCount);
            }
        };
        WaitCard.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WaitCardViewModel.Item))
            {
                ShowLeft();
            }
        };
        if (chat is not null)
        {
            chat.LeftRequested += (_, _) => WaitCard.RequestFocus();
        }

        Sketch = new SketchTabViewModel(hub, stops, sketches, renderer, conversations, notifications, chat, files, localizer, time, capture);
        Sketch.StopAnswered += (_, _) => ReadStops();
        Sketch.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SketchTabViewModel.DraftCount))
            {
                UpdateSketchBadge();
            }
        };

        OpenFolderText = localizer.Get("wsDetail.openFolder");
        OpenTerminalText = localizer.Get("wsDetail.openTerminal");
        AbandonText = localizer.Get("detail.abandon");
        SummaryTabText = localizer.Get("wsDetail.tab.summary");
        SpecTabText = localizer.Get("wsDetail.tab.spec");
        ChecksTabText = localizer.Get("wsDetail.tab.checks");
        SketchTabText = localizer.Get("wsDetail.tab.sketch");
        LoadingText = localizer.Get("wsDetail.loading");
        GoalTitle = localizer.Get("wsSummary.goal");
        ProgressTitle = localizer.Get("wsSummary.progress");
        SpecGoalTitle = localizer.Get("wsSpec.goal");
        SpecOpenTitle = localizer.Get("wsSummary.open");
        SpecDecisionsTitle = localizer.Get("wsSpec.decisions");
        SpecAcceptanceTitle = localizer.Get("wsSpec.acceptance");
        RecommendedText = localizer.Get("wsSpec.recommended");
        WhyText = localizer.Get("wsSpec.why");
        ManualTitle = localizer.Get("wsChecks.manual");
        AutoTitle = localizer.Get("wsChecks.auto");
        GivenText = localizer.Get("wsChecks.given");
        ReadOnlyText = localizer.Get("finished.readOnly");
        OpenEvidenceText = localizer.Get("finished.openEvidence");
        SourceText = localizer.Get("finished.source");

        // Every change rebuilds the open workspace, so relative times are at most one safety refresh old.
        // Of a conversation the page shows only whether the agent works: its other inputs change nothing here.
        hub.Changed += (_, e) =>
        {
            if (!e.IsConversationOnly)
            {
                var wasListed = _workspace is not null && !IsGone;
                Build(e.State);
                if (wasListed && IsGone && _home.In(e.State) is { Loaded: true })
                {
                    LeaveEnded(_workspace!.Title);
                }
            }
            else
            {
                if (e.Input is ChatEventReceived { Event: AssistantText })
                {
                    _place.UpdateBackgrounds(e.State);
                }

                if (Stall.Text is not null)
                {
                    Stall.Refresh();
                }
            }
        };
    }

    /// <summary>True while this page is the shown page; the shell sets it.</summary>
    public bool IsShown
    {
        get;
        set
        {
            field = value;
            ShowLeft();
            ShowChecks();
            ShowNext();
            if (!value)
            {
                _place.Release();
            }
        }
    }

    /// <summary>‹ 回總覽 or ‹ 回工作區: where <see cref="BackCommand"/> goes (back-to-origin decision).</summary>
    public string BackText => _localizer.Get(Origin is { IsOverview: true } ? "wsDetail.backOverview" : "wsDetail.back");

    /// <summary>下一件等你 opens it; the window switches to its repository first.</summary>
    public event EventHandler<OverviewTarget>? OpenRequested;

    /// <summary>Where the developer came from; null when no row of a list opened the page: 返回 goes to the workspaces then. The shell sets it.</summary>
    internal DetailOrigin? Origin
    {
        get;
        set
        {
            field = value;
            FollowRows();
            OnPropertyChanged(nameof(BackText));
            ShowNext();
        }
    }

    /// <summary>The rows of the workspace list, whose order "next" follows when <see cref="Origin"/> is null.</summary>
    internal InPlaceRows? List
    {
        get;
        set
        {
            field = value;
            FollowRows();
            ShowNext();
        }
    }

    private InPlaceRows? _rows;
    private OverviewTarget? _next;

    /// <summary>"下一件等你：…" (DetailNextWaiting), with the repository when it is another one; null when nothing else waits.</summary>
    [ObservableProperty]
    private string? _nextText;

    /// <summary>"會切換到 …" (DetailNextRepoNote): the next matter is in another repository; null otherwise.</summary>
    [ObservableProperty]
    private string? _nextRepoNote;

    /// <summary>沒有其他事等你 (DetailNextNoneText); null while something does.</summary>
    [ObservableProperty]
    private string? _nextNoneText;

    /// <summary>The open workspace.</summary>
    internal WaitAddress Address => new(_home.Repository ?? string.Empty, WorkspaceId);

    private void FollowRows()
    {
        var rows = Origin?.Rows ?? List;
        if (ReferenceEquals(rows, _rows))
        {
            return;
        }

        _rows?.Settled -= OnRowsSettled;
        _rows = rows;
        _rows?.Settled += OnRowsSettled;
    }

    private void OnRowsSettled(object? sender, EventArgs e) => ShowNext();

    private void ShowNext()
    {
        if (!IsShown || _rows is not { } rows)
        {
            _next = null;
            NextText = NextRepoNote = NextNoneText = null;
            return;
        }

        var next = rows.NextFrom(Address, Origin?.Place);
        var other = next is null || RepositoryPaths.Same(next.Address.Repository, Address.Repository) ? null : NameIn(_hub.State, next.Address.Repository);
        _next = next is null ? null : WorkRowTexts.Target(next.Address.Repository, next.Row);
        NextText = next is null ? null
            : other is null ? _localizer.Format("wsDetail.next", next.Title)
            : _localizer.Format("wsDetail.nextOther", other, next.Title);
        NextRepoNote = other is null ? null : _localizer.Format("wsDetail.nextSwitches", other);
        NextNoneText = next is null ? _localizer.Get("wsDetail.nextNone") : null;
    }

    /// <summary>下一件等你 and F8: only this leaves the page for the next matter (next-waiting decision).</summary>
    [RelayCommand]
    private void OpenNext()
    {
        if (_next is { } next)
        {
            OpenRequested?.Invoke(this, next);
        }
    }

    public string OpenFolderText { get; }

    public string OpenTerminalText { get; }

    /// <summary>放棄 (DetailAbandon).</summary>
    public string AbandonText { get; }

    public string SummaryTabText { get; }

    public string SpecTabText { get; }

    public string ChecksTabText { get; }

    /// <summary>草圖 (DetailTab-Sketch).</summary>
    public string SketchTabText { get; }

    public string LoadingText { get; }

    public string GoalTitle { get; }

    public string ProgressTitle { get; }

    public string SpecGoalTitle { get; }

    public string SpecOpenTitle { get; }

    public string SpecDecisionsTitle { get; }

    public string SpecAcceptanceTitle { get; }

    public string RecommendedText { get; }

    public string WhyText { get; }

    public string ManualTitle { get; }

    public string AutoTitle { get; }

    public string GivenText { get; }

    /// <summary>已結束，唯讀: the end of the result banner's second line.</summary>
    public string ReadOnlyText { get; }

    /// <summary>開啟證據 (CheckEvidenceOpen-&lt;case&gt;).</summary>
    public string OpenEvidenceText { get; }

    /// <summary>The text of a decision's source link (DecisionSource-&lt;name&gt;).</summary>
    public string SourceText { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand), nameof(OpenTerminalCommand), nameof(AbandonCommand))]
    private string? _workspaceId;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _branch = string.Empty;

    [ObservableProperty]
    private string _type = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<PhaseStepViewModel> _phases = [];

    /// <summary>The phase name, the phase bar's automation name.</summary>
    [ObservableProperty]
    private string _phaseText = string.Empty;

    [ObservableProperty]
    private DetailTab _selectedTab;

    /// <summary>"N 待決定" on the 規格 tab; null when no question can be answered now (one-count decision).</summary>
    [ObservableProperty]
    private string? _specBadge;

    /// <summary>
    /// The 規格 tab's review stop badge (DetailBadge-SpecReview): 定稿 for a waiting spec-final stop, "確認 N" for a waiting
    /// spec-mid stop; null when no spec stop waits.
    /// </summary>
    [ObservableProperty]
    private string? _specReviewBadge;

    /// <summary>
    /// The 草圖 tab's badge (DetailBadge-Sketch): "審查 vN" (orange) while a mockup stop waits, else "N 草稿" (gray) for the
    /// drafts with content; null otherwise.
    /// </summary>
    [ObservableProperty]
    private string? _sketchBadge;

    /// <summary>True while <see cref="SketchBadge"/> is 審查 vN (orange); N 草稿 is gray.</summary>
    [ObservableProperty]
    private bool _hasSketchReview;

    /// <summary>The manual cases of a live workspace as cards to judge; null for a finished one.</summary>
    [ObservableProperty]
    private ManualChecksViewModel? _manualChecks;

    // The checks whose cards are in sight: the 驗收 tab of this page while it is shown.
    private ManualChecksViewModel? _checksInSight;

    /// <summary>"N 等你檢查" on the 驗收 tab; null when no manual case waits.</summary>
    [ObservableProperty]
    private string? _checksWaitingBadge;

    /// <summary>"N 不通過" on the 驗收 tab; null when no case failed at HEAD.</summary>
    [ObservableProperty]
    private string? _checksFailedBadge;

    /// <summary>"3/8", how many cases passed, beside 驗收; null without cases.</summary>
    [ObservableProperty]
    private string? _checksCountText;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string? _errorText;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand), nameof(OpenTerminalCommand), nameof(AbandonCommand))]
    private bool _isGone;

    [ObservableProperty]
    private string? _goneText;

    [ObservableProperty]
    private string _goal = string.Empty;

    /// <summary>What must not be missed; null when there is nothing (DetailExceptions).</summary>
    [ObservableProperty]
    private DetailExceptionsViewModel? _exceptions;

    /// <summary>第 N 步，共 M 步 (DetailProgressText); null without steps.</summary>
    [ObservableProperty]
    private string? _progressText;

    /// <summary>Every step; they show while <see cref="AreStepsShown"/>.</summary>
    [ObservableProperty]
    private IReadOnlyList<ProgressLineViewModel> _progress = [];

    /// <summary>True after 看完整步驟, until another workspace opens.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StepsToggleText))]
    private bool _areStepsShown;

    /// <summary>看完整步驟 or 收起步驟 (DetailStepsToggle).</summary>
    public string StepsToggleText => _localizer.Get(AreStepsShown ? "wsProgress.hide" : "wsProgress.show");

    [RelayCommand]
    private void ToggleSteps() => AreStepsShown = !AreStepsShown;

    [ObservableProperty]
    private IReadOnlyList<OpenCardViewModel> _openCards = [];

    /// <summary>
    /// The 規格 tab's Open section: the decision group of this workspace, locked entries included (open-group-shared);
    /// null while nothing is shown.
    /// </summary>
    public DecisionGroupViewModel? OpenGroup => _place.OpenGroup;

    [ObservableProperty]
    private IReadOnlyList<DecisionItemViewModel> _decisions = [];

    [ObservableProperty]
    private IReadOnlyList<CaseItemViewModel> _cases = [];

    [ObservableProperty]
    private IReadOnlyList<CheckCaseViewModel> _manualCases = [];

    [ObservableProperty]
    private IReadOnlyList<CheckCaseViewModel> _autoCases = [];

    /// <summary>The 驗收 tab's hint before the manual cases can be judged; null from phase verify on (manual-phases decision).</summary>
    [ObservableProperty]
    private string? _checksHint;

    /// <summary>The status banner; null before the details are read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPulseEnabled), nameof(HasSummary))]
    private BannerViewModel? _banner;

    /// <summary>
    /// True once the 概要 content is built: a live workspace has its status banner, a finished one its result banner;
    /// false while the details are read or after a failed read.
    /// </summary>
    public bool HasSummary => Banner is not null || Result is not null;

    /// <summary>True while the banner is running and Windows plays animations: the current Progress row pulses.</summary>
    public bool IsPulseEnabled => Banner?.State == BannerState.Running && (_motion?.AnimationsEnabled ?? true);

    /// <summary>
    /// The prompts the workspace's app session waits on, oldest first (card-place, card-scope,
    /// permission-in-workshop); empty for a finished workshop.
    /// </summary>
    public ObservableCollection<AgentCardViewModel> AgentCards => _place.AgentCards;

    /// <summary>The questions that were cancelled with an answer begun, until 關閉 (cancelled-leaves).</summary>
    public ObservableCollection<CancelledQuestionsViewModel> CancelledCards => _place.CancelledCards;

    /// <summary>The card in the place of the banner, which shows one of what waits (one-place-card).</summary>
    public WaitCardViewModel WaitCard => _place.WaitCard;

    /// <summary>
    /// The agent's last sentence (DetailLastLineButton), while it works and after the developer stopped it or said 不用處理
    /// (paused-and-idle decision); null otherwise.
    /// </summary>
    [ObservableProperty]
    private LastLineViewModel? _lastLine;

    /// <summary>N 分鐘沒有動靜 of the agent at work (DetailStallText).</summary>
    public StallViewModel Stall { get; }

    /// <summary>The PR or MR to merge, while the agent waits for that or works on it; null otherwise.</summary>
    [ObservableProperty]
    private OpenPullRequestViewModel? _pullRequest;

    /// <summary>The receipt of the session's last answered question, until its next prompt; null otherwise.</summary>
    public ReceiptViewModel? Receipt => _place.Receipt;

    /// <summary>
    /// 開始驗收 or 到驗收 ran: the view scrolls to this card of 驗收 and focuses it, or to the line about the lead when it is
    /// null (start-button decision).
    /// </summary>
    public event EventHandler<ManualCheckCardViewModel?>? FocusCheckRequested;

    /// <summary>The banner's button: opens its tab or the conversation.</summary>
    [RelayCommand]
    private void RunBannerAction()
    {
        if (Banner?.ActionStop is ReviewStopKind.Mockup)
        {
            // 看 mockup: the waiting version on 草圖, with the focus on 接受.
            SelectedTab = DetailTab.Sketch;
            Sketch.ShowWaiting();
        }
        else if (Banner?.ActionStop is ReviewStopKind.SpecFinal or ReviewStopKind.SpecMid)
        {
            // 到規格 of a spec stop: the first item to check comes into view.
            SelectedTab = DetailTab.Spec;
            Review.GoToStop();
        }
        else if (Banner?.ActionTab is { } tab)
        {
            SelectedTab = tab;
            if (tab == DetailTab.Checks && ManualChecks is { } checks)
            {
                FocusCheckRequested?.Invoke(this, checks.FirstOpen);
            }
        }
        else if (Banner?.ActionFocus is { } focus)
        {
            ShowConversation(focus);
        }
    }

    /// <summary>DetailLastLineButton: the conversation that the line is from.</summary>
    [RelayCommand]
    private void OpenLastLine() => ShowConversation(ChatFocus.None);

    private void ShowConversation(ChatFocus focus)
    {
        if (Banner?.ActionSession is not { } visitor)
        {
            ShowChat(focus);
        }
        else if (_home.IsCurrent)
        {
            // This workspace may have a conversation of its own that is not the one at work here.
            _chat?.ShowSession(visitor);
        }
    }

    /// <summary>The confirmation of 收尾; null when the page does not ask.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirmingClose))]
    private CloseStrip? _closeStrip;

    /// <summary>True between 收尾 of the banner and its answer.</summary>
    public bool IsConfirmingClose => CloseStrip is not null;

    /// <summary>無法收尾：… (DetailCloseError); null otherwise.</summary>
    [ObservableProperty]
    private string? _closeError;

    /// <summary>無法重新啟動 agent：… (DetailRestartError); null otherwise.</summary>
    [ObservableProperty]
    private string? _restartError;

    /// <summary>The name of the workspace's repository (DetailRepo); null without a group.</summary>
    [ObservableProperty]
    private string? _repositoryText;

    /// <summary>True while the failed agent starts again: its button is off.</summary>
    [ObservableProperty]
    private bool _isRestarting;

    // What was begun on 收尾 of the shown workspace, and the close that runs, also after another workspace was opened.
    private CloseFlow? _close;
    private CloseFlow? _closing;

    /// <summary>收尾 (DetailClose).</summary>
    public string CloseLabel => _localizer.Get("inbox.close.button");

    public string CloseCancelLabel => _localizer.Get("inbox.close.cancel");

    /// <summary>重試 (DetailCloseRetry).</summary>
    public string CloseRetryLabel => _localizer.Get("inbox.close.retry");

    /// <summary>What the failed agent left behind (DetailFailure); null while the agent has not failed.</summary>
    public FailureOutputViewModel? Failure => _place.Failure;

    /// <summary>重新啟動 agent (DetailRestart).</summary>
    public string RestartLabel => _localizer.Get("inbox.failed.restart");

    /// <summary>不用處理 (DetailDismiss).</summary>
    public string DismissLabel => _localizer.Get("inbox.failed.dismiss");

    /// <summary>DetailClose: reads the uncommitted files and asks for the confirmation.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task AskCloseAsync()
    {
        if (_closer is null || _workspace is not { } workspace || Banner is not { CanClose: true } || _close is { IsClosing: true })
        {
            return Task.CompletedTask;
        }

        var target = new CloseTarget(_home.Repository, workspace.Id, workspace.Path, Title, _detail?.Req?.Frontmatter.GetValueOrDefault("base"));
        _close = new CloseFlow(_closer, _localizer, _notifications, target, ShowClose);
        return _close.AskAsync();
    }

    /// <summary>DetailCloseRetry: reads the uncommitted files again.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RetryCloseAsync() => AskCloseAsync();

    /// <summary>DetailCloseCancel.</summary>
    [RelayCommand]
    private void CancelClose()
    {
        if (_close is { IsClosing: false })
        {
            _close = null;
            ShowClose();
        }
    }

    /// <summary>
    /// DetailCloseConfirm and DetailCloseDiscard: closes the workspace in its own repository, then the page goes back to
    /// the list. One close of the page runs at a time.
    /// </summary>
    [RelayCommand]
    private async Task ConfirmCloseAsync()
    {
        if (_close is not { } close || Banner is not { CanClose: true } || _closing is not null)
        {
            return;
        }

        _closing = close;
        try
        {
            await close.ConfirmAsync().ConfigureAwait(true);
        }
        finally
        {
            _closing = null;
        }
    }

    // A close belongs to one workspace; another one that is shown meanwhile does not take part in it.
    private void ShowClose()
    {
        CloseStrip = _close?.Strip;
        CloseError = _close?.Error;
    }

    /// <summary>DetailRestart: starts the failed agent again.</summary>
    [RelayCommand]
    private async Task RestartAgentAsync()
    {
        if (_sessions is null || FailedSession() is not { } session)
        {
            return;
        }

        var home = _home;
        RestartError = null;
        IsRestarting = true;
        string? error = null;
        try
        {
            await _sessions.RestartAsync(session).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            error = ex.Message;
        }

        // Another workspace opened meanwhile: its page has nothing to do with this agent.
        if (ReferenceEquals(home, _home))
        {
            IsRestarting = false;
            RestartError = error is null ? null : _localizer.Format("inbox.failed.restartError", error);
        }
    }

    /// <summary>What the agent said when it stopped, with the reply box; null when the banner is not about a stop.</summary>
    public PausedAgentViewModel? Paused => _place.Paused;

    /// <summary>無法送出：… (DetailResendError), or the question before a send beside another agent; null otherwise.</summary>
    [ObservableProperty]
    private string? _resendError;

    /// <summary>True while another agent works there and the next press of 再送一次 sends anyway.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResendLabel))]
    private bool _isConfirmingResend;

    /// <summary>再送一次, or 仍要送出 beside another agent (DetailResend).</summary>
    public string ResendLabel => _localizer.Get(IsConfirmingResend ? "inbox.confirm.send" : "wsSummary.now.resend");

    /// <summary>DetailResend: sends the answers that the agent did not take again (resend-scope decision).</summary>
    [RelayCommand]
    private async Task ResendAnswersAsync()
    {
        if (OpenGroup is not { } group || group.NotTaken() is not { Count: > 0 } answers)
        {
            return;
        }

        if (!IsConfirmingResend && _place.OtherAgentQuestion() is { } question)
        {
            ResendError = question;
            IsConfirmingResend = true;
            return;
        }

        IsConfirmingResend = false;
        ResendError = null;
        var (home, id) = (_home, group.WorkspaceId);
        var text = string.Join('\n', [_localizer.Get("review.send.answers"), .. group.LinesOf(answers)]);
        var texts = group.TextsOf(answers);
        var error = await _waits.SendAsync(home, id, text).ConfigureAwait(true);
        if (error is null)
        {
            _hub.Apply(new DraftSent(id, answers, _time.GetUtcNow()) { Repository = home.Repository, Texts = texts });
        }
        else if (IsOpen(home, id))
        {
            ResendError = error;
        }
        else
        {
            _notifications?.Show(error);
        }
    }

    private bool IsOpen(RepositoryHome home, string id) =>
        !IsFinished && string.Equals(WorkspaceId, id, StringComparison.Ordinal) && RepositoryPaths.Same(home.Repository, _home.Repository);

    // pr-link-source: the PR of the last card stays at hand while the agent changes it.
    private void ShowPullRequest(HubState state, WorkspaceInfo workspace, WorkspaceAttention attention)
    {
        var isWaiting = attention.Rule == AttentionRule.PrOpen;
        var isChanged = attention.Rule == AttentionRule.Working && IsInPr(workspace) && !state.Merged.Contains(workspace.Id, StringComparer.Ordinal);
        if (attention.PullRequest is not { } card || !(isWaiting || isChanged))
        {
            PullRequest = null;
            return;
        }

        var shown = PullRequest ?? new OpenPullRequestViewModel(_localizer, _links, _place.OtherAgentQuestion, _place.SenderTo(workspace.Id));
        shown.Show(card, isWaiting, WorkspaceSessions.Find(state, workspace.Id) is { State: AgentSessionState.Running });
        PullRequest = shown;
    }

    private static bool IsInPr(WorkspaceInfo workspace) => string.Equals(workspace.Phase, "pr", StringComparison.OrdinalIgnoreCase);

    // When the agent at work last did anything (stall-source decision); null while none is.
    private DateTimeOffset? WorkingSince() =>
        !IsFinished && !IsGone && _workspace is { } workspace && _home.State is { } state
        && WorkspaceAttention.Of(state, workspace, _detail) is { Rule: AttentionRule.Working, Status.At: var at }
            ? at
            : null;

    private void ShowLastLine(LastLineViewModel? line)
    {
        LastLine = line;
        _lastLines.KeepOnly([line]);
    }

    /// <summary>DetailDismiss: the failure, or this one stop of the agent, needs nothing (paused-dismiss decision).</summary>
    [RelayCommand]
    private void DismissFailure()
    {
        if (FailedSession() is { } session)
        {
            _hub.Apply(new AgentFailureDismissed(session, _time.GetUtcNow()));
        }
        else if (Banner is { State: BannerState.Paused } && WorkspaceId is { } id && _home.State is { } state && WorkspaceSessions.Find(state, id) is { } stopped)
        {
            _place.ForgetReply();
            _hub.Apply(new AgentPauseDismissed(stopped.SessionId, _time.GetUtcNow()));
        }
    }

    private Guid? FailedSession() =>
        !IsFinished && WorkspaceId is { } id && _home.State is { } state && WorkspaceSessions.Find(state, id) is { State: AgentSessionState.Failed } session
            ? session.SessionId
            : null;

    // Another page starts without what was begun on the one before.
    private void ResetActions()
    {
        PullRequest = null;
        RestartError = ResendError = null;
        IsRestarting = IsConfirmingResend = false;
        _close = _closing is { Target: var closing } && closing.Id == WorkspaceId && RepositoryPaths.Same(closing.Repository, _home.Repository) ? _closing : null;
        ShowClose();
    }

    /// <summary>The open 放棄 confirmation (DetailAbandonDialog); null when none is open.</summary>
    [ObservableProperty]
    private WorkspaceAbandonDialogViewModel? _abandonDialog;

    /// <summary>True while a finished workshop of the archive is shown: read-only, no chat, no workspace actions.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand), nameof(OpenTerminalCommand), nameof(AbandonCommand))]
    private bool _isFinished;

    /// <summary>"開啟 PR #n ↗" (DetailOpenPr); null without a PR.</summary>
    [ObservableProperty]
    private string? _openPrText;

    /// <summary>The result banner of the finished workshop; null for a live one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSummary))]
    private FinishedResultViewModel? _result;

    /// <summary>The 驗收 tab's note for an archive without results (ChecksArchiveNote); null otherwise.</summary>
    [ObservableProperty]
    private string? _archiveNoteText;

    /// <summary>
    /// Shows a finished workshop: navigates here, runs <c>archive show</c>, and builds the read-only page. Never throws:
    /// a failed read shows as <see cref="ErrorText"/>. The await stays on the UI thread.
    /// </summary>
    public async Task OpenFinishedAsync(string taskId)
    {
        ArgumentException.ThrowIfNullOrEmpty(taskId);
        _place.Release();
        _home = RepositoryHome.Of(_hub);
        _workspace = null;
        _detail = null;
        AreStepsShown = false;
        if (AbandonDialog is { IsBusy: false })
        {
            AbandonDialog = null;
        }

        // The chat panel does not follow: the session of a finished workshop is gone.
        IsFinished = true;
        Result = null;
        ArchiveNoteText = OpenPrText = null;
        WorkspaceId = taskId;
        ResetActions();
        IsGone = false;
        GoneText = ErrorText = null;
        BuildHeader(null);
        ClearContent();
        _place.Close();
        IsLoading = true;
        SelectedTab = DetailTab.Summary;
        ShowChecks();
        _navigation.NavigateTo<WorkspaceDetailViewModel>();
        ShowNext();

        if (_archive is null)
        {
            IsLoading = false;
            return;
        }

        // The archive answers for the repository opened last, so both are asked before another one may be opened.
        var home = _home;
        var folder = _archive.FolderOf(taskId);
        var shown = home.Repository is { } repository ? await _archive.ShowAsync(repository, taskId) : await _archive.ShowAsync(taskId);
        if (!ReferenceEquals(home, _home) || !IsFinished || !string.Equals(WorkspaceId, taskId, StringComparison.Ordinal))
        {
            // Another page opened while the archive was read.
            return;
        }

        IsLoading = false;
        if (shown.Status != CliStatus.Ok)
        {
            ErrorText = shown.Status == CliStatus.TooOld
                ? _localizer.Get("finished.tooOld")
                : _localizer.Format("wsDetail.error", shown.Message);
            return;
        }

        BuildFinished(shown.Value!, folder);
    }

    public void OpenFinished(string taskId) => _ = OpenFinishedAsync(taskId);

    /// <summary>DetailOpenPr: the finished workshop's PR in the browser.</summary>
    [RelayCommand]
    private void OpenPr()
    {
        if (Result?.PrUrl is { } url)
        {
            _links?.Open(url);
        }
    }

    /// <summary>CheckEvidenceOpen-&lt;case&gt;: the archived evidence in its default program.</summary>
    [RelayCommand]
    private void OpenEvidence(CheckCaseViewModel item)
    {
        if (item?.EvidencePath is { } path)
        {
            _files?.Open(path);
        }
    }

    /// <summary>DecisionSource-&lt;name&gt;: the archived meeting record in its default program.</summary>
    [RelayCommand]
    private void OpenSource(DecisionItemViewModel item)
    {
        if (item?.SourcePath is { } path)
        {
            _files?.Open(path);
        }
    }

    // The read-only page of a finished workshop from its archive: the live page's sections with the archived req and
    // results, the result banner instead of the status banner, and no Open group to answer (finished-design).
    private void BuildFinished(ArchivedTaskDetail archived, string? folder)
    {
        var task = archived.Workspace;
        var req = archived.Req;
        var abandoned = WorkspacesViewModel.IsAbandoned(task.Status);
        var phase = req.Frontmatter.GetValueOrDefault("phase") ?? string.Empty;

        Title = task.Title;
        Branch = task.Branch ?? string.Empty;
        Type = task.Type;
        PhaseText = WorkspacesViewModel.PhaseName(_localizer, phase);

        // Merged or released: every phase done; abandoned: the bar stops at the req's phase (abandoned-stop-point).
        var segments = abandoned ? WorkspacesViewModel.Segments(phase) : [.. WorkspacesViewModel.Phases.Select(_ => PhaseSegment.Done)];
        Phases = PhaseSteps(segments);

        var closed = task.Closed ?? task.Started;
        var span = WorkspacesViewModel.Span(_localizer, task.Started, task.Closed);
        Result = new FinishedResultViewModel(
            task.Status,
            WorkspacesViewModel.ResultText(_localizer, task.Status),
            !abandoned,
            closed is { } at ? WorkspacesViewModel.ClosedDay(_localizer, _time, at) : string.Empty,
            task.Started is { } started && span is not null
                ? _localizer.Format("finished.started", WorkspacesViewModel.Local(_time, started).ToString("MM/dd HH:mm", CultureInfo.InvariantCulture), span)
                : null,
            abandoned && !string.IsNullOrWhiteSpace(task.Reason) ? _localizer.Format("finished.reason", task.Reason) : null,
            abandoned && phase.Length > 0 ? _localizer.Format("finished.stopped", PhaseText) : null,
            string.IsNullOrWhiteSpace(task.Pr) ? null : task.Pr);
        OpenPrText = Result.PrUrl is null ? null : _localizer.Format("finished.openPrButton", WorkspacesViewModel.PrNumber(Result.PrUrl)!);

        var checks = ArchivedChecks(req, archived.Verify, folder);
        // Nothing waits for the developer: Open entries left at abandon can no longer be answered.
        SpecBadge = ChecksWaitingBadge = null;
        SpecReviewBadge = SketchBadge = null;
        _waitingMockup = null;
        Sketch.ShowFinished(
            task.Id,
            folder,
            folder is null ? [] : _stops?.ReadStops(folder) ?? [],
            folder is null ? [] : _stops?.ReadAnswers(folder) ?? []);
        SumUpChecks(checks, req);
        ChecksHint = null;
        // Without results: the no-results note; an abandoned one's results are its last before it was dropped.
        ArchiveNoteText = archived.Verify is null ? _localizer.Get("finished.archiveNote")
            : abandoned ? _localizer.Get("finished.archiveNote.abandoned")
            : null;

        Banner = null;
        Goal = req.Goal;
        ProgressText = ProgressTexts.Line(_localizer, req.Progress, isMerged: !abandoned, isAbandoned: abandoned);
        Progress = ProgressTexts.Lines(req.Progress, abandoned ? _localizer.Get("finished.progress.stopped") : null);

        // Open entries left at abandon: read-only cards, nothing to submit.
        OpenCards = [.. req.Open.Select(o => OpenCard(o, req.Open) with { IsLocked = true, LockedText = _localizer.Get("finished.locked") })];
        Decisions = [.. req.Decisions.Select(d => new DecisionItemViewModel(d.Name, d.Decision ?? string.Empty, d.Why, d.By)
        {
            SourcePath = d.Source?.Thread is { Length: > 0 } thread && folder is not null ? Path.Combine(folder, "meetings", thread + ".md") : null,
        })];
        Cases = [.. req.Acceptance.Select(c => new CaseItemViewModel(c.Id, c.Level, c.Given, Numbered(c.Steps), c.Evidence))];
        ManualCases = [.. checks.Where(c => WorkspaceAttention.IsManual(c.Level))];
        AutoCases = [.. checks.Where(c => !WorkspaceAttention.IsManual(c.Level))];
    }

    // Each case with its result as the archive recorded it: no HEAD to compare with, so a PASS is 通過 (archived-evidence).
    private List<CheckCaseViewModel> ArchivedChecks(ReqView req, VerifyList? verify, string? folder)
    {
        var results = new Dictionary<string, CaseVerification>(StringComparer.Ordinal);
        foreach (var verification in verify?.Cases ?? [])
        {
            results.TryAdd(verification.Id, verification);
        }

        return [.. req.Acceptance.Select(item =>
        {
            var verification = results.GetValueOrDefault(item.Id);
            var latest = verification?.Latest;
            var result = latest?.Result switch
            {
                null => CaseResult.NotRun,
                "PASS" or "PASS+NOTES" => CaseResult.Pass,
                "FAIL" => CaseResult.Fail,
                _ => CaseResult.Inconclusive,
            };
            var text = result switch
            {
                CaseResult.Pass => _localizer.Get("wsChecks.result.pass"),
                CaseResult.Fail => _localizer.Get("wsChecks.result.fail"),
                CaseResult.Inconclusive => _localizer.Get("wsChecks.result.inconclusive"),
                _ => _localizer.Get("finished.noResult"),
            };
            return new CheckCaseViewModel(
                item.Id,
                item.Level ?? verification?.Level,
                result,
                text,
                latest is null ? null : _localizer.Format(
                    "finished.by",
                    latest.By,
                    latest.Commit[..Math.Min(7, latest.Commit.Length)],
                    WorkspacesViewModel.Local(_time, latest.RecordedAt).ToString("MM/dd HH:mm", CultureInfo.InvariantCulture)),
                latest?.Note,
                null,
                [],
                item.Evidence)
            {
                EvidencePath = InArchive(folder, latest?.Evidence),
            };
        })];
    }

    // An archived path resolves against the task's archive folder; an absolute path stays as it is (archive-seams).
    private static string? InArchive(string? folder, string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var native = path.Replace('/', Path.DirectorySeparatorChar);
        return Path.IsPathRooted(native) ? native : folder is null ? null : Path.Combine(folder, native);
    }

    /// <summary>Shows the workspace: picks the first tab by phase, asks for fresh details, and navigates here.</summary>
    public void Open(string workspaceId) => OpenAt(workspaceId, null);

    /// <inheritdoc />
    public void Open(string workspaceId, DetailTab tab) => OpenAt(workspaceId, tab);

    private void OpenAt(string workspaceId, DetailTab? tab)
    {
        ArgumentNullException.ThrowIfNull(workspaceId);
        _place.Release();
        var home = RepositoryHome.Of(_hub);
        _place.Open(home, workspaceId);
        IsFinished = false;
        Result = null;
        ArchiveNoteText = OpenPrText = null;
        _hasLeft = false;
        _home = home;
        _workspace = null;
        _detail = null;
        AreStepsShown = false;

        // A confirmation left open belongs to the workspace shown before; one that runs finishes on its own.
        if (AbandonDialog is { IsBusy: false })
        {
            AbandonDialog = null;
        }

        WorkspaceId = workspaceId;
        ResetActions();
        Build(_hub.State);
        SelectedTab = FirstTab(tab);
        ShowChecks();

        // The source never throws: a failed read reaches the hub as DetailsFailed and shows as ErrorText.
        _ = _details.RefreshDetailAsync(workspaceId);
        _chat?.Follow(workspaceId);
        _navigation.NavigateTo<WorkspaceDetailViewModel>();
        ShowNext();
    }

    // first-tab-when-waiting: the card shows whole on 概要. The Open entries of a row are on it too, so the row's 規格 is not
    // where they are answered any more; a prompt is known before the details are read.
    private DetailTab FirstTab(DetailTab? asked) => asked switch
    {
        DetailTab.Spec when WaitCard.Item is OpenAnswersViewModel => DetailTab.Summary,
        { } tab => tab,
        null when WaitCard.Item is not null || (_workspace is { } shown && _home.State is { } state && WorkspaceAttention.Of(state, shown, _detail).Prompt is not null) =>
            DetailTab.Summary,
        null => _workspace?.Phase switch
        {
            "spec" => DetailTab.Spec,
            VerifyPhase => DetailTab.Checks,
            _ => DetailTab.Summary,
        },
    };

    // open-page-of-deleted-workspace: the shown page goes to the list and says why. An abandon that runs in the dialog does
    // both itself (one-notice-per-delete).
    private void LeaveEnded(string title)
    {
        if (!IsShown || _hasLeft)
        {
            return;
        }

        _hasLeft = true;
        if (AbandonDialog is { IsBusy: true })
        {
            return;
        }

        AbandonDialog = null;
        _navigation.NavigateTo<WorkspacesViewModel>();

        // A close that this page runs says itself that it is done.
        if (_close is not { IsClosing: true })
        {
            _notifications?.Show(_localizer.Format("wsDetail.ended", title));
        }
    }

    [RelayCommand]
    private void Back()
    {
        Origin?.Rows.Return(Origin.Place);
        if (Origin is { IsOverview: true })
        {
            _navigation.NavigateTo<OverviewViewModel>();
        }
        else
        {
            _navigation.NavigateTo<WorkspacesViewModel>();
        }
    }

    [RelayCommand]
    private void SelectTab(DetailTab tab) => SelectedTab = tab;

    private void ShowChat(ChatFocus focus)
    {
        if (WorkspaceId is { } id && _home.IsCurrent)
        {
            _chat?.Show(id, focus);
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseWorktree))]
    private void OpenFolder()
    {
        if (_workspace is { } workspace)
        {
            _folders.Open(workspace.Path);
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseWorktree))]
    private void OpenTerminal()
    {
        if (_workspace is { } workspace)
        {
            _terminal.Open([], workspace.Path);
        }
    }

    /// <summary>放棄: opens the confirmation for the open workspace and starts reading what would be lost.</summary>
    [RelayCommand(CanExecute = nameof(CanUseWorktree))]
    private void Abandon()
    {
        if (_abandonDialogs is null || WorkspaceId is not { } id)
        {
            return;
        }

        var dialog = _abandonDialogs(id);
        AbandonDialog = dialog;

        // ReadAsync never throws: a failed read shows in the dialog with 重試.
        _ = dialog.ReadAsync();
    }

    private bool CanUseWorktree() => WorkspaceId is not null && !IsGone && !IsFinished;

    // Rebuilds the page from the snapshot; the selected tab stays (page-lifetime decision).
    private void Build(HubState current)
    {
        // A finished workshop is built once from its archive; the live state does not touch it.
        if (IsFinished || WorkspaceId is not { } id)
        {
            return;
        }

        // The page shows the workspace it was opened for, also while the developer is in another repository of the group.
        var home = _home.In(current);
        var state = home ?? current;
        var listed = home?.Workspaces.FirstOrDefault(w => string.Equals(w.Id, id, StringComparison.Ordinal));
        if (listed is not null)
        {
            _workspace = listed;
            _detail = state.Details.GetValueOrDefault(id);
        }

        var attention = _workspace is null ? null : WorkspaceAttention.Of(state, _workspace, _detail);
        IsGone = listed is null;
        GoneText = IsGone ? _localizer.Get("wsDetail.gone") : null;
        BuildHeader(_workspace);

        var req = _detail?.Req;
        IsLoading = req is null && _detail?.Error is null && !IsGone;
        // Once the workspace has ended, the gone line says why; a read that failed on its deleted worktree would
        // blame the CLI instead.
        ErrorText = !IsGone && _detail?.Error is { } error ? _localizer.Format("wsDetail.error", error) : null;
        if (_workspace is not { } workspace || attention is null || req is null)
        {
            ClearContent();
            return;
        }

        var checks = Checks(workspace.Phase, req, _detail?.Verify);
        var waiting = checks.Count(c => c.Result == CaseResult.WaitingForYou);
        var open = attention.UnlockedOpen;
        SpecBadge = open > 0 ? _localizer.Format("wsDetail.badge.open", open) : null;
        ChecksWaitingBadge = waiting > 0 ? _localizer.Format("wsDetail.badge.waiting", waiting) : null;
        SumUpChecks(checks, req);

        // review-stop, spec-review-stop: at most one mockup version and one spec stop wait (newest-stop-waits).
        var detail = _detail!;
        var (mockupStop, specStop) = (attention.MockupStop, attention.SpecStop);
        SpecReviewBadge = specStop is null ? null
            : specStop.Kind == ReviewStopKind.SpecFinal ? _localizer.Get("specStop.badge.final")
            : _localizer.Format("specStop.badge.mid", attention.LowConfidence);
        Sketch.Update(state, workspace, detail.Stops, detail.StopAnswers);
        _waitingMockup = mockupStop is null ? null : mockupStop.Version ?? 0;
        UpdateSketchBadge();

        _place.Update(state, workspace, attention, req, Review.DraftCount);
        Banner = BannerOf(state, workspace, attention, req);
        ShowPullRequest(state, workspace, attention);
        ShowLastLine(attention.Rule is AttentionRule.Working or AttentionRule.Idle ? _lastLines.Of(state, workspace.Id, attention.Status) : null);
        Stall.Refresh();
        if (Banner.NotTakenText is null)
        {
            ResendError = null;
            IsConfirmingResend = false;
        }

        if (!Banner.CanClose && _close is { IsClosing: false })
        {
            _close = null;
            ShowClose();
        }

        if (!Banner.CanRestart)
        {
            RestartError = null;
        }

        Goal = req.Goal;
        ProgressText = ProgressTexts.Line(_localizer, req.Progress);
        Progress = ProgressTexts.Lines(req.Progress, CurrentLineText(Banner.State));
        OpenCards = [.. req.Open.Select(o => OpenCard(o, req.Open))];
        // The 規格 tab keeps showing the newest spec stop after its answer (its green or gray state).
        var shownSpec = ReviewStops.NewestSpec(detail.Stops);
        Review.Update(state, workspace, detail, req, OpenGroup, shownSpec, shownSpec is null ? null : ReviewStops.AnswerOf(shownSpec, detail.StopAnswers));
        Decisions = [.. req.Decisions.Select(d => new DecisionItemViewModel(d.Name, d.Decision ?? string.Empty, d.Why, d.By))];
        Cases = [.. req.Acceptance.Select(c => new CaseItemViewModel(c.Id, c.Level, c.Given, Numbered(c.Steps), c.Evidence))];
        ManualCases = [.. checks.Where(c => WorkspaceAttention.IsManual(c.Level))];
        AutoCases = [.. checks.Where(c => !WorkspaceAttention.IsManual(c.Level))];
        ChecksHint = WorkspaceAttention.HasVerificationStarted(workspace.Phase) ? null : _localizer.Format("wsChecks.hint", workspace.Phase);
    }

    // The failed cases and the skipped steps, and how many cases passed, of a live workspace and a finished one alike.
    private void SumUpChecks(IReadOnlyList<CheckCaseViewModel> checks, ReqView req)
    {
        var failed = checks.Count(c => c.Result == CaseResult.Fail);
        ChecksFailedBadge = failed > 0 ? _localizer.Format("wsDetail.badge.failed", failed) : null;
        ChecksCountText = checks.Count > 0 ? $"{checks.Count(c => c.Result == CaseResult.Pass)}/{checks.Count}" : null;
        Exceptions = DetailExceptionsViewModel.Of(_localizer, checks, req.Progress);
    }

    private IReadOnlyList<PhaseStepViewModel> PhaseSteps(IReadOnlyList<PhaseSegment> segments) =>
        [.. WorkspacesViewModel.Phases.Select((phase, k) => new PhaseStepViewModel(phase, WorkspacesViewModel.PhaseName(_localizer, phase), segments[k]))];

    private void BuildHeader(WorkspaceInfo? workspace)
    {
        RepositoryText = NameIn(_hub.State, _home.Repository);
        if (workspace is null)
        {
            Title = Branch = Type = PhaseText = string.Empty;
            Phases = [];
            return;
        }

        Title = workspace.Title;
        Branch = workspace.Branch;
        Type = workspace.Type;
        PhaseText = WorkspacesViewModel.PhaseName(_localizer, workspace.Phase);
        var segments = WorkspacesViewModel.Segments(workspace.Phase);
        Phases = PhaseSteps(segments);
    }

    // Only a group has repositories to tell apart; the names are the same as on the lists.
    private static string? NameIn(HubState state, string? repository)
    {
        if (repository is not { } home || state.RepositoryPath is not { } current || state.Others.Count == 0)
        {
            return null;
        }

        List<string> folders = [current, .. state.Others.Keys];
        var at = folders.FindIndex(f => RepositoryPaths.Same(f, home));
        return at < 0 ? RepositoryNames.Of(home) : RepositoryNames.Keys(folders)[at];
    }

    // The app wrote an answer: the stops go to the hub, so that every page follows at once and not with the watcher's read.
    private void ReadStops()
    {
        if (_stops is not null && _workspace is { } workspace)
        {
            _hub.Apply(new ReviewStopsRead(workspace.Id, _stops.ReadStops(workspace.Path), _stops.ReadAnswers(workspace.Path), _time.GetUtcNow())
            {
                Repository = _home.Repository,
            });
        }
    }

    // DetailBadge-Sketch: "審查 vN" while a mockup stop waits, else "N 草稿" for the drafts with something drawn.
    private void UpdateSketchBadge()
    {
        HasSketchReview = !IsFinished && _waitingMockup is not null;
        SketchBadge = IsFinished ? null
            : _waitingMockup is { } version ? _localizer.Format("sketch.badge.review", version)
            : Sketch.DraftCount > 0 ? _localizer.Format("sketch.badge.drafts", Sketch.DraftCount)
            : null;
    }

    // Leaving 草圖 brings back the header and the chat panel that 放大畫面 folded.
    partial void OnSelectedTabChanged(DetailTab value)
    {
        if (value != DetailTab.Sketch && Sketch.IsFocusMode)
        {
            Sketch.ToggleFocusCommand.Execute(null);
        }

        WaitCard.IsOnSummary = value == DetailTab.Summary;
        ShowChecks();
    }

    // The cards of the workspace the page shows, and whether they are in sight: leaving them, for another tab, page or
    // workspace alike, writes a pending 通過 at once (leave-scope decision).
    private void ShowChecks()
    {
        ManualChecks = !IsFinished && WorkspaceId is { } id ? _checkDesk?.For(_home.Repository, id) : null;
        var inSight = IsShown && SelectedTab == DetailTab.Checks ? ManualChecks : null;
        if (ReferenceEquals(inSight, _checksInSight))
        {
            return;
        }

        // A write that fails stays on its card.
        _ = _checksInSight?.LeaveAsync();
        _checksInSight = inSight;
        inSight?.Enter();
    }

    private void ClearContent()
    {
        SpecBadge = ChecksWaitingBadge = ChecksFailedBadge = ChecksCountText = ChecksHint = ProgressText = null;
        Exceptions = null;
        SpecReviewBadge = SketchBadge = null;
        _waitingMockup = null;
        Sketch.Clear();
        Banner = null;
        PullRequest = null;
        ShowLastLine(null);
        Stall.Refresh();
        _place.Clear();
        Goal = string.Empty;
        Progress = [];
        OpenCards = [];
        Review.Clear();
        Decisions = [];
        Cases = [];
        ManualCases = [];
        AutoCases = [];
    }

    // The first rule that applies (banner-design decision; the app's session: entry-points and now-card-failed decisions).
    private BannerViewModel BannerOf(HubState state, WorkspaceInfo workspace, WorkspaceAttention attention, ReqView req)
    {
        var status = attention.Status;
        var (bannerState, text, timed, action) = Rule(attention, req);
        // What waits says how long; a terminal's wait keeps the time of the list, which is the same moment.
        var time = timed && status.At is { } at ? _localizer.Format("workspaces.updated", WorkspacesViewModel.Ago(_localizer, _time, at))
            : bannerState == BannerState.Waiting ? WorkRowTexts.Waited(_localizer, _time, WorkRows.Of(state).FirstOrDefault(r => r.WorkspaceId == workspace.Id)?.WaitingSince)
            : null;
        var stateKey = bannerState switch
        {
            BannerState.Running => "workspaces.state.running",
            BannerState.Waiting => "workspaces.state.waiting",
            BannerState.Paused => "workspaces.state.paused",
            BannerState.Idle => "workspaces.state.idle",
            BannerState.Finished => "workspaces.state.close",
            _ => "wsBanner.state.failed",
        };

        var isOpenRule = attention.Rule == AttentionRule.Open;
        return new BannerViewModel(
            bannerState,
            _localizer.Get(stateKey),
            text,
            time,
            action is null ? null : _localizer.Get(action.Value.TextKey))
        {
            ActionTab = action?.Tab,
            ActionFocus = action?.Focus,
            ActionSession = status.VisitorId,
            ActionStop = action?.Stop,
            CanClose = attention.Rule == AttentionRule.Merged && _closer is not null,
            CanRestart = attention.Rule == AttentionRule.Failed && _sessions is not null,
            CanDismiss = attention.Rule is AttentionRule.Failed or AttentionRule.Paused,
            DetailText = attention.Rule == AttentionRule.PrOpen ? _localizer.Get("prWait.detail")
                : attention.Rule is AttentionRule.Paused or AttentionRule.Idle && IsInPr(workspace) ? _localizer.Get("prWait.unknown")
                : null,
            SentCountText = isOpenRule && attention.AnswersInFlight > 0 ? _localizer.Format("wsSummary.now.sentMore", attention.AnswersInFlight) : null,
            NotTakenText = attention.NotTaken.Count > 0 ? _localizer.Get("wsSummary.now.notTaken") : null,
            NotTakenLines = OpenGroup?.NotTakenLines() ?? [],
        };
    }

    // (state, message, whether line 2 shows the update time, the button) of the rule that applies.
    private (BannerState State, string Text, bool Timed, (string TextKey, DetailTab? Tab, ChatFocus? Focus, ReviewStopKind? Stop)? Action) Rule(
        WorkspaceAttention attention, ReqView req)
    {
        var status = attention.Status;
        switch (attention.Rule)
        {
            case AttentionRule.Prompt:
                var ask = attention.Prompt!.Ask;
                var waits = ask.Questions is { } questions
                    ? _localizer.Format("wsSummary.now.question", questions.Count, WorkRowTexts.Headers(_localizer, questions))
                    : _localizer.Format("wsSummary.now.permission", ask.ToolName);
                return (BannerState.Waiting, waits, false, null);
            case AttentionRule.Failed:
                return (BannerState.Failed, _localizer.Get("wsSummary.now.failed"), true, ("inbox.failed.log", null, ChatFocus.End, null));
            case AttentionRule.MockupStop:
                return (BannerState.Waiting, ReviewStopTexts.Sentence(_localizer, attention.MockupStop!, attention.LowConfidence), false,
                    ("wsBanner.showMockup", DetailTab.Sketch, null, ReviewStopKind.Mockup));
            case AttentionRule.SpecStop:
                var spec = attention.SpecStop!;
                return (BannerState.Waiting, ReviewStopTexts.Sentence(_localizer, spec, attention.LowConfidence), false,
                    ("wsSummary.now.goToSpec", DetailTab.Spec, null, spec.Kind));
            case AttentionRule.VisitorWait:
                return (BannerState.Waiting, _localizer.Get("wsSummary.now.visitorWaiting"), false, ("wsSummary.now.showChat", null, ChatFocus.None, null));
            case AttentionRule.TerminalWait:
                return (BannerState.Waiting, _localizer.Get("wsSummary.now.terminalWaiting"), true, null);
            case AttentionRule.Open:
                return (BannerState.Waiting, _localizer.Format("wsSummary.now.open", attention.UnlockedOpen), false,
                    ("wsSummary.now.goToSpec", DetailTab.Spec, null, null));
            case AttentionRule.ManualCases:
                return (BannerState.Waiting, _localizer.Format("wsSummary.now.manual", attention.ManualCases), false,
                    ("wsSummary.now.startChecks", DetailTab.Checks, null, null));
            case AttentionRule.ChecksUndelivered:
                return (BannerState.Waiting, _localizer.Get("wsSummary.now.undelivered"), false,
                    ("wsSummary.now.goToChecks", DetailTab.Checks, null, null));
            case AttentionRule.Working:
                // The agent itself is idle while its background subagents work (banner-layout decision).
                var text = status.Subagents.Count > 0 ? _localizer.Get("wsSummary.now.subagent") : null;
                return status.IsTerminal
                    ? (BannerState.Running, text ?? _localizer.Get("wsSummary.now.running"), true, null)
                    : (BannerState.Running,
                        text ?? (attention.AnswersInFlight > 0 ? _localizer.Format("wsSummary.now.sent", attention.AnswersInFlight) : _localizer.Get("wsSummary.now.working")), false, null);
            case AttentionRule.Merged:
                // The PR is merged, as the merge check reports (finished-source decision); its button is 收尾.
                return (
                    BannerState.Finished,
                    _localizer.Format("wsBanner.merged", req.Frontmatter.GetValueOrDefault("base") ?? _localizer.Get("inbox.close.baseUnknown")),
                    true,
                    null);
            case AttentionRule.PrOpen:
                return (BannerState.Waiting, WorkRowTexts.PrOpen(_localizer, attention.PullRequest!), false, null);
            case AttentionRule.Paused:
                return (BannerState.Paused, PausedText(attention.Pause!), true, ("wsSummary.now.showChat", null, ChatFocus.None, null));
            default:
                return (BannerState.Idle, _localizer.Get("wsSummary.now.idle"), true, null);
        }
    }

    private string PausedText(AgentPause pause) =>
        pause.Limit is { } limit ? AgentPauseTexts.Limit(_localizer, _time, limit)
        : _localizer.Get(string.IsNullOrWhiteSpace(pause.Text) ? "wsSummary.now.stoppedSilent" : "wsSummary.now.stoppedSaid");

    // chat-one-question: the chat beside this page has a line for the question that the card asks.
    private void ShowLeft()
    {
        if (_chat is not null)
        {
            _chat.LeftRequestId = IsShown && WaitCard.Item is QuestionItemViewModel question ? question.RequestId : null;
        }
    }

    // The small state word on the current Progress row (workshop-banner-v1).
    private string? CurrentLineText(BannerState state) => state switch
    {
        BannerState.Running => _localizer.Get("wsSummary.progress.running"),
        BannerState.Waiting => _localizer.Get("workspaces.state.waiting"),
        BannerState.Paused => _localizer.Get("workspaces.state.paused"),
        BannerState.Idle => _localizer.Get("wsSummary.progress.idle"),
        BannerState.Failed => _localizer.Get("wsBanner.state.failed"),
        _ => _localizer.Get("wsBanner.state.finished"),
    };

    private OpenCardViewModel OpenCard(OpenView entry, IReadOnlyList<OpenView> open)
    {
        var waitsFor = WorkspaceAttention.WaitsFor(entry, open);
        var content = DecisionFormat.Of(entry);
        return new OpenCardViewModel(
            entry.Name,
            entry.Question ?? string.Empty,
            [.. content.Options.Select((o, index) => new OptionViewModel(o.Original, content.Recommended == index))],
            entry.Why,
            waitsFor is not null,
            waitsFor is null ? null : _localizer.Format("wsSpec.locked", waitsFor));
    }

    // The req's cases in Acceptance order, each with its newest result from verify list (case-results decision).
    private List<CheckCaseViewModel> Checks(string phase, ReqView req, VerifyList? verify)
    {
        var results = new Dictionary<string, CaseVerification>(StringComparer.Ordinal);
        foreach (var verification in verify?.Cases ?? [])
        {
            results.TryAdd(verification.Id, verification);
        }

        return [.. req.Acceptance.Select(c => Check(phase, c, results.GetValueOrDefault(c.Id)))];
    }

    private CheckCaseViewModel Check(string phase, CaseView item, CaseVerification? verification)
    {
        var level = item.Level ?? verification?.Level;
        var latest = verification?.Latest;
        var waiting = WorkspaceAttention.IsManualCaseWaiting(phase, item, verification);
        var result = waiting ? CaseResult.WaitingForYou
            : latest is null ? WorkspaceAttention.IsManual(level) ? CaseResult.LaterPhase : CaseResult.NotRun
            : !verification!.AtHead ? CaseResult.Old
            : latest.Result switch
            {
                "PASS" or "PASS+NOTES" => CaseResult.Pass,
                "FAIL" => CaseResult.Fail,
                _ => CaseResult.Inconclusive,
            };
        var text = result switch
        {
            CaseResult.Pass => _localizer.Get("wsChecks.result.pass"),
            CaseResult.Fail => _localizer.Get("wsChecks.result.fail"),
            CaseResult.Inconclusive => _localizer.Get("wsChecks.result.inconclusive"),
            CaseResult.LaterPhase => _localizer.Get("wsChecks.result.later"),
            CaseResult.WaitingForYou => _localizer.Get("wsChecks.result.waiting"),
            CaseResult.Old => _localizer.Format("wsChecks.result.old", latest!.Commit[..Math.Min(7, latest.Commit.Length)]),
            _ => _localizer.Get("wsChecks.result.notRun"),
        };

        // The recorded result is what the case shows, except a manual case that waits for the developer.
        var shown = waiting ? null : latest;
        return new CheckCaseViewModel(
            item.Id,
            level,
            result,
            text,
            shown is null ? null : _localizer.Format("wsChecks.by", shown.By, WorkspacesViewModel.Ago(_localizer, _time, shown.RecordedAt)),
            shown?.Note,
            waiting ? item.Given : null,
            waiting ? Numbered(item.Steps) : [],
            item.Evidence);
    }

    private static IReadOnlyList<string> Numbered(IReadOnlyList<string> steps) => [.. steps.Select((s, k) => $"{k + 1}. {s}")];
}
