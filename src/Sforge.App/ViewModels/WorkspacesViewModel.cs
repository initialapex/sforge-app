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
/// The workspace list (screen B, APP-15). In a group it has a section per repository in the group's order
/// (workspaces-multi-repo); without one the groups 等你 / 停下來了 / 執行中 / 閒置. What waits, its order and its words come from
/// <see cref="WorkRows"/>, as on 總覽. A singleton that subscribes to the hub once (threading-and-lifetime decision).
/// </summary>
/// <remarks>
/// The rows are derived again on every hub change. The View keeps their controls by AutomationId, and what the developer
/// began on a row is kept by <see cref="Actions"/>.
/// </remarks>
public partial class WorkspacesViewModel : ObservableObject
{
    /// <summary>The phases of the bar, in order; any other phase shows its name and no filled segment.</summary>
    internal static readonly string[] Phases =["spec", "target", "implement", "verify", "integrate", "pr"];

    /// <summary>The groups in the order the page shows them.</summary>
    private static readonly string[] GroupOrder = ["waiting", "paused", "running", "idle"];

    /// <summary>A section with more idle rows than this shows only the first <see cref="IdleShown"/>.</summary>
    private const int IdleAllowed = 3;

    internal const int IdleShown = 2;

    private readonly ForgeHub _hub;
    private readonly IWorkspaceSource _source;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;

    // The new-task box and its rows (new-task-entry, pending-model); null in the constructors without them.
    private readonly IConversations? _conversations;
    private readonly IAgentSessions? _sessions;
    private readonly IClaudeAvailability? _claude;

    // The repository sections of an open group (workspaces-multi-repo).
    private readonly IOpenGroup? _openGroup;
    private readonly ICollapsedRepositories? _collapsed;
    private readonly IFileSystem? _files;

    // The new tasks that are not sent, of the group's repositories that are not shown.
    private readonly KeptByRepository<NewTaskDraft> _drafts;

    // The sections that show every idle row.
    private readonly HashSet<string> _showsIdle = new(RepositoryPaths.Comparer);

    private readonly IWorkspaceOpener? _opener;
    private readonly IChatPanel? _chat;
    private readonly IArchiveReader? _archive;
    private readonly ILinkOpener? _links;

    // What the live list shows; the page shows it while 進行中 is selected.
    private int _liveCount;
    private bool _liveLoading;
    private bool _liveEmpty;
    private string? _liveError;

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
    /// The app's constructor: <paramref name="opener"/> shows a workspace's detail page (screen D), <paramref name="chat"/>
    /// its agent's conversation.
    /// </summary>
    public WorkspacesViewModel(ForgeHub hub, IWorkspaceSource source, Localizer localizer, TimeProvider time, IWorkspaceOpener? opener, IChatPanel? chat = null)
        : this(hub, source, localizer, time, opener, chat, null, null)
    {
    }

    /// <summary>With <paramref name="archive"/>, which reads the finished workshops of 已結束 (archive-reads), and <paramref name="links"/>, which opens a PR.</summary>
    public WorkspacesViewModel(
        ForgeHub hub,
        IWorkspaceSource source,
        Localizer localizer,
        TimeProvider time,
        IWorkspaceOpener? opener,
        IChatPanel? chat,
        IArchiveReader? archive,
        ILinkOpener? links)
        : this(hub, source, localizer, time, opener, chat, archive, links, null, null, null)
    {
    }

