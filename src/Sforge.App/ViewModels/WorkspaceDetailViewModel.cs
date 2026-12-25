using System.Globalization;
using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Bridge;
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

/// <summary>One labelled segment of the header's phase bar.</summary>
public sealed record PhaseStepViewModel(string Name, PhaseSegment Segment);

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
/// <see cref="ActionFocus"/>; <see cref="StepText"/> is "&lt;id&gt; &lt;text&gt;" of the current Progress step, or
/// empty; <see cref="OpenCountText"/> is the "另有 N 項待決定" chip, set when another rule wins while Open entries wait.
/// </summary>
public sealed record BannerViewModel(BannerState State, string StateText, string Text, string? TimeText, string? ActionText, string Phase, string StepText)
{
    public DetailTab? ActionTab { get; init; }

    public ChatFocus? ActionFocus { get; init; }

    /// <summary>The chat of another workspace that the message is about, for the button to open; null: this workspace's own (visiting-agent-link).</summary>
    public Guid? ActionSession { get; init; }

    /// <summary>The kind of review stop the button opens (看 mockup, 到規格); null for other actions.</summary>
    public ReviewStopKind? ActionStop { get; init; }

    public string? OpenCountText { get; init; }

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

/// <summary>One number of the summary; <see cref="Target"/> is the tab it opens. Key: decisions, open, passed.</summary>
public sealed record NumberViewModel(string Key, string Value, string Label, DetailTab Target)
{
    /// <summary>True for 待決定 of a live workspace: questions wait for the developer (orange). Never for a finished one.</summary>
    public bool IsAttention { get; init; }
}

/// <summary>
/// One line of the summary's Progress; <see cref="Note"/> is set on the current step only. The current step and the
/// top-level step that holds it are both marked <see cref="StepMark.Current"/>; <see cref="IsCurrent"/> tells the
/// current step, which carries the banner's color and <see cref="StateText"/>, the small state word on its right.
/// </summary>
public sealed record ProgressLineViewModel(string Id, int Depth, string Text, StepMark Mark, string? Note)
{
    public bool IsCurrent { get; init; }

    public string? StateText { get; init; }
}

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
    private readonly IConversations? _conversations;

    // The limit's reset comes from a timer thread; the page changes on the thread that made it.
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;

    // The reply box of the open workspace: it outlives the stop it was made for, so what is typed is never lost to a change.
    private PausedAgentViewModel? _reply;

    // Runs out when the shown usage limit resets.
    private ITimer? _limitReset;

    /// <summary>The line comments of the 規格 tab (feature F).</summary>
    public SpecReviewViewModel Review { get; }

    /// <summary>The 草圖 tab: the mockup versions under review and the developer's sketches.</summary>
    public SketchTabViewModel Sketch { get; }

    // The last list row and details seen for the open workspace: they stay when it leaves the list (workspace-gone).
    private WorkspaceInfo? _workspace;
    private WorkspaceDetail? _detail;

    // The shown page's workspace ended, so the page was left: that happens once for each time it opens.
    private bool _hasLeft;

    // Progress folds (progress-entry decision): reset when another workspace opens, kept across rebuilds.
    private bool _showEarlier;
    private bool _showLater;
    private IReadOnlyList<ProgressLineViewModel> _allProgress = [];

    // A merged or released workshop folds every step into one line (finished-design).
    private bool _foldAll;

    private readonly IClipboardService? _clipboard;

    // The failure that Failure shows; the same one keeps its unfolded output over the hub's changes.
    private (Guid Session, int ExitCode, string? Output)? _failed;

    // The developer opened the page and its first content is still to come: the cards already there do not arrive by
    // themselves (arrival-guard).
    private bool _isOpening;

    // Keeps the developer's answers; the stops of a live workspace come with the hub's details (stop-data-flow).
    private readonly IReviewStopStore? _stops;

    // The cards of the manual cases, which outlive this page.
    private readonly ManualCheckDesk? _checkDesk;

    // Answers the questions of the cards; null on a page without sessions, which shows none.
    private readonly QuestionDesk? _desk;

    // The countdown in the line of the card; the card has its own.
    private readonly Countdowns? _lineCountdowns;

    // The Open entries to answer on the card; null while there are none, or while a review stop is what waits.
    private OpenAnswersViewModel? _openAnswers;

    // How many review stops wait, and the manual cases as one: what waits beside the card's own items.
    private int _waitingElsewhere;

