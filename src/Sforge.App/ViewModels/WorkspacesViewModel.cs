using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>One segment of the six-segment phase bar.</summary>
public enum PhaseSegment
{
    Todo,
    Done,
    Current,
}

/// <summary>
/// The workspaces page: the list, and beside it the content or the chat of the selected row (right-side-structure). In a group
/// what waits in every repository stands on top, then a section per repository (group-list-order); without one the groups are
/// 等你 / 停下來了 / 執行中 / 閒置. What waits, its order and its words come from <see cref="WorkRows"/>. A singleton that
/// subscribes to the hub once (threading-and-lifetime decision).
/// </summary>
/// <remarks>
/// The rows are derived again on every hub change. The View keeps their controls by AutomationId.
/// </remarks>
public partial class WorkspacesViewModel : ObservableObject
{
    /// <summary>The phases of the bar, in order; any other phase shows its name and no filled segment.</summary>
    internal static readonly string[] Phases = ["spec", "target", "implement", "verify", "integrate", "pr"];

    /// <summary>The groups in the order the page shows them.</summary>
    private static readonly string[] GroupOrder = ["waiting", "paused", "running", "idle"];

    /// <summary>A section with more idle rows than this shows only the first <see cref="IdleShown"/>.</summary>
    private const int IdleAllowed = 3;

    internal const int IdleShown = 2;

    private readonly ForgeHub _hub;
    private readonly IWorkspaceSource _source;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;

    // The new-task box (new-task-entry); null in the constructors without it.
    private readonly IConversations? _conversations;
    private readonly IClaudeAvailability? _claude;

    // The repository sections of an open group (workspaces-multi-repo).
    private readonly IOpenGroup? _openGroup;
    private readonly ICollapsedRepositories? _collapsed;
    private readonly IFileSystem? _files;

    // The new tasks that are not sent, of the group's repositories that are not shown.
    private readonly KeptByRepository<NewTaskDraft> _drafts;

    // The sections that show every idle row.
    private readonly HashSet<string> _showsIdle = new(RepositoryPaths.Comparer);

    private readonly WaitingRows? _waiting;
    private readonly Countdowns? _countdowns;

    private readonly IWorkspaceOpener? _opener;
    private readonly IChatPanel? _chat;
    private readonly RightSide _right;
    private readonly IArchiveReader? _archive;
    private readonly INotificationService? _notifications;

    // What the live list shows; the page shows it while 進行中 is selected.
    private int _liveCount;
    private bool _liveLoading;
    private bool _liveEmpty;
    private string? _liveError;

    // Where the rows that show stand: their group and their place; empty when they take the places of the rule.
    private Dictionary<string, (string GroupKey, int Place)> _places = new(StringComparer.Ordinal);

    // What every workspace says was read once: before that the rows have no order that is worth keeping.
    private bool _isOrderKnown;

    private string? _groupId;
    private bool _isRefreshing;

    // Where the new task starts when the developer picked another repository than the current one; and whether the page
    // itself changes the choice.
    private string? _chosenPath;
    private bool _isChoosing;

    public WorkspacesViewModel(ForgeHub hub, IWorkspaceSource source, Localizer localizer, TimeProvider time)
        : this(hub, source, localizer, time, null)
    {
    }

    /// <summary>
    /// With <paramref name="opener"/>, which shows a workspace's content (screen D), and <paramref name="chat"/>, its agent's
    /// conversation.
    /// </summary>
    public WorkspacesViewModel(ForgeHub hub, IWorkspaceSource source, Localizer localizer, TimeProvider time, IWorkspaceOpener? opener, IChatPanel? chat = null)
        : this(hub, source, localizer, time, opener, chat, null, null, null)
    {
    }

    /// <summary>
    /// The container's constructor: <paramref name="archive"/> reads the finished workshops of 已結束 (archive-reads). The
    /// new-task box (new-task-entry) has <paramref name="conversations"/>, which starts the chat, and <paramref name="claude"/>,
    /// which says whether Claude Code was found. <paramref name="groups"/> gives the repository sections,
    /// <paramref name="collapsed"/> which of them are closed, and <paramref name="files"/> whether a repository's folder is
    /// there. <paramref name="right"/> is what stands beside the list, which the opener and the chat share.
    /// </summary>
    public WorkspacesViewModel(
        ForgeHub hub,
        IWorkspaceSource source,
        Localizer localizer,
        TimeProvider time,
        IWorkspaceOpener? opener,
        IChatPanel? chat,
        IArchiveReader? archive,
        IConversations? conversations,
        IClaudeAvailability? claude,
        IOpenGroup? groups = null,
        ICollapsedRepositories? collapsed = null,
        IFileSystem? files = null,
        INotificationService? notifications = null,
        QuestionDesk? desk = null,
        WaitDesk? waits = null,
        RightSide? right = null)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(localizer);
        if (groups is not null)
        {
            ArgumentNullException.ThrowIfNull(files);
        }