    /// <summary>
    /// The container's constructor with the new-task box (new-task-entry): <paramref name="conversations"/> starts the
    /// chat, <paramref name="sessions"/> restarts a failed one, <paramref name="claude"/> says whether Claude Code was found.
    /// <paramref name="groups"/> gives the repository sections, <paramref name="collapsed"/> which of them are closed,
    /// <paramref name="files"/> whether a repository's folder is there, and <paramref name="closer"/> closes a merged workspace.
    /// </summary>
    public WorkspacesViewModel(
        ForgeHub hub,
        IWorkspaceSource source,
        Localizer localizer,
        TimeProvider time,
        IWorkspaceOpener? opener,
        IChatPanel? chat,
        IArchiveReader? archive,
        ILinkOpener? links,
        IConversations? conversations,
        IAgentSessions? sessions,
        IClaudeAvailability? claude,
        IOpenGroup? groups = null,
        IWorkspaceCloser? closer = null,
        ICollapsedRepositories? collapsed = null,
        IFileSystem? files = null,
        INotificationService? notifications = null)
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
        _links = links;
        _conversations = conversations;
        _sessions = sessions;
        _claude = claude;
        _openGroup = groups;
        _collapsed = collapsed;
        _files = files;
        _drafts = new(hub.State.RepositoryPath);
        Actions = new WorkRowActions(hub, localizer, time, () => Build(_hub.State), closer, sessions, links, notifications);
        Title = localizer.Get("nav.workspaces");
        RefreshLabel = localizer.Get("workspaces.refresh");
        _lead = localizer.Get("workspaces.lead");
        _loadingText = localizer.Get("workspaces.loading");
        _emptyText = localizer.Get("workspaces.empty");
        OpenLabel = localizer.Get("workspaces.open");
        ChatLabel = localizer.Get("workspaces.chat");
        ActiveFilterText = localizer.Get("finished.filter.active");
        FinishedFilterText = localizer.Get("finished.filter.finished");
        ClearSearchText = localizer.Get("finished.search.clear");
        OpenPrToolTip = localizer.Get("finished.openPr");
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

