using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>Shows the detail page of one workspace (the 開啟 button of a workspace row).</summary>
public interface IWorkspaceOpener
{
    void Open(string workspaceId);
}

/// <summary>The tabs of the detail page, in their order.</summary>
public enum DetailTab
{
    Summary,
    Spec,
    Checks,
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

/// <summary>
/// The 現在 card: <see cref="NeedsYou"/> draws it orange; when the card has a button, <see cref="ActionText"/> is set
/// together with <see cref="ActionTab"/>, or with <see cref="ActionFocus"/> when it leads to the conversation.
/// </summary>
public sealed record NowCardViewModel(string Text, string? TimeText, bool NeedsYou, string? ActionText, DetailTab? ActionTab)
{
    public ChatFocus? ActionFocus { get; init; }
}

/// <summary>The status banner's state, which picks its color: running blue, waiting orange, idle gray, finished green, failed red.</summary>
public enum BannerState
{
    Running,
    Waiting,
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

    public string? OpenCountText { get; init; }
}

/// <summary>One number of the summary; <see cref="Target"/> is the tab it opens. Key: decisions, open, passed.</summary>
public sealed record NumberViewModel(string Key, string Value, string Label, DetailTab Target);

/// <summary>One line of the summary's Progress; <see cref="Note"/> is set on the current step only.</summary>
public sealed record ProgressLineViewModel(string Id, int Depth, string Text, StepMark Mark, string? Note);

public sealed record OptionViewModel(string Text, bool IsRecommended);

/// <summary>A read-only decision card of the 規格 tab; <see cref="LockedText"/> is set when <see cref="IsLocked"/>.</summary>
public sealed record OpenCardViewModel(string Name, string Question, IReadOnlyList<OptionViewModel> Options, string? Why, bool IsLocked, string? LockedText);

public sealed record DecisionItemViewModel(string Name, string Decision, string? Why, string? By);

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
    string? Evidence);

/// <summary>
/// The workspace detail page (screen D, APP-16): header, tabs 概要 | 規格 | 驗收, read from the hub's workspace
/// list and details slice. A singleton that subscribes to the hub once and shows one workspace at a time
/// (page-lifetime decision).
/// </summary>
public partial class WorkspaceDetailViewModel : ObservableObject, IWorkspaceOpener
{
    private const string VerifyPhase = "verify";

    private readonly ForgeHub _hub;
    private readonly IWorkspaceDetailSource _details;
    private readonly INavigationService _navigation;
    private readonly IFolderOpener _folders;
    private readonly ITerminalLauncher _terminal;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;
    private readonly IChatPanel? _chat;
    private readonly Func<string, WorkspaceAbandonDialogViewModel>? _abandonDialogs;

    // The last list row and details seen for the open workspace: they stay when it leaves the list (workspace-gone).
    private WorkspaceInfo? _workspace;
    private WorkspaceDetail? _detail;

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
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(localizer);
        _hub = hub;
        _details = details;
        _navigation = navigation;
        _folders = folders;
        _terminal = terminal;
        _localizer = localizer;
        _time = time;
        _chat = chat;
        _abandonDialogs = abandonDialogs;

        BackText = localizer.Get("wsDetail.back");
        OpenFolderText = localizer.Get("wsDetail.openFolder");
        OpenTerminalText = localizer.Get("wsDetail.openTerminal");
        AbandonText = localizer.Get("detail.abandon");
        SummaryTabText = localizer.Get("wsDetail.tab.summary");
        SpecTabText = localizer.Get("wsDetail.tab.spec");
        ChecksTabText = localizer.Get("wsDetail.tab.checks");
        LoadingText = localizer.Get("wsDetail.loading");
        NowTitle = localizer.Get("wsSummary.now");
        GoalTitle = localizer.Get("wsSummary.goal");
        NumbersTitle = localizer.Get("wsSummary.numbers");
        ProgressTitle = localizer.Get("wsSummary.progress");
        SpecGoalTitle = localizer.Get("wsSpec.goal");
        SpecOpenTitle = localizer.Get("wsSpec.open");
        SpecDecisionsTitle = localizer.Get("wsSpec.decisions");
        SpecAcceptanceTitle = localizer.Get("wsSpec.acceptance");
        RecommendedText = localizer.Get("wsSpec.recommended");
        WhyText = localizer.Get("wsSpec.why");
        ManualTitle = localizer.Get("wsChecks.manual");
        AutoTitle = localizer.Get("wsChecks.auto");
        GivenText = localizer.Get("wsChecks.given");