    // What was sent from the Open entries of the card, and when: the hub's receipts are those of prompts.
    private (ReceiptViewModel Receipt, DateTimeOffset At)? _openReceipt;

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
        IClipboardService? clipboard = null)
    {
        _checkDesk = checkDesk;
        _clipboard = clipboard;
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
        _conversations = conversations;
        _closer = closer;
        _stops = stops;
        _desk = desk ?? (sessions is null ? null : new QuestionDesk(hub, sessions, time));
        _lineCountdowns = _desk is null ? null : new Countdowns(_desk, hub, time, localizer);
        Review = new SpecReviewViewModel(hub, reviews, conversations, notifications, chat, localizer, time, stops);
        Review.StopAnswered += (_, _) => ReadStops();
        Review.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SpecReviewViewModel.DraftCount))
            {
                _openAnswers?.ShowComments(Review.DraftCount);
            }
        };
        WaitCard = new WaitCardViewModel(localizer);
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

        BackText = localizer.Get("wsDetail.back");
        OpenFolderText = localizer.Get("wsDetail.openFolder");
        OpenTerminalText = localizer.Get("wsDetail.openTerminal");
        AbandonText = localizer.Get("detail.abandon");
        SummaryTabText = localizer.Get("wsDetail.tab.summary");
        SpecTabText = localizer.Get("wsDetail.tab.spec");
        ChecksTabText = localizer.Get("wsDetail.tab.checks");
        SketchTabText = localizer.Get("wsDetail.tab.sketch");
        LoadingText = localizer.Get("wsDetail.loading");
        GoalTitle = localizer.Get("wsSummary.goal");
        NumbersTitle = localizer.Get("wsSummary.numbers");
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
            else if (e.Input is ChatEventReceived { Event: AssistantText })
            {
                // A text that was still written when the agent asked is the background of its question once it is complete.
                ShowWaiting(e.State, SyncQuestions(e.State));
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
            if (!value)
            {
                ReleaseCountdowns();
            }
        }
    }

    public string BackText { get; }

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

    public string NumbersTitle { get; }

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

    [ObservableProperty]
    private IReadOnlyList<NumberViewModel> _numbers = [];

    [ObservableProperty]
    private IReadOnlyList<ProgressLineViewModel> _progress = [];

    [ObservableProperty]
    private IReadOnlyList<OpenCardViewModel> _openCards = [];

    /// <summary>
    /// The 規格 tab's Open section: the decision group of this workspace, locked entries included (open-group-shared);
    /// null while nothing is shown.
    /// </summary>
    [ObservableProperty]
    private DecisionGroupViewModel? _openGroup;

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

    /// <summary>"前面 N 步已完成" or "收起較早的步驟" (ProgressFoldToggle); null when nothing is folded before.</summary>
    [ObservableProperty]
    private string? _progressFoldText;

    /// <summary>"後面還有 N 步" or "收起後面的步驟" (ProgressTodoToggle); null when nothing is folded after.</summary>
    [ObservableProperty]
    private string? _progressTodoText;

    /// <summary>True while the earlier steps are expanded: ProgressFoldToggle's chevron points down.</summary>
    public bool IsProgressEarlierShown => _showEarlier;

    /// <summary>True while the later steps are expanded: ProgressTodoToggle's chevron points down.</summary>
    public bool IsProgressLaterShown => _showLater;

    /// <summary>
    /// The prompts the workspace's app session waits on, oldest first (card-place, card-scope,
    /// permission-in-workshop); empty for a finished workshop.
    /// </summary>
    public ObservableCollection<AgentCardViewModel> AgentCards { get; } = [];

    /// <summary>The questions that were cancelled with an answer begun, until 關閉 (cancelled-leaves).</summary>
    public ObservableCollection<CancelledQuestionsViewModel> CancelledCards { get; } = [];

    /// <summary>The card in the place of the banner, which shows one of what waits (one-place-card).</summary>
    public WaitCardViewModel WaitCard { get; }

    /// <summary>The receipt of the session's last answered question, until its next prompt; null otherwise.</summary>
    [ObservableProperty]
    private ReceiptViewModel? _receipt;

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
        else if (Banner?.ActionSession is { } visitor)
        {
            // This workspace may have a conversation of its own that is not the one at work here.
            if (_home.IsCurrent)
            {
                _chat?.ShowSession(visitor);
            }
        }
        else if (Banner?.ActionFocus is { } focus)
        {
            ShowChat(focus);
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
    [ObservableProperty]
    private FailureOutputViewModel? _failure;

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
    [ObservableProperty]
    private PausedAgentViewModel? _paused;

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

        if (!IsConfirmingResend && OtherAgentQuestion() is { } question)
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
        var error = await SendAsync(home, id, text).ConfigureAwait(true);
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

    // 無法送出：… when the agent did not get the message; null when it did.
    private async Task<string?> SendAsync(RepositoryHome home, string id, string text) =>
        await DeliverAsync(home, id, text).ConfigureAwait(true) is { } reason ? _localizer.Format("inbox.send.error", reason) : null;

    // The reason alone.
    private async Task<string?> DeliverAsync(RepositoryHome home, string id, string text) =>
        _conversations is not null && await _conversations.SendAsync(home.Repository, id, text).ConfigureAwait(true)
            ? null
            : DecisionGroupViewModel.FailureReason(home, id, _localizer);

    // send-beside-terminal: the question before a message starts a second agent; null when none works there.
    private string? OtherAgentQuestion() =>
        WorkspaceId is { } id && _home.OtherAgentActiveIn(id) is not OtherAgent.None and var other ? OtherAgentTexts.Question(_localizer, other) : null;

    private bool IsOpen(RepositoryHome home, string id) =>
        !IsFinished && string.Equals(WorkspaceId, id, StringComparison.Ordinal) && RepositoryPaths.Same(home.Repository, _home.Repository);

    private PausedAgentViewModel ReplyBox(string id)
    {
        var home = _home;
        return new PausedAgentViewModel(_localizer, OtherAgentQuestion, async text =>
        {
            var error = await SendAsync(home, id, text).ConfigureAwait(true);
            if (error is not null && !IsOpen(home, id))
            {
                _notifications?.Show(error);
            }

            return error;
        });
    }

    // The strip of the stopped agent. It also stays over a reply that is on its way or did not get there: a start that
    // fails makes the agent failed, and the reply would go with the strip.
    private void ShowPaused(string id, WorkspaceAttention attention)
    {
        _limitReset?.Dispose();
        _limitReset = null;
        if (attention.Pause is not { } pause)
        {
            if (attention.Rule == AttentionRule.Working)
            {
                _reply?.ForgetError();
            }

            Paused = attention.Rule is AttentionRule.Failed or AttentionRule.Idle && _reply is { HoldsReply: true } ? _reply : null;
            return;
        }

        _reply ??= ReplyBox(id);
        _reply.Show(pause);
        Paused = _reply;

        // limit-after-reset: the page turns over by itself. A timer takes no more than some weeks, so a longer wait goes in steps.
        if (pause.Limit?.ResetsAt - _time.GetUtcNow() is { } left && left > TimeSpan.Zero)
        {
            var due = left < TimeSpan.FromDays(30) ? left : TimeSpan.FromDays(30);
            _limitReset = _time.CreateTimer(_ => Post(() => Build(_hub.State)), null, due, Timeout.InfiniteTimeSpan);
        }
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
            _reply = null;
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
        RestartError = ResendError = null;
        IsRestarting = IsConfirmingResend = false;
        _close = _closing is { Target: var closing } && closing.Id == WorkspaceId && RepositoryPaths.Same(closing.Repository, _home.Repository) ? _closing : null;
        ShowClose();
    }

    /// <summary>The banner's "另有 N 項待決定" chip: opens 規格.</summary>
    [RelayCommand]
    private void ShowOpen() => SelectedTab = DetailTab.Spec;

    [RelayCommand]
    private void ToggleProgressFold()
    {
        _showEarlier = !_showEarlier;
        FoldProgress();
    }

    [RelayCommand]
    private void ToggleProgressTodo()
    {
        _showLater = !_showLater;
        FoldProgress();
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
        ReleaseCountdowns();
        _home = RepositoryHome.Of(_hub);
        _workspace = null;
        _detail = null;
        _showEarlier = _showLater = false;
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
        IsLoading = true;
        SelectedTab = DetailTab.Summary;
        ShowChecks();
        _navigation.NavigateTo<WorkspaceDetailViewModel>();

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
        PhaseText = phase;

        // Merged or released: every phase done; abandoned: the bar stops at the req's phase (abandoned-stop-point).
        var segments = abandoned ? WorkspacesViewModel.Segments(phase) : [.. WorkspacesViewModel.Phases.Select(_ => PhaseSegment.Done)];
        Phases = [.. WorkspacesViewModel.Phases.Select((name, k) => new PhaseStepViewModel(name, segments[k]))];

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
            abandoned && phase.Length > 0 ? _localizer.Format("finished.stopped", phase) : null,
            string.IsNullOrWhiteSpace(task.Pr) ? null : task.Pr);
        OpenPrText = Result.PrUrl is null ? null : _localizer.Format("finished.openPrButton", WorkspacesViewModel.PrNumber(Result.PrUrl)!);

        var checks = ArchivedChecks(req, archived.Verify, folder);
        var open = req.Open.Count;
        // Nothing waits for the developer: Open entries left at abandon can no longer be answered.
        SpecBadge = ChecksWaitingBadge = null;
        SpecReviewBadge = SketchBadge = null;
        _waitingMockup = null;
        Sketch.ShowFinished(
            task.Id,
            folder,
            folder is null ? [] : _stops?.ReadStops(folder) ?? [],
            folder is null ? [] : _stops?.ReadAnswers(folder) ?? []);
        var failed = checks.Count(c => c.Result == CaseResult.Fail);
        ChecksFailedBadge = failed > 0 ? _localizer.Format("wsDetail.badge.failed", failed) : null;
        ChecksHint = null;
        // Without results: the no-results note; an abandoned one's results are its last before it was dropped.
        ArchiveNoteText = archived.Verify is null ? _localizer.Get("finished.archiveNote")
            : abandoned ? _localizer.Get("finished.archiveNote.abandoned")
            : null;

        Banner = null;
        Goal = req.Goal;
        Numbers =
        [
            new("decisions", req.Decisions.Count.ToString(CultureInfo.InvariantCulture), _localizer.Get("wsSummary.decisions"), DetailTab.Spec),
            new("open", open.ToString(CultureInfo.InvariantCulture), _localizer.Get("wsSummary.open"), DetailTab.Spec),
            new("passed", $"{checks.Count(c => c.Result == CaseResult.Pass)}/{checks.Count}", _localizer.Get("wsSummary.passed"), DetailTab.Checks),
        ];
        _allProgress = abandoned ? ProgressLines(req.Progress, _localizer.Get("finished.progress.stopped")) : FinishedLines(req.Progress);
        _foldAll = !abandoned;
        FoldProgress();

        // Open entries left at abandon: read-only cards, nothing to submit.
        OpenCards = [.. req.Open.Select(o => OpenCard(o, req.Open) with { IsLocked = true, LockedText = _localizer.Get("finished.locked") })];
        OpenGroup = null;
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
        ReleaseCountdowns();
        var home = RepositoryHome.Of(_hub);
        if (!IsOpen(home, workspaceId))
        {
            Paused = _reply = null;
            _openReceipt = null;
        }

        IsFinished = false;
        Result = null;
        ArchiveNoteText = OpenPrText = null;
        _foldAll = _hasLeft = false;
        _home = home;
        _workspace = null;
        _detail = null;
        _showEarlier = _showLater = false;

        // A confirmation left open belongs to the workspace shown before; one that runs finishes on its own.
        if (AbandonDialog is { IsBusy: false })
        {
            AbandonDialog = null;
        }

        WorkspaceId = workspaceId;
        ResetActions();
        _isOpening = true;
        Build(_hub.State);
        SelectedTab = FirstTab(tab);
        ShowChecks();

        // The source never throws: a failed read reaches the hub as DetailsFailed and shows as ErrorText.
        _ = _details.RefreshDetailAsync(workspaceId);
        _chat?.Follow(workspaceId);
        _navigation.NavigateTo<WorkspaceDetailViewModel>();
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
    private void Back() => _navigation.NavigateTo<WorkspacesViewModel>();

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
        var failed = checks.Count(c => c.Result == CaseResult.Fail);
        var open = attention.UnlockedOpen;
        SpecBadge = open > 0 ? _localizer.Format("wsDetail.badge.open", open) : null;
        ChecksWaitingBadge = waiting > 0 ? _localizer.Format("wsDetail.badge.waiting", waiting) : null;
        ChecksFailedBadge = failed > 0 ? _localizer.Format("wsDetail.badge.failed", failed) : null;

        // review-stop, spec-review-stop: at most one mockup version and one spec stop wait (newest-stop-waits).
        var detail = _detail!;
        var (mockupStop, specStop) = (attention.MockupStop, attention.SpecStop);
        SpecReviewBadge = specStop is null ? null
            : specStop.Kind == ReviewStopKind.SpecFinal ? _localizer.Get("specStop.badge.final")
            : _localizer.Format("specStop.badge.mid", attention.LowConfidence);
        Sketch.Update(state, workspace, detail.Stops, detail.StopAnswers);
        _waitingMockup = mockupStop is null ? null : mockupStop.Version ?? 0;
        UpdateSketchBadge();

        OpenGroup = OpenGroupOf(state, workspace, attention, req.Open);
        Banner = BannerOf(state, workspace, attention, req);
        ShowPaused(workspace.Id, attention);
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

        BuildFailure(state, workspace.Id);
        _openAnswers = OpenAnswersOf(state, workspace, attention, req);
        _waitingElsewhere = attention.Stops.Count + (attention.ManualCases > 0 ? 1 : 0);
        BuildAgentCards(state, workspace.Id, workspace.Branch, req);
        _isOpening = false;
        Goal = req.Goal;
        Numbers =
        [
            new("decisions", req.Decisions.Count.ToString(CultureInfo.InvariantCulture), _localizer.Get("wsSummary.decisions"), DetailTab.Spec),
            new("open", open.ToString(CultureInfo.InvariantCulture), _localizer.Get("wsSummary.open"), DetailTab.Spec) { IsAttention = open > 0 },
            new("passed", $"{checks.Count(c => c.Result == CaseResult.Pass)}/{checks.Count}", _localizer.Get("wsSummary.passed"), DetailTab.Checks),
        ];
        _allProgress = ProgressLines(req.Progress, CurrentLineText(Banner.State));
        FoldProgress();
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

    private void BuildHeader(WorkspaceInfo? workspace)
    {
        RepositoryText = RepositoryNameIn(_hub.State);
        if (workspace is null)
        {
            Title = Branch = Type = PhaseText = string.Empty;
            Phases = [];
            return;
        }

        Title = workspace.Title;
        Branch = workspace.Branch;
        Type = workspace.Type;
        PhaseText = workspace.Phase;
        var segments = WorkspacesViewModel.Segments(workspace.Phase);
        Phases = [.. WorkspacesViewModel.Phases.Select((name, k) => new PhaseStepViewModel(name, segments[k]))];
    }

    // Only a group has repositories to tell apart; the names are the same as on the lists.
    private string? RepositoryNameIn(HubState state)
    {
        if (_home.Repository is not { } home || state.RepositoryPath is not { } current || state.Others.Count == 0)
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
        SpecBadge = ChecksWaitingBadge = ChecksFailedBadge = ChecksHint = null;
        SpecReviewBadge = SketchBadge = null;
        _waitingMockup = null;
        Sketch.Clear();
        Banner = null;
        Failure = null;
        _failed = null;
        Paused = null;
        _limitReset?.Dispose();
        _limitReset = null;
        AgentCards.Clear();
        CancelledCards.Clear();
        _openAnswers = null;
        _waitingElsewhere = 0;
        WaitCard.Clear();
        Receipt = null;
        Goal = string.Empty;
        Numbers = [];
        _allProgress = Progress = [];
        ProgressFoldText = ProgressTodoText = null;
        OpenCards = [];
        OpenGroup = null;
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
        var (bannerState, text, timed, action) = Rule(state, workspace, attention, req);
        // What waits says how long; a terminal's wait keeps the time of the list, which is the same moment.
        var time = timed && status.At is { } at ? _localizer.Format("workspaces.updated", WorkspacesViewModel.Ago(_localizer, _time, at))
            : bannerState == BannerState.Waiting ? WorkRowTexts.Waited(_localizer, _time, WorkRows.Of(state).FirstOrDefault(r => r.WorkspaceId == workspace.Id)?.WaitingSince)
            : null;
        var step = CurrentStep(req.Progress);
        var stateKey = bannerState switch
        {
            BannerState.Running => "workspaces.state.running",
            BannerState.Waiting => "workspaces.state.waiting",
            BannerState.Paused => "workspaces.state.paused",
            BannerState.Idle => "workspaces.state.idle",
            BannerState.Finished => "workspaces.state.close",
            _ => "wsBanner.state.failed",
        };

        // The Open rule's own message already counts them; any other rule that wins gets the chip.
        var isOpenRule = attention.Rule == AttentionRule.Open;
        return new BannerViewModel(
            bannerState,
            _localizer.Get(stateKey),
            text,
            time,
            action is null ? null : _localizer.Get(action.Value.TextKey),
            workspace.Phase,
            bannerState == BannerState.Running && status.Subagents.Count > 0 ? SubagentText(status.Subagents)
            : step is null ? string.Empty
            : $"{step.Id} {step.Text}")
        {
            ActionTab = action?.Tab,
            ActionFocus = action?.Focus,
            ActionSession = action?.Focus is null || attention.Rule == AttentionRule.Paused ? null : status.VisitorId,
            ActionStop = action?.Stop,
            CanClose = attention.Rule == AttentionRule.Merged && _closer is not null,
            CanRestart = attention.Rule == AttentionRule.Failed && _sessions is not null,
            CanDismiss = attention.Rule is AttentionRule.Failed or AttentionRule.Paused,
            OpenCountText = !isOpenRule && attention.UnlockedOpen > 0 ? _localizer.Format("wsBanner.openCount", attention.UnlockedOpen) : null,
            SentCountText = isOpenRule && attention.AnswersInFlight > 0 ? _localizer.Format("wsSummary.now.sentMore", attention.AnswersInFlight) : null,
            NotTakenText = attention.NotTaken.Count > 0 ? _localizer.Get("wsSummary.now.notTaken") : null,
            NotTakenLines = OpenGroup?.NotTakenLines() ?? [],
        };
    }

    // Line 2 while only subagents work: the oldest one by its name without the plugin prefix (subagent-name), and how
    // many more run (banner-layout).
    private string SubagentText(IReadOnlyList<RunningSubagent> running)
    {
        var oldest = running[0];
        var name = ConversationText.SubagentName(oldest);
        return running.Count == 1
            ? _localizer.Format("wsSummary.now.subagentStep", name, oldest.Description)
            : _localizer.Format("wsSummary.now.subagentStepMore", name, oldest.Description, running.Count - 1);
    }

    // (state, message, whether line 2 shows the update time, the button) of the rule that applies.
    private (BannerState State, string Text, bool Timed, (string TextKey, DetailTab? Tab, ChatFocus? Focus, ReviewStopKind? Stop)? Action) Rule(
        HubState state, WorkspaceInfo workspace, WorkspaceAttention attention, ReqView req)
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
                        text ?? (attention.AnswersInFlight > 0 ? _localizer.Format("wsSummary.now.sent", attention.AnswersInFlight) : _localizer.Get("wsSummary.now.working")), false, ("wsSummary.now.showChat", null, ChatFocus.None, null));
            case AttentionRule.Merged:
                // The PR is merged, as the merge check reports (finished-source decision); its button is 收尾.
                return (
                    BannerState.Finished,
                    _localizer.Format("wsBanner.merged", req.Frontmatter.GetValueOrDefault("base") ?? _localizer.Get("inbox.close.baseUnknown")),
                    true,
                    null);
            case AttentionRule.PrOpen:
                return (BannerState.Waiting, WorkRowTexts.PrOpen(_localizer, attention.PullRequest!), false, ("wsSummary.now.showChat", null, ChatFocus.None, null));
            case AttentionRule.Paused:
                return (BannerState.Paused, PausedText(attention.Pause!), true, ("wsSummary.now.showChat", null, ChatFocus.None, null));
            default:
                var hasChat = WorkspaceSessions.Find(state, workspace.Id) is not null || WorkspaceSessions.VisitorOf(state, workspace) is not null;
                return (BannerState.Idle, _localizer.Get("wsSummary.now.idle"), true, hasChat ? ("wsSummary.now.showChat", null, ChatFocus.None, null) : null);
        }
    }

    // failure-places: below the banner of a failed agent. A restart that could not even start claude left no output of its
    // own, so what the agent left before stays; RestartError says what is new.
    private void BuildFailure(HubState state, string workspaceId)
    {
        (Guid, int, string?)? failed = null;
        if (Banner is { CanDismiss: true } && WorkspaceSessions.Find(state, workspaceId) is { State: AgentSessionState.Failed } session)
        {
            failed = session.ExitCode is { } code && !ConversationText.IsStartFailure(code, session.StdErrTail)
                ? (session.SessionId, code, session.StdErrTail)
                : state.Transcripts.GetValueOrDefault(session.SessionId)?.Entries.OfType<SessionFailedEntry>()
                    .LastOrDefault(e => !ConversationText.IsStartFailure(e.ExitCode, e.StdErrTail)) is { } before
                    ? (session.SessionId, before.ExitCode, before.StdErrTail)
                    : null;
        }

        if (failed == _failed)
        {
            return;
        }

        _failed = failed;
        Failure = failed is var (_, exitCode, output) ? new FailureOutputViewModel(exitCode, output, _localizer, _clipboard) : null;
    }

    private string PausedText(AgentPause pause) =>
        pause.Limit is { } limit ? AgentPauseTexts.Limit(_localizer, _time, limit)
        : _localizer.Get(string.IsNullOrWhiteSpace(pause.Text) ? "wsSummary.now.stoppedSilent" : "wsSummary.now.stoppedSaid");

    // The prompts the workspace's app session waits on, oldest first (card-place, card-scope, permission-in-workshop),
    // each kept while it waits so its reason box stays; then the receipt of its last answered question. Beside them stay
    // the cancelled ones, which wait for nothing (cancelled-leaves).
    private void BuildAgentCards(HubState state, string workspaceId, string branch, ReqView req)
    {
        var session = _sessions is null ? null : WorkspaceSessions.Find(state, workspaceId);
        Collections.Sync(CancelledCards, [.. CancelledQuestions.In(state, workspaceId).Select(q =>
            CancelledCards.FirstOrDefault(c => c.RequestId == q.Ask.RequestId) ?? new CancelledQuestionsViewModel(q, _hub, _clipboard, _localizer, _time))]);
        if (session is null)
        {
            AgentCards.Clear();
            Receipt = null;
            ShowWaiting(state, []);
            return;
        }

        var baseBranch = req.Frontmatter.GetValueOrDefault("base");
        var shown = AgentCards.ToDictionary(c => c.RequestId, StringComparer.Ordinal);
        List<AgentCardViewModel> cards = [];
        HashSet<object> changed = [];
        foreach (var pending in state.Permissions.Concat(state.Refused).Where(p => p.Ask.SessionId == session.SessionId).OrderBy(p => p.At))
        {
            var item = new PermissionItem(pending, workspaceId);
            var card = shown.GetValueOrDefault(pending.Ask.RequestId) ?? (pending.Ask.Questions is null
                ? new PermissionItemViewModel(item, _sessions!, _localizer, _time, DismissRefused)
                : new QuestionItemViewModel(item, _desk!, _hub, _localizer, _time, new MergeTarget(branch, baseBranch), _links));
            card.TimeText = WorkspacesViewModel.Ago(_localizer, _time, pending.At);
            if (card is PermissionItemViewModel { IsRefused: false } prompt && state.Refused.Contains(pending))
            {
                prompt.MarkRefused();

                // The second click of a double click on 允許 must not press 關閉, nor a card below that moved with the change.
                changed.Add(card);
            }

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

        WaitCard.Update(waiting, ended, _waitingElsewhere, changed, _isOpening);
        WaitCard.Countdown = WaitCard.Item is QuestionItemViewModel question ? _lineCountdowns?.Of(state, question.RequestId, "DetailBannerCountdown") : null;
        WaitCard.Sent = WaitCard.Item is null || Receipt is not { } receipt ? null
            : receipt.ByApp ? new SentLine(receipt.RequestId, receipt.TitleText)
            : new SentLine(receipt.RequestId, _localizer.Format("waitCard.sent", string.Join(_localizer.Get("ask.headerSep"), receipt.Lines)));
    }

    // card-scope: the Open entries that can be answered now, when a session can take the answers. A review stop, whose
    // banner goes to its tab, or a question of the agent comes before them, unless the card shows already
    // (card-never-replaced); a failed agent needs its own banner. What was just
    // sent waits for nothing, and the banner sends again what the agent did not take.
    private OpenAnswersViewModel? OpenAnswersOf(HubState state, WorkspaceInfo workspace, WorkspaceAttention attention, ReqView req)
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

        var shown = _openAnswers is { } same && same.Group.WorkspaceId == workspace.Id && RepositoryPaths.Same(same.Group.Home?.Repository, _home.Repository)
            ? same
            : NewOpenAnswers(workspace.Id);
        shown.Update(state, workspace, open, attention, Review.DraftCount);
        return shown;
    }

    private OpenAnswersViewModel NewOpenAnswers(string id)
    {
        var home = _home;
        var group = new DecisionGroupViewModel(id, _hub, _folders, _localizer, _time, "DetailOpenCard");
        return new OpenAnswersViewModel(group, _localizer, _time, text => DeliverAsync(home, id, text), OtherAgentQuestion, (answers, texts) =>
        {
            var at = _time.GetUtcNow();
            if (IsOpen(home, id))
            {
                _openReceipt = (new ReceiptViewModel(
                    OpenAnswersViewModel.ReceiptId, _localizer.Get("detailCard.answered"), [.. group.Cards.Where(c => texts.ContainsKey(c.Slug)).Select(c => _localizer.Format("detailCard.answerLine", c.AccessibleName, texts[c.Slug]))], null, false), at);
            }

            _hub.Apply(new DraftSent(id, answers, at) { Repository = home.Repository, Texts = texts });
        });
    }

    // chat-one-question: the chat beside this page has a line for the question that the card asks.
    private void ShowLeft()
    {
        if (_chat is not null)
        {
            _chat.LeftRequestId = IsShown && WaitCard.Item is QuestionItemViewModel question ? question.RequestId : null;
        }
    }

    // The page shows something else now: a countdown that the pointer was on goes on (undo-on-leave).
    private void ReleaseCountdowns()
    {
        _lineCountdowns?.Release();
        foreach (var card in AgentCards.OfType<QuestionItemViewModel>().ToList())
        {
            card.Release();
        }
    }

    // The cards whose options moved with it, though the developer did nothing.
    private List<QuestionItemViewModel> SyncQuestions(HubState state) =>
        [.. AgentCards.OfType<QuestionItemViewModel>().ToList().Where(card => card.Sync(state))];

    // 關閉: the prompt leaves this page and the chat panel (refused-in-hub).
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

    // The decision group of the workspace, locked entries included (open-group-shared); the same group stays
    // while the same workspace is shown, so its cards keep their controls.
    private DecisionGroupViewModel? OpenGroupOf(HubState state, WorkspaceInfo workspace, WorkspaceAttention attention, IReadOnlyList<OpenView> open)
    {
        if (open.Count == 0)
        {
            return null;
        }

        var group = OpenGroup is { } shown && RepositoryPaths.Same(shown.Home?.Repository, _home.Repository) && string.Equals(shown.WorkspaceId, workspace.Id, StringComparison.Ordinal)
            ? shown
            : new DecisionGroupViewModel(workspace.Id, _hub, _folders, _localizer, _time);
        group.Update(state, workspace, open, attention);
        return group;
    }

    // The step in work: the one doing, else the req's next step; null when every step is done.
    private static StepView? CurrentStep(ProgressView progress) =>
        progress.Steps.FirstOrDefault(s => s.Status == "doing")
        ?? (progress.Next is { } next ? progress.Steps.FirstOrDefault(s => s.Id == next) : null);

    // Top-level steps, plus the sub-steps of the current step's top-level step (progress-shape decision).
    private static IReadOnlyList<ProgressLineViewModel> ProgressLines(ProgressView progress, string? currentText)
    {
        var steps = progress.Steps;
        var current = CurrentStep(progress);
        var currentAt = current is null ? -1 : IndexOf(steps, current);

        // The top-level step that holds the current step: the last depth-0 step at or before it.
        var topAt = currentAt;
        while (topAt > 0 && steps[topAt].Depth > 0)
        {
            topAt--;
        }

        var lines = new List<ProgressLineViewModel>();
        var inTop = false;
        for (var k = 0; k < steps.Count; k++)
        {
            var step = steps[k];
            if (step.Depth == 0)
            {
                inTop = k == topAt;
            }
            else if (!inTop)
            {
                continue;
            }

            var isCurrent = k == currentAt;
            var mark = isCurrent || (k == topAt && currentAt >= 0) ? StepMark.Current
                : step.Status switch
                {
                    "done" => StepMark.Done,
                    "na" => StepMark.NotApplicable,
                    _ => StepMark.Todo,
                };
            lines.Add(new ProgressLineViewModel(step.Id, step.Depth, step.Text, mark, isCurrent ? step.Note : null)
            {
                IsCurrent = isCurrent,
                StateText = isCurrent ? currentText : null,
            });
        }

        return lines;
    }

    // A merged or released workshop: its top-level steps and the sub-steps not done, none current. Archives keep the
    // steps left after the PR (17 close, 16.7 review comments, sometimes 15 or 16 too) as todo or doing; they show as
    // plain todo lines.
    private static IReadOnlyList<ProgressLineViewModel> FinishedLines(ProgressView progress) =>
    [
        .. progress.Steps
            .Where(s => s.Depth == 0 || s.Status is not ("done" or "na"))
            .Select(s => new ProgressLineViewModel(
                s.Id,
                s.Depth,
                s.Text,
                s.Status switch
                {
                    "done" => StepMark.Done,
                    "na" => StepMark.NotApplicable,
                    _ => StepMark.Todo,
                },
                null)),
    ];

    private static int IndexOf(IReadOnlyList<StepView> steps, StepView step)
    {
        for (var k = 0; k < steps.Count; k++)
        {
            if (ReferenceEquals(steps[k], step))
            {
                return k;
            }
        }

        return -1;
    }

    // Short Progress (progress-entry decision): the current step's heading, the 3 lines before the current one, the
    // current one and the next 2; the earlier and the later lines fold behind their toggles. Without a current step,
    // the last 3 lines show.
    private void FoldProgress()
    {
        const int Before = 3, After = 2;
        OnPropertyChanged(nameof(IsProgressEarlierShown));
        OnPropertyChanged(nameof(IsProgressLaterShown));
        var lines = _allProgress;
        if (_foldAll)
        {
            // The done and n/a steps fold into one line behind the same toggle as the earlier steps; the steps not
            // done stay listed below it, a done step too when a sub-step under it is listed (its heading).
            // "N 步都已完成" when nothing is left, else "N 步已完成".
            var listed = new bool[lines.Count];
            for (var k = 0; k < lines.Count; k++)
            {
                var isHeading = lines[k].Depth == 0 && k + 1 < lines.Count && lines[k + 1].Depth > 0;
                listed[k] = isHeading || lines[k].Mark is not (StepMark.Done or StepMark.NotApplicable);
            }

            var finished = listed.Count(l => !l);
            Progress = _showEarlier || finished == 0 ? lines : [.. lines.Where((_, k) => listed[k])];
            ProgressFoldText = finished == 0 ? null
                : _showEarlier ? _localizer.Get("wsSummary.progress.hideEarlier")
                : _localizer.Format(finished == lines.Count ? "finished.progress.allDone" : "finished.progress.done", finished);
            ProgressTodoText = null;
            return;
        }

        var currentAt = -1;
        for (var k = 0; k < lines.Count; k++)
        {
            if (lines[k].IsCurrent)
            {
                currentAt = k;
            }
        }

        var visible = new bool[lines.Count];
        int earlier, later;
        if (currentAt < 0)
        {
            earlier = Math.Max(0, lines.Count - Before);
            later = 0;
            for (var k = 0; k < lines.Count; k++)
            {
                visible[k] = k >= earlier || _showEarlier;
            }
        }
        else
        {
            // The heading: the top-level step that holds a current sub-step; it always shows and is not counted.
            var headingAt = -1;
            for (var k = currentAt - 1; k >= 0 && headingAt < 0; k--)
            {
                if (lines[k].Mark == StepMark.Current)
                {
                    headingAt = k;
                }
            }

            var before = Enumerable.Range(0, currentAt).Where(k => k != headingAt).ToList();
            earlier = Math.Max(0, before.Count - Before);
            for (var j = 0; j < before.Count; j++)
            {
                visible[before[j]] = j >= earlier || _showEarlier;
            }

            later = Math.Max(0, lines.Count - currentAt - 1 - After);
            for (var k = currentAt + 1; k < lines.Count; k++)
            {
                visible[k] = k <= currentAt + After || _showLater;
            }

            visible[currentAt] = true;
            if (headingAt >= 0)
            {
                visible[headingAt] = true;
            }
        }

        Progress = [.. lines.Where((_, k) => visible[k])];
        ProgressFoldText = earlier == 0 ? null
            : _showEarlier ? _localizer.Get("wsSummary.progress.hideEarlier")
            : _localizer.Format("wsSummary.progress.earlier", earlier);
        ProgressTodoText = later == 0 ? null
            : _showLater ? _localizer.Get("wsSummary.progress.hideLater")
            : _localizer.Format("wsSummary.progress.later", later);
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