        _hub = hub;
        _source = source;
        _localizer = localizer;
        _time = time;
        _opener = opener;
        _chat = chat;
        _archive = archive;
        _conversations = conversations;
        _notifications = notifications;
        _right = right ?? new RightSide();
        _claude = claude;
        _openGroup = groups;
        _collapsed = collapsed;
        _files = files;
        _drafts = new(hub.State.RepositoryPath);
        _waiting = waits is null ? null : new WaitingRows(waits, () => Build(_hub.State));
        _countdowns = desk is null ? null : new Countdowns(desk, hub, time, localizer);
        Title = localizer.Get("nav.workspaces");
        RefreshLabel = localizer.Get("workspaces.refresh");
        _loadingText = localizer.Get("workspaces.loading");
        _emptyText = localizer.Get("workspaces.empty");
        OpenLabel = localizer.Get("workspaces.open");
        ContentLabel = localizer.Get("workspaces.content");
        NextLabel = localizer.Get("workspaces.next");
        NewOrderLabel = localizer.Get("row.newOrder");
        ChatLabel = localizer.Get("workspaces.chat");
        ActiveFilterText = localizer.Get("finished.filter.active");
        FinishedFilterText = localizer.Get("finished.filter.finished");
        ClearSearchText = localizer.Get("finished.search.clear");
        if (claude is not null)
        {
            claude.Changed += (_, _) =>
            {
                OnPropertyChanged(nameof(IsNewTaskAvailable));
                OnPropertyChanged(nameof(NewTaskUnavailableText));
                StartNewTaskCommand.NotifyCanExecuteChanged();
            };
        }

        // Relative times are recomputed on every hub change, so they are at most one safety refresh (60 s) old.
        // Of a conversation the rows show only whether the agent works: its other inputs (many a second) do not rebuild them.
        // A chat that links to its workspace through its own stream (link-on-enter) changes a row too: its new task's row
        // becomes the workspace's.
        hub.Changed += (_, e) =>
        {
            if (!e.IsConversationOnly)
            {
                Build(e.State);
            }
        };
        if (groups is not null)
        {
            groups.Changed += (_, _) => Build(_hub.State);
        }