        // Every change rebuilds the open workspace, so relative times are at most one safety refresh old.
        // Of a conversation the page shows only whether the agent works: its other inputs change nothing here.
        hub.Changed += (_, e) =>
        {
            if (!e.IsConversationOnly)
            {
                Build(e.State);
            }
        };
    }

    public string BackText { get; }

    public string OpenFolderText { get; }

    public string OpenTerminalText { get; }

    /// <summary>放棄 (DetailAbandon).</summary>
    public string AbandonText { get; }

    public string SummaryTabText { get; }

    public string SpecTabText { get; }

    public string ChecksTabText { get; }

    public string LoadingText { get; }

    public string NowTitle { get; }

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

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenFolderCommand), nameof(OpenTerminalCommand), nameof(AbandonCommand))]
    private string? _workspaceId;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _branch = string.Empty;

    [ObservableProperty]
    private string _type = string.Empty;

    /// <summary>waiting, running, idle, or failed: the same state as the workspace's row in the list.</summary>
    [ObservableProperty]
    private string _stateKey = string.Empty;

    [ObservableProperty]
    private string _stateText = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<PhaseStepViewModel> _phases = [];

    /// <summary>The phase name, the phase bar's automation name.</summary>
    [ObservableProperty]
    private string _phaseText = string.Empty;

    [ObservableProperty]
    private DetailTab _selectedTab;

    /// <summary>"N 待決定" on the 規格 tab; null when Open is empty.</summary>
    [ObservableProperty]
    private string? _specBadge;

    /// <summary>"N 等你檢查" on the 驗收 tab; null when no manual case waits.</summary>
    [ObservableProperty]
    private string? _checksWaitingBadge;

    /// <summary>"N 未通過" on the 驗收 tab; null when no case failed at HEAD.</summary>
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
    private NowCardViewModel? _now;

    [ObservableProperty]
    private string _goal = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<NumberViewModel> _numbers = [];

    [ObservableProperty]
    private IReadOnlyList<ProgressLineViewModel> _progress = [];

    [ObservableProperty]
    private IReadOnlyList<OpenCardViewModel> _openCards = [];

    [ObservableProperty]
    private IReadOnlyList<DecisionItemViewModel> _decisions = [];

    [ObservableProperty]
    private IReadOnlyList<CaseItemViewModel> _cases = [];

    [ObservableProperty]
    private IReadOnlyList<CheckCaseViewModel> _manualCases = [];

    [ObservableProperty]
    private IReadOnlyList<CheckCaseViewModel> _autoCases = [];

    /// <summary>The 驗收 tab's hint outside phase verify; null in phase verify.</summary>
    [ObservableProperty]
    private string? _checksHint;

    /// <summary>The status banner; null before the details are read.</summary>
    public BannerViewModel? Banner => throw new NotImplementedException();

    /// <summary>True while the banner is running and Windows plays animations: the current Progress row pulses.</summary>
    public bool IsPulseEnabled => throw new NotImplementedException();

    /// <summary>"前面 N 步已完成" or "收起較早的步驟" (ProgressFoldToggle); null when nothing is folded before.</summary>
    public string? ProgressFoldText => throw new NotImplementedException();

    /// <summary>"後面還有 N 步" or "收起後面的步驟" (ProgressTodoToggle); null when nothing is folded after.</summary>
    public string? ProgressTodoText => throw new NotImplementedException();

    [RelayCommand]
    private void RunBannerAction() => throw new NotImplementedException();

    /// <summary>The banner's "另有 N 項待決定" chip: opens 規格.</summary>
    [RelayCommand]
    private void ShowOpen() => throw new NotImplementedException();

    [RelayCommand]
    private void ToggleProgressFold() => throw new NotImplementedException();

    [RelayCommand]
    private void ToggleProgressTodo() => throw new NotImplementedException();

    /// <summary>The open 放棄 confirmation (DetailAbandonDialog); null when none is open.</summary>
    [ObservableProperty]
    private WorkspaceAbandonDialogViewModel? _abandonDialog;

    /// <summary>Shows the workspace: picks the first tab by phase, asks for fresh details, and navigates here.</summary>
    public void Open(string workspaceId)
    {
        ArgumentNullException.ThrowIfNull(workspaceId);
        _workspace = null;
        _detail = null;

        // A confirmation left open belongs to the workspace shown before; one that runs finishes on its own.
        if (AbandonDialog is { IsBusy: false })
        {
            AbandonDialog = null;
        }

        WorkspaceId = workspaceId;
        Build(_hub.State);
        SelectedTab = _workspace?.Phase switch
        {
            "spec" => DetailTab.Spec,
            VerifyPhase => DetailTab.Checks,
            _ => DetailTab.Summary,
        };

        // The source never throws: a failed read reaches the hub as DetailsFailed and shows as ErrorText.
        _ = _details.RefreshDetailAsync(workspaceId);
        _chat?.Follow(workspaceId);
        _navigation.NavigateTo<WorkspaceDetailViewModel>();
    }

    [RelayCommand]
    private void Back() => _navigation.NavigateTo<WorkspacesViewModel>();

    [RelayCommand]
    private void SelectTab(DetailTab tab) => SelectedTab = tab;

    /// <summary>看對話 on the 現在 card while the agent works or is idle; null on the cards that have their own action.</summary>
    [ObservableProperty]
    private string? _nowChatText;

    [RelayCommand]
    private void ShowNowChat() => ShowChat(ChatFocus.None);

    private void ShowChat(ChatFocus focus)
    {
        if (WorkspaceId is { } id)
        {
            _chat?.Show(id, focus);
        }
    }

    /// <summary>The 現在 card's button: opens the card's tab, or the conversation where it needs the developer.</summary>
    [RelayCommand]
    private void RunNowAction()
    {
        if (Now?.ActionTab is { } tab)
        {
            SelectedTab = tab;
        }
        else if (Now?.ActionFocus is { } focus)
        {
            ShowChat(focus);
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

    private bool CanUseWorktree() => WorkspaceId is not null && !IsGone;

    // Rebuilds the page from the snapshot; the selected tab stays (page-lifetime decision).
    private void Build(HubState state)
    {
        if (WorkspaceId is not { } id)
        {
            return;
        }

        var listed = state.Workspaces.FirstOrDefault(w => string.Equals(w.Id, id, StringComparison.Ordinal));
        if (listed is not null)
        {
            _workspace = listed;
            _detail = state.Details.GetValueOrDefault(id);
        }

        var status = _workspace is null ? null : WorkspaceStatus.Of(state, _workspace);
        IsGone = listed is null;
        GoneText = IsGone ? _localizer.Get("wsDetail.gone") : null;
        BuildHeader(_workspace, status);

        var req = _detail?.Req;
        IsLoading = req is null && _detail?.Error is null && !IsGone;
        // Once the workspace has ended, the gone line says why; a read that failed on its deleted worktree would
        // blame the CLI instead.
        ErrorText = !IsGone && _detail?.Error is { } error ? _localizer.Format("wsDetail.error", error) : null;
        if (_workspace is not { } workspace || status is null || req is null)
        {
            ClearContent();
            return;
        }

        var checks = Checks(workspace.Phase, req, _detail?.Verify);
        var waiting = checks.Count(c => c.Result == CaseResult.WaitingForYou);
        var failed = checks.Count(c => c.Result == CaseResult.Fail);
        var open = req.Open.Count;
        SpecBadge = open > 0 ? _localizer.Format("wsDetail.badge.open", open) : null;
        ChecksWaitingBadge = waiting > 0 ? _localizer.Format("wsDetail.badge.waiting", waiting) : null;
        ChecksFailedBadge = failed > 0 ? _localizer.Format("wsDetail.badge.failed", failed) : null;

        Now = NowCard(state, workspace.Id, status, req, waiting);
        NowChatText = Now.ActionText is null ? _localizer.Get("wsSummary.now.showChat") : null;
        Goal = req.Goal;
        Numbers =
        [
            new("decisions", req.Decisions.Count.ToString(CultureInfo.InvariantCulture), _localizer.Get("wsSummary.decisions"), DetailTab.Spec),
            new("open", open.ToString(CultureInfo.InvariantCulture), _localizer.Get("wsSummary.open"), DetailTab.Spec),
            new("passed", $"{checks.Count(c => c.Result == CaseResult.Pass)}/{checks.Count}", _localizer.Get("wsSummary.passed"), DetailTab.Checks),
        ];
        Progress = ProgressLines(req.Progress);
        OpenCards = [.. req.Open.Select(o => OpenCard(o, req.Open))];
        Decisions = [.. req.Decisions.Select(d => new DecisionItemViewModel(d.Name, d.Decision ?? string.Empty, d.Why, d.By))];
        Cases = [.. req.Acceptance.Select(c => new CaseItemViewModel(c.Id, c.Level, c.Given, Numbered(c.Steps), c.Evidence))];
        ManualCases = [.. checks.Where(c => IsManual(c.Level))];
        AutoCases = [.. checks.Where(c => !IsManual(c.Level))];
        ChecksHint = workspace.Phase == VerifyPhase ? null : _localizer.Format("wsChecks.hint", workspace.Phase);
    }

    private void BuildHeader(WorkspaceInfo? workspace, WorkspaceStatus? status)
    {
        if (workspace is null || status is null)
        {
            Title = Branch = Type = StateKey = StateText = PhaseText = string.Empty;
            Phases = [];
            return;
        }

        Title = workspace.Title;
        Branch = workspace.Branch;
        Type = workspace.Type;
        StateKey = WorkspacesViewModel.StateKey(status.Activity);
        StateText = _localizer.Get("workspaces.state." + StateKey);
        PhaseText = workspace.Phase;
        var segments = WorkspacesViewModel.Segments(workspace.Phase);
        Phases = [.. WorkspacesViewModel.Phases.Select((name, k) => new PhaseStepViewModel(name, segments[k]))];
    }

    private void ClearContent()
    {
        SpecBadge = ChecksWaitingBadge = ChecksFailedBadge = ChecksHint = null;
        Now = null;
        NowChatText = null;
        Goal = string.Empty;
        Numbers = [];
        Progress = [];
        OpenCards = [];
        Decisions = [];
        Cases = [];
        ManualCases = [];
        AutoCases = [];
    }

    // The first rule that applies (now-card decision; the app's session: entry-points and now-card-failed decisions).
    private NowCardViewModel NowCard(HubState state, string workspaceId, WorkspaceStatus status, ReqView req, int waitingManual)
    {
        var session = WorkspaceSessions.Find(state, workspaceId);
        if (session is not null && state.Permissions.FirstOrDefault(p => p.Ask.SessionId == session.SessionId) is { } permission)
        {
            return new(_localizer.Format("wsSummary.now.permission", permission.Ask.ToolName), null, true, _localizer.Get("wsSummary.now.goToChat"), null)
            {
                ActionFocus = ChatFocus.Permission,
            };
        }

        var time = status.At is { } at
            ? _localizer.Format("workspaces.updated", WorkspacesViewModel.Ago(_localizer, _time, at))
            : null;
        if (status.Activity == SessionActivity.Failed)
        {
            return new(_localizer.Get("wsSummary.now.failed"), time, true, _localizer.Get("inbox.failed.log"), null)
            {
                ActionFocus = ChatFocus.End,
            };
        }

        // The app's own wait is the permission prompt above.
        if (status.Activity == SessionActivity.Waiting)
        {
            return new(_localizer.Get("wsSummary.now.terminalWaiting"), time, true, null, null);
        }

        var unlocked = req.Open.Count(o => !IsLocked(o, req.Open));
        if (unlocked > 0)
        {
            return new(_localizer.Format("wsSummary.now.open", unlocked), null, true, _localizer.Get("wsSummary.now.goToSpec"), DetailTab.Spec);
        }

        // WaitingForYou exists in phase verify only; a manual case that failed at HEAD waits for the agent.
        if (waitingManual > 0)
        {
            return new(_localizer.Format("wsSummary.now.manual", waitingManual), null, true, _localizer.Get("wsSummary.now.startChecks"), DetailTab.Checks);
        }

        var text = status.Activity != SessionActivity.Working ? "wsSummary.now.idle"
            : status.IsTerminal ? "wsSummary.now.running"
            : "wsSummary.now.working";
        return new(_localizer.Get(text), null, false, null, null);
    }

    // An entry is locked while its after: names another entry still in Open.
    private static bool IsLocked(OpenView entry, IReadOnlyList<OpenView> open) =>
        entry.After is { } after && open.Any(o => !ReferenceEquals(o, entry) && string.Equals(o.Name, after, StringComparison.Ordinal));

    private OpenCardViewModel OpenCard(OpenView entry, IReadOnlyList<OpenView> open)
    {
        var locked = IsLocked(entry, open);
        var recommend = entry.Recommend?.Trim();
        return new OpenCardViewModel(
            entry.Name,
            entry.Question ?? string.Empty,
            [.. entry.Options.Select(o => new OptionViewModel(o, recommend is not null && string.Equals(o.Trim(), recommend, StringComparison.Ordinal)))],
            entry.Why,
            locked,
            locked ? _localizer.Format("wsSpec.locked", entry.After!) : null);
    }

    // Top-level steps, plus the sub-steps of the current step's top-level step (progress-shape decision).
    private static IReadOnlyList<ProgressLineViewModel> ProgressLines(ProgressView progress)
    {
        var steps = progress.Steps;
        var current = steps.FirstOrDefault(s => s.Status == "doing")
            ?? (progress.Next is { } next ? steps.FirstOrDefault(s => s.Id == next) : null);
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
            lines.Add(new ProgressLineViewModel(step.Id, step.Depth, step.Text, mark, isCurrent ? step.Note : null));
        }

        return lines;
    }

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

    // The req's cases in Acceptance order, each with its newest result from verify list (case-results decision).
    private List<CheckCaseViewModel> Checks(string phase, ReqView req, VerifyList? verify)
    {
        var inVerify = phase == VerifyPhase;
        var results = new Dictionary<string, CaseVerification>(StringComparer.Ordinal);
        foreach (var verification in verify?.Cases ?? [])
        {
            results.TryAdd(verification.Id, verification);
        }

        return [.. req.Acceptance.Select(c => Check(c, results.GetValueOrDefault(c.Id), inVerify))];
    }

    private CheckCaseViewModel Check(CaseView item, CaseVerification? verification, bool inVerify)
    {
        var level = item.Level ?? verification?.Level;
        var manual = IsManual(level);
        var latest = verification?.Latest;
        var result = latest is null
            ? manual ? inVerify ? CaseResult.WaitingForYou : CaseResult.LaterPhase : CaseResult.NotRun
            : !verification!.AtHead
                ? manual && inVerify ? CaseResult.WaitingForYou : CaseResult.Old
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
        var shown = latest is not null && result != CaseResult.WaitingForYou ? latest : null;
        var waiting = result == CaseResult.WaitingForYou;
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

    private static bool IsManual(string? level) => string.Equals(level, "manual", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<string> Numbered(IReadOnlyList<string> steps) => [.. steps.Select((s, k) => $"{k + 1}. {s}")];
}