        Build(hub.State);
    }

    /// <summary>The labels of the rows' buttons, and what was begun on them (handle-place).</summary>
    public WorkRowActions Actions { get; }

    public string Title { get; }

    /// <summary>The line under the title; it follows the filter.</summary>
    [ObservableProperty]
    private string _lead;

    public string RefreshLabel { get; }

    /// <summary>True while the developer uses the list, with the pointer over it or keys in it: its rows keep their places (no-reorder-in-use decision).</summary>
    [ObservableProperty]
    private bool _isListInUse;

    /// <summary>順序有更新: the rows would stand in another order now (reorder-hold decision).</summary>
    [ObservableProperty]
    private bool _hasNewOrder;

    /// <summary>順序有更新, F5 and 重新整理: the rows take their new places.</summary>
    [RelayCommand]
    private void ApplyOrder()
    {
    }

    /// <summary>WorkspacesLoading; it follows the filter.</summary>
    [ObservableProperty]
    private string _loadingText;

    /// <summary>WorkspacesEmpty; it follows the filter.</summary>
    [ObservableProperty]
    private string _emptyText;

    /// <summary>The groups that have workspaces, in the order 等你, 停下來了, 執行中, 閒置; empty in a group of repositories.</summary>
    [ObservableProperty]
    private IReadOnlyList<WorkspaceGroupViewModel> _groups = [];

    /// <summary>One section per repository of the open group, in its order; empty without a group (workspaces-multi-repo).</summary>
    [ObservableProperty]
    private IReadOnlyList<WorkspaceRepositoryViewModel> _repositories = [];

    /// <summary>"✓ 沒有事等你。…" (WorkspacesNothingWaiting) of a single repository; null while something waits or an agent stopped.</summary>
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
    public event EventHandler<OverviewTarget>? OpenRequested;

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

    /// <summary>WorkspaceClose-…: the row asks for the confirmation.</summary>
    [RelayCommand]
    private void Close(WorkspaceRowViewModel row) => Actions.AskToClose(row.ActionKey);

    /// <summary>WorkspaceCloseCancel-….</summary>
    [RelayCommand]
    private void CancelClose(WorkspaceRowViewModel row) => Actions.CancelClose(row.ActionKey);

    /// <summary>WorkspaceCloseConfirm-…: closes the workspace in the row's repository; the app stays where it is.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ConfirmCloseAsync(WorkspaceRowViewModel row) => Actions.CloseAsync(row.ActionKey, row.Repository, row.Id, row.Title);

    /// <summary>WorkspaceRestart-…: starts the row's failed agent again.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RestartAsync(WorkspaceRowViewModel row) => Actions.RestartAsync(row.ActionKey, row.FailedSessionId);

    /// <summary>WorkspaceDismiss-…: the row's failure, or its agent that stopped, needs nothing.</summary>
    [RelayCommand]
    private void Dismiss(WorkspaceRowViewModel row) => Actions.Dismiss(row);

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

        if (_openGroup?.Current is null)
        {
            await _source.RefreshAsync().ConfigureAwait(true);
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
            Build(_hub.State);
        }
    }

    /// <summary>The 開啟 button of a row (entry-and-back decision).</summary>
    public string OpenLabel { get; }

    /// <summary>The 對話 button of a row (entry-points decision).</summary>
    public string ChatLabel { get; }

    [RelayCommand]
    private void Chat(WorkspaceRowViewModel row)
    {
        if (!OpenInGroup(row.Repository, repository => new WorkspaceChatTarget(repository, row.Id)))
        {
            _chat?.Show(row.Id);
        }
    }

    [RelayCommand]
    private void Open(WorkspaceRowViewModel row)
    {
        if (OpenInGroup(row.Repository, _ => row.Target!))
        {
            return;
        }

        if (row.Target is DetailTarget detail)
        {
            _opener?.Open(row.Id, detail.Tab);
        }
        else
        {
            _opener?.Open(row.Id);
        }
    }

    // In a group the window opens it, after it switched to the row's repository; false without a group.
    private bool OpenInGroup(string? repository, Func<string, OverviewTarget> target)
    {
        if (_openGroup?.Current is null || repository is null)
        {
            return false;
        }

        OpenRequested?.Invoke(this, target(repository));
        return true;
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

    /// <summary>再試一次 of a failed new task's row.</summary>
    public string RetryLabel => _localizer.Get("workspaces.pending.retry");

    /// <summary>移除 of a new task's row.</summary>
    public string RemoveLabel => _localizer.Get("workspaces.pending.remove");

    /// <summary>
    /// Ctrl+Enter and 開始: starts a chat that opens a new task in the chosen repository, clears the box, and shows the chat
    /// in the panel without taking the focus (after-send). A task of another repository leaves the panel and the app where
    /// they are. A start that failed keeps the text and the choice, so nothing typed is lost.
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

        // The box shows the text of another repository by now; its panel has no such chat either.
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

        if (chosen is null || RepositoryPaths.Same(chosen.Path, home.Repository))
        {
            _chat?.ShowSession(session);
        }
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

    /// <summary>對話 of a new task's row (PendingChat-&lt;sid&gt;): the panel shows its chat.</summary>
    [RelayCommand]
    private void ChatPending(PendingRowViewModel row)
    {
        if (!OpenInGroup(row.Repository, repository => new SessionChatTarget(repository, row.SessionId)))
        {
            _chat?.ShowSession(row.SessionId);
        }
    }

    /// <summary>再試一次 of a failed new task (PendingRetry-&lt;sid&gt;): the same session starts again (pending-retry).</summary>
    [RelayCommand]
    private async Task RetryPendingAsync(PendingRowViewModel row)
    {
        if (_sessions is null)
        {
            return;
        }

        try
        {
            await _sessions.RestartAsync(row.SessionId).ConfigureAwait(true);
        }
        catch (InvalidOperationException)
        {
            // Nothing is left to restart: the row and its chat still say that it failed.
        }
    }

    /// <summary>移除 of a new task's row (PendingRemove-&lt;sid&gt;): only the row goes, the chat stays (pending-remove).</summary>
    [RelayCommand]
    private void RemovePending(PendingRowViewModel row) => _hub.Apply(new PendingTaskRemoved(row.SessionId, _time.GetUtcNow()));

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
            Lead = group is null ? _localizer.Get("workspaces.lead") : _localizer.Format("workspaces.leadGroup", group.Name);
            LoadingText = _localizer.Get("workspaces.loading");
            EmptyText = _localizer.Get("workspaces.empty");
            return;
        }

        Count = FinishedGroups.Sum(g => g.Count);
        IsLoading = _archivesToCome > 0 && _archives.Count == 0;
        ErrorText = FinishedErrorText();
        IsEmpty = _archivesToCome == 0 && _archives.Count > 0 && _archives.Values.All(a => a.Count == 0) && ErrorText is null;
        IsCountShown = !IsLoading && _archives.Count > 0;
        Lead = group is null ? _localizer.Get("finished.lead") : _localizer.Format("finished.leadGroup", group.Name);
        LoadingText = _localizer.Get("finished.loading");
        EmptyText = _localizer.Get(group is null ? "finished.empty" : "finished.emptyGroup");
    }

    /// <summary>The bar's six segments: done before the phase, current at it, todo after; a phase outside the six fills none.</summary>
    internal static IReadOnlyList<PhaseSegment> Segments(string phase)
    {
        var at = Array.IndexOf(Phases, phase);
        return [.. Phases.Select((_, k) => at < 0 || k > at ? PhaseSegment.Todo : k < at ? PhaseSegment.Done : PhaseSegment.Current)];
    }

    /// <summary>"verify · 4/6"; an unknown phase alone.</summary>
    internal static string PhaseText(string phase) =>
        Array.IndexOf(Phases, phase) is >= 0 and var at ? $"{phase} · {at + 1}/{Phases.Length}" : phase;

    /// <summary>The key of a <see cref="WorkspaceAttention"/> in the list and the overview: waiting, running, idle, or failed.</summary>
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
            _showsIdle.Clear();
            Actions.Clear();
            OnPropertyChanged(nameof(NewTaskHint));
        }

        TrackArchive(state);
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
    }

    private void BuildSingle(HubState state)
    {
        var rows = KeepBegun(RowsOf(state, state.RepositoryPath, null, WorkRows.Of(state)));
        Repositories = [];
        ToggleAllText = null;
        Groups = GroupsOf(rows, null);
        _liveCount = rows.Count;
        _liveLoading = state.RepositoryPath is not null && !state.Loaded;
        _liveEmpty = state.Loaded && rows.Count == 0;
        _liveError = state.Error is { } error ? _localizer.Format("workspaces.error", error) : null;

        // A list alone, without what each workspace says, would read as "nothing waits"; so would an agent that stopped.
        NothingWaitingText = state.Loaded && rows.Count > 0 && !rows.Exists(r => r.GroupKey is "waiting" or "paused") && state.Workspaces.All(w => state.Details.ContainsKey(w.Id))
            ? _localizer.Get("overview.nothingWaiting")
            : null;
        RefreshText = state.Refreshing ? _localizer.Get("workspaces.refreshing")
            : state.RefreshedAt is { } at ? _localizer.Format("workspaces.refreshed", Ago(at))
            : string.Empty;
    }

    private void BuildSections(HubState state, List<GroupRepository> parts)
    {
        var rows = KeepBegun([.. parts.Where(p => p.State is not null).SelectMany(p => RowsOf(p.State!, p.Path, p.Key, p.Rows.Where(p.Shows)))]);
        Groups = [];
        NothingWaitingText = null;
        Repositories = [.. parts.Select(p => Section(p, rows.FindAll(r => RepositoryPaths.Same(r.Repository, p.Path))))];
        var sections = Repositories.Where(s => s.HasRows).ToList();
        ToggleAllText = sections.Count == 0 ? null : _localizer.Get(sections.TrueForAll(s => s.IsCollapsed) ? "workspaces.expandAll" : "workspaces.collapseAll");
        _liveCount = rows.Count;
        (_liveLoading, _liveEmpty, _liveError) = (false, false, null);
        RefreshText = _isRefreshing || state.Refreshing || parts.Exists(p => p.IsReading)
            ? _localizer.Get("workspaces.refreshing")
            : GroupRepository.RefreshText(parts, _localizer, _time);
    }

    private WorkspaceRepositoryViewModel Section(GroupRepository part, List<LiveRow> rows)
    {
        int CountOf(string key) => rows.Count(r => r.GroupKey == key);
        string? CountText(string key) => CountOf(key) is > 0 and var count ? _localizer.Format("workspaces.count." + key, count) : null;

        var idle = CountOf("idle");
        var hidden = idle > IdleAllowed && !_showsIdle.Contains(part.Path) ? idle - IdleShown : 0;
        var waiting = CountText("waiting");
        var others = string.Join(" · ", new[] { CountText("paused"), CountText("running"), CountText("idle") }.OfType<string>());
        var message = part.IsReading ? _localizer.Get("overview.reading")
            : part.IsUnreadable ? part.UnreadableText(_localizer)
            : rows.Count == 0 ? _localizer.Get("workspaces.noWork")
            : null;
        var counts = string.Join(" · ", new[] { waiting, others }.Where(t => !string.IsNullOrEmpty(t)));
        var current = part.IsCurrent ? _localizer.Get("overview.current") : null;
        var isCollapsed = rows.Count > 0 && _collapsed?.IsCollapsed(part.Path) == true;
        return new WorkspaceRepositoryViewModel(
            part.Key,
            part.Path,
            counts.Length > 0 ? counts : message ?? string.Empty,
            message,
            GroupsOf(rows, part.Key, hidden))
        {
            HeaderAccessibleName = string.Join(", ", new[] { part.Key, current, counts, _localizer.Get(isCollapsed ? "workspaces.collapsed" : "workspaces.expanded") }.Where(t => !string.IsNullOrEmpty(t))),
            CurrentText = current,
            WaitingText = waiting,
            OtherCountsText = others.Length > 0 ? others : null,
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

    // What is begun on the rows; a row that is gone forgets it.
    private List<LiveRow> KeepBegun(List<LiveRow> rows)
    {
        Actions.KeepOnly(rows.Select(r => r.Workspace).OfType<WorkspaceRowViewModel>(), r => r.ActionKey);
        return rows.ConvertAll(r => r.Workspace is { } row ? r with { Workspace = Actions.WithState(row.ActionKey, row) } : r);
    }

    // The workspaces and the new tasks in the order of the rule. A chat that waits is on 總覽 and in the number of 對話.
    private List<LiveRow> RowsOf(HubState state, string? path, string? repository, IEnumerable<WorkRow> rows) =>
        [.. rows.Where(r => r.Kind != WorkRowKind.Chat).Select(row => new LiveRow(
            row.IsWaiting ? "waiting" : row.Pause is not null ? "paused" : row.Activity == SessionActivity.Working ? "running" : "idle",
            row.Kind == WorkRowKind.Workspace ? Row(state, state.Workspaces.First(w => w.Id == row.WorkspaceId), row, path, repository) : null,
            row.Kind == WorkRowKind.NewTask ? PendingRow(state, state.Sessions.First(s => s.SessionId == row.SessionId), row, path) : null))];

    private List<WorkspaceGroupViewModel> GroupsOf(List<LiveRow> rows, string? repository, int hiddenIdle = 0)
    {
        List<WorkspaceGroupViewModel> groups = [];
        foreach (var key in GroupOrder)
        {
            var mine = rows.FindAll(r => r.GroupKey == key);
            if (mine.Count > 0)
            {
                groups.Add(new WorkspaceGroupViewModel(
                    key,
                    _localizer.Get("workspaces.state." + key),
                    mine.Count,
                    [.. mine.Select(r => r.Workspace).OfType<WorkspaceRowViewModel>().SkipLast(key == "idle" ? hiddenIdle : 0)])
                {
                    Repository = repository,
                    PendingRows = [.. mine.Select(r => r.NewTask).OfType<PendingRowViewModel>()],
                });
            }
        }

        return groups;
    }

    private WorkspaceRowViewModel Row(HubState state, WorkspaceInfo workspace, WorkRow row, string? path, string? repository) => Actions.Describe(
        new WorkspaceRowViewModel(
            workspace.Id,
            workspace.Title,
            workspace.Type,
            ShowTerminal: row.Attention?.Status.IsTerminal == true,
            _localizer.Get("workspaces.terminal"),
            PhaseText(workspace.Phase),
            Segments(workspace.Phase),
            row.IsWaiting ? WorkRowTexts.Waited(_localizer, _time, row.WaitingSince)
                : row.Attention?.Status.At is { } active ? _localizer.Format("workspaces.updated", Ago(active)) : null)
        {
            Key = repository is null ? workspace.Id : $"{repository}-{workspace.Id}",
            Repository = path,
            Target = WorkRowTexts.Target(path ?? string.Empty, row),
        },
        row,
        state);

    private PendingRowViewModel PendingRow(HubState state, AgentSessionInfo session, WorkRow row, string? path)
    {
        var first = state.Transcripts.GetValueOrDefault(session.SessionId)?.Entries.OfType<DeveloperMessage>().FirstOrDefault();
        var request = first is null ? session.Name : NewTaskPrompt.RequestOf(first.Text);
        return new PendingRowViewModel(
            session.SessionId,
            FirstLine(request) ?? session.Name,
            request,
            WorkRowTexts.Reason(_localizer, row) ?? _localizer.Get("workspaces.pending.creating"),
            WorkRowTexts.StateKey(row),
            WorkRowTexts.State(_localizer, row),
            Sent(first?.At ?? session.At))
        {
            Repository = path,
            LastText = row.Pause is { } pause ? AgentPauseTexts.InList(_localizer, _time, pause) : null,
        };
    }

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

    /// <summary>A row of 進行中 with the key of its group: a workspace or a new task.</summary>
    private sealed record LiveRow(string GroupKey, WorkspaceRowViewModel? Workspace, PendingRowViewModel? NewTask)
    {
        public string? Repository => Workspace?.Repository ?? NewTask?.Repository;
    }

    /// <summary>What is typed and not sent, and where it would start; null for the repository that it is kept for.</summary>
    private sealed record NewTaskDraft(string Text, string? Repository);
}
