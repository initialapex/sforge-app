using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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
/// The 現在 card: <see cref="NeedsYou"/> draws it orange; <see cref="ActionText"/> and <see cref="ActionTab"/> are
/// set together when the card has a button.
/// </summary>
public sealed record NowCardViewModel(string Text, string? TimeText, bool NeedsYou, string? ActionText, DetailTab? ActionTab);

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
    private readonly ForgeHub _hub;
    private readonly IWorkspaceDetailSource _details;
    private readonly INavigationService _navigation;
    private readonly IFolderOpener _folders;
    private readonly ITerminalLauncher _terminal;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;

    public WorkspaceDetailViewModel(
        ForgeHub hub,
        IWorkspaceDetailSource details,
        INavigationService navigation,
        IFolderOpener folders,
        ITerminalLauncher terminal,
        Localizer localizer,
        TimeProvider time)
    {
        _hub = hub;
        _details = details;
        _navigation = navigation;
        _folders = folders;
        _terminal = terminal;
        _localizer = localizer;
        _time = time;
    }

    public string BackText => string.Empty;

    public string OpenFolderText => string.Empty;

    public string OpenTerminalText => string.Empty;

    public string SummaryTabText => string.Empty;

    public string SpecTabText => string.Empty;

    public string ChecksTabText => string.Empty;

    [ObservableProperty]
    private string? _workspaceId;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _branch = string.Empty;

    [ObservableProperty]
    private string _type = string.Empty;

    /// <summary>waiting, running, or idle: the same state as the workspace's row in the list.</summary>
    [ObservableProperty]
    private string _stateKey = string.Empty;

    [ObservableProperty]
    private string _stateText = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<PhaseStepViewModel> _phases = [];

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

    /// <summary>Shows the workspace: picks the first tab by phase, asks for fresh details, and navigates here.</summary>
    public void Open(string workspaceId) => throw new NotImplementedException();

    [RelayCommand]
    private void Back() => throw new NotImplementedException();

    [RelayCommand]
    private void SelectTab(DetailTab tab) => throw new NotImplementedException();

    /// <summary>The 現在 card's button: opens the card's tab.</summary>
    [RelayCommand]
    private void RunNowAction() => throw new NotImplementedException();

    [RelayCommand]
    private void OpenFolder() => throw new NotImplementedException();

    [RelayCommand]
    private void OpenTerminal() => throw new NotImplementedException();
}