        _right.Changed += (_, _) => OnRightChanged();
        Build(hub.State);
        ShowRight();
    }

    /// <summary>What is next of all that waits; null without what waits on the detail page.</summary>
    internal WaitingRows? Waiting => _waiting;

    public string Title { get; }

    public string RefreshLabel { get; }

    /// <summary>True while the developer uses the list, with the pointer over it or keys in it: its rows keep their places (no-reorder-in-use decision).</summary>
    [ObservableProperty]
    private bool _isListInUse;

    /// <summary>順序有更新 (WorkspacesApplyOrder).</summary>
    public string NewOrderLabel { get; }

    /// <summary>順序有更新: the rows would stand in another order now (reorder-hold decision).</summary>
    [ObservableProperty]
    private bool _hasNewOrder;

    /// <summary>順序有更新, F5 and 重新整理: the rows take their new places.</summary>
    [RelayCommand]
    private void ApplyOrder()
    {
        _places.Clear();
        Build(_hub.State);
    }

    partial void OnIsListInUseChanged(bool value)
    {
        if (!value)
        {
            ApplyOrder();
        }
    }

    /// <summary>WorkspacesLoading; it follows the filter.</summary>
    [ObservableProperty]
    private string _loadingText;

    /// <summary>WorkspacesEmpty; it follows the filter.</summary>
    [ObservableProperty]
    private string _emptyText;

    /// <summary>The list from top to bottom: the headers and the rows, of 進行中 or of 已結束.</summary>
    [ObservableProperty]
    private IReadOnlyList<IListRow> _items = [];

    /// <summary>The groups that have rows, in the order 等你, 停下來了, 執行中, 閒置; in a group of repositories only 等你, of all of them.</summary>
    [ObservableProperty]
    private IReadOnlyList<WorkspaceGroupViewModel> _groups = [];

    /// <summary>One section per repository of the open group, in its order; empty without a group (workspaces-multi-repo).</summary>
    [ObservableProperty]
    private IReadOnlyList<WorkspaceRepositoryViewModel> _repositories = [];

    /// <summary>"✓ 沒有事等你。…" (WorkspacesNothingWaiting); null while something waits or an agent stopped.</summary>
    [ObservableProperty]
    private string? _nothingWaitingText;

    /// <summary>The repositories a new task can start in (NewTaskRepoComboBox); empty without a group.</summary>
    [ObservableProperty]
    private IReadOnlyList<RepositoryChoice> _newTaskRepositories = [];

    /// <summary>Where the next new task starts: the current repository until the developer picks another one.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartNewTaskCommand))]
    private RepositoryChoice? _newTaskRepository;

    /// <summary>In a group: the row to open, which the window does after it switched to the row's repository.</summary>
    public event EventHandler<OpenTarget>? OpenRequested;

    /// <summary>WorkspaceRepoToggle-…: collapses or expands the section; kept on this computer.</summary>
    [RelayCommand]
    private void ToggleRepository(WorkspaceRepositoryViewModel section)
    {
        _collapsed?.Set(section.Path, !section.IsCollapsed);
        Build(_hub.State);
    }

    /// <summary>全部收合 or 全部展開 (WorkspaceReposToggleAll); null when no section has rows, and without a group.</summary>
    [ObservableProperty]
    private string? _toggleAllText;

    /// <summary>WorkspaceReposToggleAll: collapses every section, or expands them when all are collapsed.</summary>
    [RelayCommand]
    private void ToggleAllRepositories()
    {
        var sections = Repositories.Where(s => s.HasRows).ToList();
        var isCollapsed = !sections.All(s => s.IsCollapsed);
        sections.ForEach(s => _collapsed?.Set(s.Path, isCollapsed));
        Build(_hub.State);
    }

    /// <summary>WorkspaceRepoMore-…: shows every idle workspace of the section.</summary>
    [RelayCommand]
    private void ShowIdle(WorkspaceRepositoryViewModel section)
    {
        _showsIdle.Add(section.Path);
        Build(_hub.State);
    }

    /// <summary>WorkspaceRepoFix-…: the check page of the repository, or the editor of the group when its folder is gone.</summary>
    [RelayCommand]
    private void FixRepository(WorkspaceRepositoryViewModel section) => OpenRequested?.Invoke(this, new RepositoryTarget(section.Path));

    /// <summary>The number of workspaces of the selected filter (the rows the search leaves), shown next to the title.</summary>
    [ObservableProperty]
    private int _count;

    /// <summary>
    /// False while the list loads, and under 已結束 when its first archive list failed or the CLI is too old: there is
    /// no number to show then, and 0 would say the archive is empty (WorkspacesCount).
    /// </summary>
    [ObservableProperty]
    private bool _isCountShown;

    /// <summary>"剛剛更新", "3 分鐘前更新", or "正在更新…"; empty before the first list.</summary>
    [ObservableProperty]
    private string _refreshText = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isEmpty;

    /// <summary>"無法讀取工作區：…" after a failed list; null otherwise.</summary>
    [ObservableProperty]
    private string? _errorText;

    /// <summary>重新整理: the live lists under 進行中, the archives under 已結束 (archive-reads).</summary>
    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (ShowFinished)
        {
            await ReadArchivesAsync().ConfigureAwait(true);
            return;
        }

        ApplyOrder();
        if (_openGroup?.Current is null)
        {
            await _source.RefreshAsync().ConfigureAwait(true);
            ApplyOrder();
            return;
        }

        _isRefreshing = true;
        try
        {
            await Task.WhenAll(_source.RefreshAsync(), _openGroup.RefreshAsync()).ConfigureAwait(true);
        }
        finally
        {
            _isRefreshing = false;
            ApplyOrder();
        }
    }

    /// <summary>開啟 of a row.</summary>
    public string OpenLabel { get; }

    /// <summary>The 對話 button of a row (entry-points decision).</summary>
    public string ChatLabel { get; }

    /// <summary>WorkspaceChat-… and PendingChat-…: the conversation of the row's agent, beside the list.</summary>
    [RelayCommand]
    private void Chat(WorkRowView row) => Go(row.ChatTarget);

    /// <summary>A click on the row, Enter, and 開啟.</summary>
    [RelayCommand]
    private void Open(IOpenableRow row)
    {
        switch (row)
        {
            case WorkRowView work:
                Go(work.Target);
                break;
            case FinishedRowViewModel finished:
                Go(new FinishedTarget(finished.Repository ?? string.Empty, finished.Id));
                break;
        }
    }

    // In a group the window opens it, after it switched to the target's repository.
    private void Go(OpenTarget target)
    {
        if (_openGroup?.Current is not null)
        {
            OpenRequested?.Invoke(this, target);
        }
        else if (_opener is not null && _chat is not null)
        {
            new OpenTargets(_opener, _chat).Show(target);
        }
    }

    /// <summary>The new-task box (NewTaskBox): one sentence of what to do (new-task-entry).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartNewTaskCommand))]
    private string _newTaskText = string.Empty;

    /// <summary>True while 進行中 is selected: the new-task box shows only there (NewTaskPanel).</summary>
    public bool IsNewTaskVisible => !ShowFinished;

    /// <summary>False when Claude Code was not found: the box and 開始 are disabled and the reason shows.</summary>
    public bool IsNewTaskAvailable => _claude?.IsAvailable ?? true;

    /// <summary>The reason the box is disabled (NewTaskUnavailableText); null while it is available.</summary>
    public string? NewTaskUnavailableText => IsNewTaskAvailable ? null : _localizer.Get("workspaces.newTask.unavailable");

    /// <summary>The box's placeholder.</summary>
    public string NewTaskPlaceholder => _localizer.Get("workspaces.newTask.placeholder");

    /// <summary>The hint under the box (NewTaskHint).</summary>
    public string NewTaskHint => _localizer.Get(_openGroup?.Current is null ? "workspaces.newTask.hint" : "workspaces.newTask.hintGroup");

    /// <summary>The label of NewTaskRepoComboBox.</summary>
    public string NewTaskRepositoryLabel => _localizer.Get("workspaces.newTask.repository");

    /// <summary>The 開始 button (NewTaskStart).</summary>
    public string NewTaskStartLabel => _localizer.Get("workspaces.newTask.start");

    /// <summary>
    /// Ctrl+Enter and 開始: starts a chat that opens a new task in the chosen repository, clears the box, and shows the chat
    /// beside the list, in its repository. A start that failed keeps the text and the choice, so nothing typed is lost.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanStartNewTask))]
    private async Task StartNewTaskAsync()
    {
        var home = RepositoryHome.Of(_hub);
        var chosen = NewTaskRepository;
        var text = NewTaskText;
        var id = await _conversations!.StartNewTaskAsync(chosen?.Path, text.Trim()).ConfigureAwait(true);
        if (id is not { } session)
        {
            return;
        }

        // The box shows the text of another repository by now; the developer is somewhere else.
        if (!home.IsCurrent)
        {
            if (_drafts.Of(home.Repository)?.Text == text)
            {
                _drafts.Put(home.Repository, new NewTaskDraft(string.Empty, null));
            }

            return;
        }

        // What was typed while it started stays.
        if (string.Equals(NewTaskText, text, StringComparison.Ordinal))
        {
            NewTaskText = string.Empty;
            Choose(null);
        }

        Go(new ChatTarget(chosen?.Path ?? home.Repository ?? string.Empty, session));
    }

    private bool CanStartNewTask() =>
        _conversations is not null && IsNewTaskAvailable && NewTaskRepository is not { CanStart: false } && !string.IsNullOrWhiteSpace(NewTaskText);

    // The list of the combo box clears the choice while it gets new items; the page keeps it.
    partial void OnNewTaskRepositoryChanged(RepositoryChoice? value)
    {
        if (!_isChoosing && value is not null)
        {
            _chosenPath = RepositoryPaths.Same(value.Path, _hub.State.RepositoryPath) ? null : value.Path;
        }
    }

    // The repository at the path, else the current one.
    private void Choose(string? path)
    {
        _chosenPath = path;
        _isChoosing = true;
        NewTaskRepository = NewTaskRepositories.FirstOrDefault(r => RepositoryPaths.Same(r.Path, path))
            ?? NewTaskRepositories.FirstOrDefault(r => RepositoryPaths.Same(r.Path, _hub.State.RepositoryPath));
        _isChoosing = false;
    }

    /// <summary>True while 已結束 is selected; false (進行中) at the start (finished-design).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowActive))]
    [NotifyPropertyChangedFor(nameof(IsNewTaskVisible))]
    private bool _showFinished;

    /// <summary>True while 進行中 is selected: the other radio button of the filter.</summary>
    public bool ShowActive
    {
        get => !ShowFinished;
        set => ShowFinished = !value;
    }

    // The count, states and texts of the selected filter.
    private void ShowView()
    {
        var group = _openGroup?.Current;
        if (!ShowFinished)
        {
            Count = _liveCount;
            IsLoading = _liveLoading;
            IsEmpty = _liveEmpty;
            ErrorText = _liveError;
            IsCountShown = !IsLoading && (Repositories.Count == 0 || Repositories.Any(r => !r.IsReading));
            LoadingText = _localizer.Get("workspaces.loading");
            EmptyText = _localizer.Get("workspaces.empty");
            ShowItems();
            return;
        }

        Count = FinishedGroups.Sum(g => g.Count);
        IsLoading = _archivesToCome > 0 && _archives.Count == 0;
        ErrorText = FinishedErrorText();
        IsEmpty = _archivesToCome == 0 && _archives.Count > 0 && _archives.Values.All(a => a.Count == 0) && ErrorText is null;
        IsCountShown = !IsLoading && _archives.Count > 0;
        LoadingText = _localizer.Get("finished.loading");
        EmptyText = _localizer.Get(group is null ? "finished.empty" : "finished.emptyGroup");
        ShowItems();
    }

    private void ShowItems()
    {
        Items = ShowFinished
            ? [.. FinishedGroups.SelectMany(g => g.Rows.Select(r => (IListRow)(r with { Shows = ShownOf(r.Repository, r.Id, null, isFinished: true) })).Prepend(g))]
            : [.. Groups.SelectMany(g => g.Items.Prepend<IListRow>(g)), .. Repositories.SelectMany(SectionItems)];
        ShowNone();
    }

    private static IEnumerable<IListRow> SectionItems(WorkspaceRepositoryViewModel section) =>
        section.IsCollapsed ? [section]
        : section.MoreText is null ? [section, .. section.Groups.SelectMany(g => g.Items)]
        : [section, .. section.Groups.SelectMany(g => g.Items), new MoreRowsViewModel(section)];

    /// <summary>The bar's six segments: done before the phase, current at it, todo after; a phase outside the six fills none.</summary>
    internal static IReadOnlyList<PhaseSegment> Segments(string phase)
    {
        var at = Array.IndexOf(Phases, phase);
        return [.. Phases.Select((_, k) => at < 0 || k > at ? PhaseSegment.Todo : k < at ? PhaseSegment.Done : PhaseSegment.Current)];
    }

    /// <summary>The phase in the language of the app; an unknown phase as it is.</summary>
    internal static string PhaseName(Localizer localizer, string phase) => Phases.Contains(phase) ? localizer.Get("phase." + phase) : phase;

    /// <summary>The key of a <see cref="WorkspaceAttention"/> in the list: waiting, running, idle, or failed.</summary>
    internal static string StateKey(SessionActivity activity) => activity switch
    {
        SessionActivity.Waiting => "waiting",
        SessionActivity.Working => "running",
        SessionActivity.Failed => "failed",
        _ => "idle",
    };

    /// <summary>剛剛 under a minute, then whole minutes, hours (under a day), and days.</summary>
    internal static string Ago(Localizer localizer, TimeProvider time, DateTimeOffset at)
    {
        var age = time.GetUtcNow() - at;
        return age < TimeSpan.FromMinutes(1) ? localizer.Get("time.justNow")
            : age < TimeSpan.FromHours(1) ? localizer.Format("time.minutes", (int)age.TotalMinutes)
            : age < TimeSpan.FromDays(1) ? localizer.Format("time.hours", (int)age.TotalHours)
            : localizer.Format("time.days", (int)age.TotalDays);
    }

    private void Build(HubState state)
    {
        var group = _openGroup?.Current;
        if (group?.Id != _groupId)
        {
            _groupId = group?.Id;
            _isOrderKnown = false;
            _showsIdle.Clear();
            _countdowns?.Release();
            OnPropertyChanged(nameof(NewTaskHint));
        }

        TrackArchive(state);
        TrackRight(state);
        var parts = group is null ? [] : GroupRepository.Of(state, group, _files!);
        BuildNewTask(state, parts);
        if (group is null)
        {
            BuildSingle(state);
        }
        else
        {
            BuildSections(state, parts);
        }

        ShowView();

        // From top to bottom, also what a collapsed section hides.
        _waiting?.Settle([.. Groups.Concat(Repositories.SelectMany(r => r.Groups)).SelectMany(g => g.Items)
            .Select(r => new ListStop(r.AutomationId, r.IsWaiting && r.Countdown is null))]);
    }

    private void BuildSingle(HubState state)
    {
        var rows = WithWaiting([.. WorkRows.Of(state).Select(r => Row(state, r, state.RepositoryPath, null)).OfType<LiveRow>()]);
        Repositories = [];
        ToggleAllText = null;
        var standing = Stand(rows, hidesIdle: false, state.Loaded && HasDetails(state));
        Groups = GroupsOf(standing.Shown, _ => 0);
        _liveCount = rows.Count;
        _liveLoading = state.RepositoryPath is not null && !state.Loaded;
        _liveEmpty = state.Loaded && rows.Count == 0;
        _liveError = state.Error is { } error ? _localizer.Format("workspaces.error", error) : null;

        // A list alone, without what each workspace says, would read as "nothing waits"; so would an agent that stopped.
        NothingWaitingText = state.Loaded && rows.Count > 0 && !rows.Exists(AsksForMore) && HasDetails(state)
            ? _localizer.Get("workspaces.nothingWaiting")
            : null;
        RefreshText = state.Refreshing ? _localizer.Get("workspaces.refreshing")
            : state.RefreshedAt is { } at ? _localizer.Format("workspaces.refreshed", Ago(at))
            : string.Empty;
    }

    private void BuildSections(HubState state, List<GroupRepository> parts)
    {
        var known = parts.FindAll(p => p.State is not null);
        var rows = WithWaiting([.. WorkRows.Of(state, [.. known.Select(p => p.Path)])
            .Select(r => (Part: known.Find(p => RepositoryPaths.Same(p.Path, r.Repository))!, r.Row))
            .Where(r => r.Part.Shows(r.Row))
            .Select(r => Row(r.Part.State!, r.Row, r.Part.Path, r.Part.Key)).OfType<LiveRow>()]);
        var standing = Stand(rows, hidesIdle: true, parts.TrueForAll(p => !p.IsReading && (p.State is null || HasDetails(p.State))));
        Groups = GroupsOf(standing.Shown.FindAll(r => r.GroupKey == "waiting"), _ => 0);
        NothingWaitingText = !parts.Exists(p => p.IsReading) && rows.Count > 0 && !rows.Exists(AsksForMore) ? _localizer.Get("workspaces.nothingWaiting") : null;
        Repositories = [.. parts.Select(p => Section(p, rows.FindAll(r => IsOf(r, p)), standing.Shown.FindAll(r => IsOf(r, p) && r.GroupKey != "waiting")))];
        var sections = Repositories.Where(s => s.HasRows).ToList();
        ToggleAllText = sections.Count == 0 ? null : _localizer.Get(sections.TrueForAll(s => s.IsCollapsed) ? "workspaces.expandAll" : "workspaces.collapseAll");
        _liveCount = rows.Count;
        (_liveLoading, _liveEmpty, _liveError) = (false, false, null);
        RefreshText = _isRefreshing || state.Refreshing || parts.Exists(p => p.IsReading)
            ? _localizer.Get("workspaces.refreshing")
            : GroupRepository.RefreshText(parts, _localizer, _time);

        static bool IsOf(LiveRow row, GroupRepository part) => RepositoryPaths.Same(row.View.Repository, part.Path);
    }

    private static bool AsksForMore(LiveRow row) => row.View.IsWaiting || row.GroupKey is "waiting" or "paused";

    private static bool HasDetails(HubState state) => state.Workspaces.All(w => state.Details.ContainsKey(w.Id));

    // Where the rows stand: by the group of their state, a new task before the others there. While the list is in use they
    // keep their group and their place, also when they begin to wait; new ones come after the others of their repository
    // (no-reorder-in-use, hold-details decisions).
    private Standing Stand(List<LiveRow> rows, bool hidesIdle, bool isRead)
    {
        var ruled = Ordered(rows, _ => 0);
        var hidden = hidesIdle ? rows.GroupBy(r => r.View.Repository ?? string.Empty, RepositoryPaths.Comparer).SelectMany(HiddenIdle).ToHashSet(StringComparer.Ordinal) : [];
        var shown = ruled.FindAll(r => !hidden.Contains(r.Key));
        var standing = shown;
        if (IsListInUse && _isOrderKnown && rows.Exists(r => _places.ContainsKey(r.Key)))
        {
            standing = Ordered(
                [.. ruled.Where(r => _places.ContainsKey(r.Key) || !hidden.Contains(r.Key)).Select(r => r with { GroupKey = HeldGroup(r, rows) })],
                r => _places.TryGetValue(r.Key, out var place) ? place.Place : int.MaxValue);
        }

        _isOrderKnown |= isRead;

        // The sections do not stand in each other's order, so only a change inside one is a new order.
        HasNewOrder = !InPlaces(standing).SequenceEqual(InPlaces(shown));
        _places = standing.DistinctBy(r => r.Key).Select((r, i) => (r.Key, r.GroupKey, Place: i)).ToDictionary(r => r.Key, r => (r.GroupKey, r.Place), StringComparer.Ordinal);
        return new Standing(standing);

        static IEnumerable<string> InPlaces(List<LiveRow> at) =>
            at.Select(r => (Section: r.GroupKey == "waiting" ? string.Empty : r.View.Repository ?? string.Empty, r)).OrderBy(r => r.Section, StringComparer.OrdinalIgnoreCase).Select(r => r.r.GroupKey + "\n" + r.r.Key);
    }

    private static List<LiveRow> Ordered(List<LiveRow> rows, Func<LiveRow, int> place) =>
        [.. rows.OrderBy(r => Array.IndexOf(GroupOrder, r.GroupKey)).ThenBy(r => r.View is not PendingRowViewModel).ThenBy(place)];

    private string HeldGroup(LiveRow row, List<LiveRow> rows) =>
        _places.TryGetValue(row.Key, out var place) ? place.GroupKey
        : rows.Where(r => RepositoryPaths.Same(r.View.Repository, row.View.Repository) && _places.ContainsKey(r.Key)).Select(r => _places[r.Key].GroupKey).MaxBy(g => Array.IndexOf(GroupOrder, g))
            ?? row.GroupKey;

    // The idle rows of a repository that its section does not show; the selected one always shows.
    private IEnumerable<string> HiddenIdle(IGrouping<string, LiveRow> repository)
    {
        var idle = repository.Where(r => r.GroupKey == "idle").ToList();
        return _showsIdle.Contains(repository.Key ?? string.Empty) || idle.Count <= IdleAllowed
            ? []
            : idle.FindAll(r => r.View is WorkspaceRowViewModel).TakeLast(idle.Count - IdleShown).Where(r => r.View.Shows == RightSideKind.None).Select(r => r.Key);
    }

    private WorkspaceRepositoryViewModel Section(GroupRepository part, List<LiveRow> all, List<LiveRow> shown)
    {
        string? CountText(string key) => all.Count(r => r.GroupKey == key) is > 0 and var count ? _localizer.Format("workspaces.count." + key, count) : null;

        var groups = GroupsOf(shown, key => key == "idle" ? all.Count(r => r.GroupKey == key) - shown.Count(r => r.GroupKey == key) : 0);
        var hidden = all.Count(r => !r.View.IsWaiting) - shown.Count(r => !r.View.IsWaiting);
        var others = Join(CountText("paused"), CountText("running"), CountText("idle"));
        var held = shown.Count(r => r.View.IsWaiting);
        var above = all.Count(r => r.View.IsWaiting) - held;
        var waiting = Join(
            above > 0 ? _localizer.Format("workspaces.waitingAbove", above) : null,
            held > 0 ? _localizer.Format("workspaces.count.waiting", held) : null);
        var message = part.IsReading ? _localizer.Get("repo.reading")
            : part.IsUnreadable ? part.UnreadableText(_localizer)
            : all.Count == 0 ? _localizer.Get("workspaces.noWork")
            : null;
        var current = part.IsCurrent ? _localizer.Get("workspaces.current") : null;
        var isCollapsed = groups.Count > 0 && _collapsed?.IsCollapsed(part.Path) == true;
        return new WorkspaceRepositoryViewModel(part.Key, part.Path, Join(message, waiting), groups)
        {
            HeaderAccessibleName = string.Join(", ", new[] { part.Key, current, waiting, others, _localizer.Get(isCollapsed ? "workspaces.collapsed" : "workspaces.expanded") }.Where(t => !string.IsNullOrEmpty(t))),
            CurrentText = current,
            CountsText = isCollapsed ? others : null,
            IsCollapsed = isCollapsed,
            IsReading = part.IsReading,
            IsUnreadable = part.IsUnreadable,
            FixText = part.FixText(_localizer),
            ErrorText = part is { IsUnreadable: false, State: { Loaded: true, Error: { } error } state }
                ? _localizer.Format("workspaces.errorKept", error, state.RefreshedAt is { } at ? Local(_time, at).ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty)
                : null,
            MoreText = hidden > 0 ? _localizer.Format("workspaces.moreIdle", hidden) : null,
        };
    }

    private static string Join(params string?[] texts) => string.Join(" · ", texts.Where(t => !string.IsNullOrEmpty(t)));

    // The choice follows the current repository until the developer picks another one; both go with the text.
    private void BuildNewTask(HubState state, List<GroupRepository> parts)
    {
        var isSwitched = _drafts.HasSwitched(state, () => new NewTaskDraft(NewTaskText, _chosenPath), out var found, out var isLeftKept);
        if (isSwitched && (found is not null || isLeftKept))
        {
            NewTaskText = found?.Text ?? string.Empty;
        }

        List<RepositoryChoice> choices = parts.ConvertAll(p => new RepositoryChoice(p.Key, p.Path)
        {
            Label = p.IsUnreadable ? _localizer.Format("workspaces.newTask.unreadable", p.Key)
                : p.IsCurrent ? _localizer.Format("workspaces.newTask.current", p.Key)
                : p.Key,
            CanStart = !p.IsUnreadable,
        });
        if (!choices.SequenceEqual(NewTaskRepositories))
        {
            NewTaskRepositories = choices;
        }

        Choose(isSwitched ? found?.Repository : _chosenPath);
    }

    // The rows with what was begun there.
    private List<LiveRow> WithWaiting(List<LiveRow> rows)
    {
        if (_waiting is null)
        {
            return rows;
        }

        _waiting.Update(rows.Select(r => new WaitingRow(r.Key, r.View.Repository, r.View.Origin.Row, r.View.Origin.State)));
        return rows.ConvertAll(r => r with { View = _waiting.Show(r.View) });
    }

    private List<WorkspaceGroupViewModel> GroupsOf(List<LiveRow> shown, Func<string, int> hidden) =>
        [.. GroupOrder.Select(key => (Key: key, Rows: shown.FindAll(r => r.GroupKey == key))).Where(g => g.Rows.Count > 0)
            .Select(g => new WorkspaceGroupViewModel(g.Key, _localizer.Get("workspaces.state." + g.Key), g.Rows.Count + hidden(g.Key), [.. g.Rows.Select(r => r.View)]))];

    // Null for a chat that does not wait: it has no place in the list.
    private LiveRow? Row(HubState state, WorkRow row, string? path, string? repository)
    {
        var folder = path ?? string.Empty;
        var key = row.WorkspaceId ?? row.SessionId!.Value.ToString("D");
        var target = WorkRowTexts.Target(folder, row);
        var active = row.Attention?.Status.At;
        var view = row.Kind switch
        {
            WorkRowKind.Workspace when state.Workspaces.First(w => w.Id == row.WorkspaceId) is var workspace => new WorkspaceRowViewModel(
                workspace.Id, workspace.Type, row.Attention?.Status.IsTerminal == true, _localizer.Get("workspaces.terminal"), PhaseWithPlace(workspace.Phase))
            {
                Key = key,
                Title = workspace.Title,
                Target = target,
                ChatTarget = new WorkspaceChatTarget(folder, workspace.Id),
                TimeText = active is { } at ? _localizer.Format("workspaces.updated", Ago(at)) : null,
                ShortTimeText = active is { } seen ? Ago(seen) : null,
            },
            WorkRowKind.NewTask => PendingRow(state, state.Sessions.First(s => s.SessionId == row.SessionId), key, target),
            _ when row.IsWaiting => new WaitingChatRowViewModel(row.SessionId!.Value)
            {
                Key = key,
                Title = ChatsViewModel.TitleOf(state, state.Sessions.First(s => s.SessionId == row.SessionId)),
                Target = target,
                ChatTarget = target,
            },
            _ => (WorkRowView?)null,
        };
        if (view is null)
        {
            return null;
        }

        var reason = WorkRowTexts.Reason(_localizer, row);
        view = Describe(
            view with
            {
                Key = repository is null ? key : $"{repository}-{key}",
                Repository = path,
                RepositoryName = repository,
                Origin = (row, state),
                ReasonText = row.Kind == WorkRowKind.Chat ? _localizer.Format("row.chat", reason ?? string.Empty) : reason ?? view.ReasonText,
                Shows = ShownOf(path, row.WorkspaceId, row.SessionId, isFinished: false),
            },
            row,
            state);
        return new LiveRow(row.IsWaiting ? "waiting" : row.Pause is not null ? "paused" : row.Activity == SessionActivity.Working ? "running" : "idle", view);
    }

    // What every row says, whatever it stands for.
    private WorkRowView Describe(WorkRowView view, WorkRow row, HubState state)
    {
        string[] prompts = [.. row.Others.Prepend(row.Item).OfType<PermissionItem>().Select(p => p.Permission.Ask.RequestId)];
        var countdown = prompts.Select(id => _countdowns?.Of(state, id, view.UndoAutomationId)).FirstOrDefault(c => c is not null);
        var error = prompts.Select(id => state.QuestionDrafts.GetValueOrDefault(id)?.SendError).FirstOrDefault(e => e is not null);
        return view with
        {
            StateKey = WorkRowTexts.StateKey(row),
            StateText = countdown is null ? WorkRowTexts.State(_localizer, row) : _localizer.Get("ask.willSendState"),
            IsWaiting = row.IsWaiting,
            ReasonText = error is null ? view.ReasonText : _localizer.Format("ask.rowError", _localizer.Get(error)),
            HasSendError = error is not null,
            Countdown = countdown,
            OtherText = WorkRowTexts.Others(_localizer, row),
            LastText = row.Pause is { } pause ? AgentPauseTexts.InList(_localizer, _time, pause) : LastSaid(state, row),
            TimeText = row.IsWaiting ? WorkRowTexts.Waited(_localizer, _time, row.WaitingSince) : view.TimeText,
            ShortTimeText = row.IsWaiting ? WorkRowTexts.WaitedShort(_localizer, _time, row.WaitingSince) : view.ShortTimeText,
        };
    }

    // What the agent said last while it works, for the tooltip; a terminal's agent has no conversation here.
    private string? LastSaid(HubState state, WorkRow row) =>
        row is { IsWaiting: false, Attention: { Rule: AttentionRule.Working, Status: { IsTerminal: false } status } }
        && (status.VisitorId ?? WorkspaceSessions.Find(state, row.WorkspaceId!)?.SessionId) is { } session
        && state.Transcripts.GetValueOrDefault(session) is { } said && LastLine.Of(said) is { } line
            ? _localizer.Format("lastLine.text", line.Text)
            : null;

    private PendingRowViewModel PendingRow(HubState state, AgentSessionInfo session, string key, OpenTarget target)
    {
        var first = state.Transcripts.GetValueOrDefault(session.SessionId)?.Entries.OfType<DeveloperMessage>().FirstOrDefault();
        var request = first is null ? session.Name : NewTaskPrompt.RequestOf(first.Text);
        var sent = Sent(first?.At ?? session.At);
        return new PendingRowViewModel(session.SessionId, request)
        {
            Key = key,
            Title = FirstLine(request) ?? session.Name,
            Target = target,
            ChatTarget = target,
            ReasonText = _localizer.Get("workspaces.pending.creating"),
            TimeText = sent,
            ShortTimeText = sent,
        };
    }

    /// <summary>"驗證 4/6"; an unknown phase alone.</summary>
    private string PhaseWithPlace(string phase) =>
        Array.IndexOf(Phases, phase) is >= 0 and var at ? $"{PhaseName(_localizer, phase)} {at + 1}/{Phases.Length}" : phase;

    /// <summary>Why a new task's claude did not start: the last line it wrote before it ended, else its exit code.</summary>
    internal static string Reason(Localizer localizer, AgentSessionInfo session) =>
        session.StdErrTail?.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0)
        ?? localizer.Format("inbox.failed.detail", session.ExitCode ?? -1);

    // 剛剛送出 under a minute, then whole minutes, hours (under a day), and days.
    private string Sent(DateTimeOffset at)
    {
        var age = _time.GetUtcNow() - at;
        return age < TimeSpan.FromMinutes(1) ? _localizer.Get("workspaces.pending.sentJustNow")
            : age < TimeSpan.FromHours(1) ? _localizer.Format("workspaces.pending.sentMinutes", (int)age.TotalMinutes)
            : age < TimeSpan.FromDays(1) ? _localizer.Format("workspaces.pending.sentHours", (int)age.TotalHours)
            : _localizer.Format("workspaces.pending.sentDays", (int)age.TotalDays);
    }

    private static string? FirstLine(string text)
    {
        var line = text.Split('\n', 2)[0].Trim();
        return line.Length == 0 ? null : line;
    }

    private string Ago(DateTimeOffset at) => Ago(_localizer, _time, at);

    /// <summary>A row of 進行中 with the key of the group where it stands: another one than its state's while the list is in use.</summary>
    private sealed record LiveRow(string GroupKey, WorkRowView View)
    {
        public string Key => View.AutomationId;
    }

    /// <summary>The rows that show, where they stand.</summary>
    private sealed record Standing(List<LiveRow> Shown);

    /// <summary>What is typed and not sent, and where it would start; null for the repository that it is kept for.</summary>
    private sealed record NewTaskDraft(string Text, string? Repository);
}
