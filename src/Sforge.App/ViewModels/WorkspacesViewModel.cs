using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;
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
/// The workspace list (screen B, APP-15): the hub's workspaces grouped 等你 / 執行中 / 閒置 by their
/// <see cref="WorkspaceAttention"/>, with the refresh status and button in the page header. A singleton that subscribes to
/// the hub once (threading-and-lifetime decision).
/// </summary>
public partial class WorkspacesViewModel : ObservableObject
{
    /// <summary>The phases of the bar, in order; any other phase shows its name and no filled segment.</summary>
    internal static readonly string[] Phases =["spec", "target", "implement", "verify", "integrate", "pr"];

    /// <summary>The groups in the order the page shows them.</summary>
    private static readonly string[] GroupOrder = ["waiting", "running", "idle"];

    private readonly ForgeHub _hub;
    private readonly IWorkspaceSource _source;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;

    // The new-task box and its rows (new-task-entry, pending-model); null in the constructors without them.
    private readonly IConversations? _conversations;
    private readonly IAgentSessions? _sessions;
    private readonly IClaudeAvailability? _claude;

    // The repository sections of an open group (workspaces-multi-repo).
    private readonly IOpenGroup? _groups;
    private readonly IWorkspaceCloser? _closer;
    private readonly ICollapsedRepositories? _collapsed;
    private readonly IFileSystem? _files;

    // The new-task texts of the group's repositories that are not shown.
    private readonly KeptByRepository<string> _newTaskTexts;

    private readonly IWorkspaceOpener? _opener;
    private readonly IChatPanel? _chat;
    private readonly IArchiveReader? _archive;
    private readonly ILinkOpener? _links;

    // What the live list shows; the page shows it while 進行中 is selected.
    private int _liveCount;
    private bool _liveLoading;
    private bool _liveEmpty;
    private string? _liveError;

    // The ids of the last live list and its repository: a workspace that leaves the list, or another repository,
    // makes the archive stale (archive-reads).
    private HashSet<string> _liveIds = new(StringComparer.Ordinal);
    private string? _repository;

    // The last archive list (null before the first one ended), its error, and whether it must be read again.
    private IReadOnlyList<ArchivedTask>? _finished;
    private string? _finishedError;
    private bool _finishedLoading;
    private bool _archiveStale;
    private int _archiveReads;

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

    /// <summary>
    /// The container's constructor: <paramref name="archive"/> reads the finished workshops of 已結束 (archive-reads),
    /// <paramref name="links"/> opens a finished row's PR.
    /// </summary>
    public WorkspacesViewModel(
        ForgeHub hub,
        IWorkspaceSource source,
        Localizer localizer,
        TimeProvider time,
        IWorkspaceOpener? opener,
        IChatPanel? chat,
        IArchiveReader? archive,
        ILinkOpener? links)
    {
        _opener = opener;
        _chat = chat;
        _archive = archive;
        _links = links;
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(localizer);
        _hub = hub;
        _newTaskTexts = new(hub.State.RepositoryPath);
        _source = source;
        _localizer = localizer;
        _time = time;
        Title = localizer.Get("nav.workspaces");
        RefreshLabel = localizer.Get("workspaces.refresh");
        _lead = localizer.Get("workspaces.lead");
        _loadingText = localizer.Get("workspaces.loading");
        _emptyText = localizer.Get("workspaces.empty");
        OpenLabel = localizer.Get("workspaces.open");
        ChatLabel = localizer.Get("workspaces.chat");
        ActiveFilterText = localizer.Get("finished.filter.active");
        FinishedFilterText = localizer.Get("finished.filter.finished");
        SearchPlaceholder = localizer.Get("finished.search.placeholder");
        ClearSearchText = localizer.Get("finished.search.clear");
        OpenPrToolTip = localizer.Get("finished.openPr");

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
        Build(hub.State);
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
        IFileSystem? files = null)
        : this(hub, source, localizer, time, opener, chat, archive, links)
    {
        _groups = groups;
        _closer = closer;
        _collapsed = collapsed;
        _files = files;
        _conversations = conversations;
        _sessions = sessions;
        _claude = claude;
        if (claude is not null)
        {
            claude.Changed += (_, _) =>
            {
                OnPropertyChanged(nameof(IsNewTaskAvailable));
                OnPropertyChanged(nameof(NewTaskUnavailableText));
                StartNewTaskCommand.NotifyCanExecuteChanged();
            };
        }
    }

    public string Title { get; }

    /// <summary>The line under the title; it follows the filter.</summary>
    [ObservableProperty]
    private string _lead;

    public string RefreshLabel { get; }

    /// <summary>WorkspacesLoading; it follows the filter.</summary>
    [ObservableProperty]
    private string _loadingText;

    /// <summary>WorkspacesEmpty; it follows the filter.</summary>
    [ObservableProperty]
    private string _emptyText;

    /// <summary>The groups that have workspaces, in the order 等你, 執行中, 閒置.</summary>
    public ObservableCollection<WorkspaceGroupViewModel> Groups { get; } = [];

    /// <summary>One section per repository of the open group, in its order; empty without a group (workspaces-multi-repo).</summary>
    public ObservableCollection<WorkspaceRepositoryViewModel> Repositories { get; } = [];

    /// <summary>"✓ 沒有事等你。…" (WorkspacesNothingWaiting) of a single repository; null while something waits.</summary>
    [ObservableProperty]
    private string? _nothingWaitingText;

    /// <summary>The repositories a new task can start in (NewTaskRepoComboBox); empty without a group.</summary>
    [ObservableProperty]
    private IReadOnlyList<RepositoryChoice> _newTaskRepositories = [];

    /// <summary>Where the next new task starts: the current repository until the developer picks another one.</summary>
    [ObservableProperty]
    private RepositoryChoice? _newTaskRepository;

    /// <summary>In a group: the row to open, which the window does after it switched to the row's repository.</summary>
    public event EventHandler<OverviewTarget>? OpenRequested;

    /// <summary>WorkspaceRepoToggle-…: collapses or expands the section; kept on this computer.</summary>
    [RelayCommand]
    private void ToggleRepository(WorkspaceRepositoryViewModel section) => throw new NotImplementedException(_collapsed?.ToString());

    /// <summary>全部收合 or 全部展開 (WorkspaceReposToggleAll); null without a group.</summary>
    [ObservableProperty]
    private string? _toggleAllText;

    /// <summary>WorkspaceReposToggleAll: collapses every section, or expands them when all are collapsed.</summary>
    [RelayCommand]
    private void ToggleAllRepositories() => throw new NotImplementedException();

    /// <summary>WorkspaceRepoMore-…: shows every idle workspace of the section.</summary>
    [RelayCommand]
    private void ShowIdle(WorkspaceRepositoryViewModel section) => throw new NotImplementedException();

    /// <summary>WorkspaceClose-…: the row asks for the confirmation.</summary>
    [RelayCommand]
    private void Close(WorkspaceRowViewModel row) => throw new NotImplementedException();

    /// <summary>WorkspaceCloseCancel-….</summary>
    [RelayCommand]
    private void CancelClose(WorkspaceRowViewModel row) => throw new NotImplementedException();

    /// <summary>WorkspaceCloseConfirm-…: closes the workspace in the row's repository.</summary>
    [RelayCommand]
    private Task ConfirmCloseAsync(WorkspaceRowViewModel row) => throw new NotImplementedException($"{_closer} {_groups} {_files} {OpenRequested}");

    /// <summary>WorkspaceRestart-…: starts the row's failed agent again.</summary>
    [RelayCommand]
    private Task RestartAsync(WorkspaceRowViewModel row) => throw new NotImplementedException();

    /// <summary>WorkspaceDismiss-…: the row's failure needs nothing.</summary>
    [RelayCommand]
    private void Dismiss(WorkspaceRowViewModel row) => throw new NotImplementedException();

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

    /// <summary>重新整理: the live list under 進行中, the archive under 已結束 (archive-reads).</summary>
    [RelayCommand]
    private Task RefreshAsync() => ShowFinished ? ReadArchiveAsync() : _source.RefreshAsync();

    /// <summary>The 開啟 button of a row (entry-and-back decision).</summary>
    public string OpenLabel { get; }

    /// <summary>The 對話 button of a row (entry-points decision).</summary>
    public string ChatLabel { get; }

    [RelayCommand]
    private void Chat(WorkspaceRowViewModel row) => _chat?.Show(row.Id);

    [RelayCommand]
    private void Open(WorkspaceRowViewModel row) => _opener?.Open(row.Id);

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
    public string NewTaskHint => _localizer.Get("workspaces.newTask.hint");

    /// <summary>The 開始 button (NewTaskStart).</summary>
    public string NewTaskStartLabel => _localizer.Get("workspaces.newTask.start");

    /// <summary>再試一次 of a failed new task's row.</summary>
    public string RetryLabel => _localizer.Get("workspaces.pending.retry");

    /// <summary>移除 of a new task's row.</summary>
    public string RemoveLabel => _localizer.Get("workspaces.pending.remove");

    /// <summary>The phase column of a new task's row: it has no phase before its workspace exists.</summary>
    public string NoPhaseText => _localizer.Get("workspaces.pending.noPhase");

    /// <summary>
    /// Ctrl+Enter and 開始: starts a chat that opens a new task, clears the box, and shows the chat in the panel without
    /// taking the focus (after-send). A start that failed keeps the text, so nothing typed is lost.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanStartNewTask))]
    private async Task StartNewTaskAsync()
    {
        var home = RepositoryHome.Of(_hub);
        var text = NewTaskText;
        var id = await _conversations!.StartNewTaskAsync(text.Trim()).ConfigureAwait(true);
        if (id is not { } session)
        {
            return;
        }

        // The box shows the text of another repository by now; its panel has no such chat either.
        if (!home.IsCurrent)
        {
            if (_newTaskTexts.Of(home.Repository) == text)
            {
                _newTaskTexts.Put(home.Repository, string.Empty);
            }

            return;
        }

        // What was typed while it started stays.
        if (string.Equals(NewTaskText, text, StringComparison.Ordinal))
        {
            NewTaskText = string.Empty;
        }

        _chat?.ShowSession(session);
    }

    private bool CanStartNewTask() => _conversations is not null && IsNewTaskAvailable && !string.IsNullOrWhiteSpace(NewTaskText);

    /// <summary>對話 of a new task's row (PendingChat-&lt;sid&gt;): the panel shows its chat.</summary>
    [RelayCommand]
    private void ChatPending(PendingRowViewModel row) => _chat?.ShowSession(row.SessionId);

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

    /// <summary>進行中 (WorkspacesFilter-Active).</summary>
    public string ActiveFilterText { get; }

    /// <summary>已結束 (WorkspacesFilter-Finished).</summary>
    public string FinishedFilterText { get; }

    /// <summary>The hint and name of FinishedSearch.</summary>
    public string SearchPlaceholder { get; }

    /// <summary>FinishedSearchClear.</summary>
    public string ClearSearchText { get; }

    /// <summary>The tooltip of a row's PR link (FinishedPr-&lt;id&gt;).</summary>
    public string OpenPrToolTip { get; }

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

    /// <summary>The finished workshops by closing day: today, yesterday, week, then yyyy-MM, newest first (finished-design).</summary>
    public ObservableCollection<FinishedGroupViewModel> FinishedGroups { get; } = [];

    /// <summary>The 已結束 search box (FinishedSearch): filters the rows by title or id (finished-search).</summary>
    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>True when the search matches no row (FinishedNoMatch).</summary>
    [ObservableProperty]
    private bool _isNoMatch;

    /// <summary>The text of FinishedNoMatch.</summary>
    [ObservableProperty]
    private string _noMatchText = string.Empty;

    /// <summary>FinishedSearchClear, and Esc in the search box.</summary>
    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    /// <summary>開啟 of a finished row (FinishedOpen-&lt;id&gt;): the read-only detail.</summary>
    [RelayCommand]
    private void OpenFinished(FinishedRowViewModel row) => _opener?.OpenFinished(row.Id);

    /// <summary>The PR link of a finished row (FinishedPr-&lt;id&gt;), in the browser.</summary>
    [RelayCommand]
    private void OpenPr(FinishedRowViewModel row)
    {
        if (row.PrUrl is { } url)
        {
            _links?.Open(url);
        }
    }

    // The first showing of 已結束, and the next one after the archive went stale, read it (archive-reads).
    partial void OnShowFinishedChanged(bool value)
    {
        if (value && (_archiveStale || (_finished is null && !_finishedLoading)))
        {
            _ = ReadArchiveAsync();
        }

        ShowView();
    }

    partial void OnSearchTextChanged(string value)
    {
        BuildFinished();
        ShowView();
    }

    // Never throws: a failed or too old CLI shows as ErrorText under 已結束. The await stays on the UI thread.
    private async Task ReadArchiveAsync()
    {
        _archiveStale = false;
        if (_archive is null)
        {
            _finished ??= [];
            BuildFinished();
            ShowView();
            return;
        }

        var read = ++_archiveReads;
        _finishedLoading = true;
        ShowView();
        var result = await _archive.ListAsync();
        if (read != _archiveReads)
        {
            // A newer read runs; its answer is the one to show.
            return;
        }

        _finishedLoading = false;
        switch (result.Status)
        {
            case CliStatus.Ok:
                _finished = result.Value!;
                _finishedError = null;
                break;
            case CliStatus.TooOld:
                _finishedError = _localizer.Get("finished.tooOld");
                break;
            default:
                _finishedError = _localizer.Format("finished.error", result.Message);
                break;
        }

        BuildFinished();
        ShowView();
    }

    // The count, states and texts of the selected filter.
    private void ShowView()
    {
        if (!ShowFinished)
        {
            Count = _liveCount;
            IsLoading = _liveLoading;
            IsEmpty = _liveEmpty;
            ErrorText = _liveError;
            IsCountShown = !IsLoading;
            Lead = _localizer.Get("workspaces.lead");
            LoadingText = _localizer.Get("workspaces.loading");
            EmptyText = _localizer.Get("workspaces.empty");
            return;
        }

        Count = FinishedGroups.Sum(g => g.Count);
        IsLoading = _finishedLoading && _finished is null;
        IsEmpty = _finished is { Count: 0 } && _finishedError is null;
        ErrorText = _finishedError;
        IsCountShown = !IsLoading && _finished is not null;
        Lead = _localizer.Get("finished.lead");
        LoadingText = _localizer.Get("finished.loading");
        EmptyText = _localizer.Get("finished.empty");
    }

    // The archived rows the search leaves, newest closed first, by closing day (finished-design, finished-search).
    private void BuildFinished()
    {
        var search = SearchText.Trim();
        var rows = (_finished ?? [])
            .Where(t => search.Length == 0
                || t.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
                || t.Id.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(ClosedAt)
            .ToList();

        var today = Local(_time, _time.GetUtcNow()).Date;
        FinishedGroups.Clear();
        foreach (var group in rows.GroupBy(t => DayGroup(today, Local(_time, ClosedAt(t)).DateTime)))
        {
            FinishedGroups.Add(new FinishedGroupViewModel(group.Key.Key, group.Key.Title, group.Count(), [.. group.Select(t => FinishedRow(t, today))]));
        }

        IsNoMatch = search.Length > 0 && rows.Count == 0 && _finished is { Count: > 0 };
        NoMatchText = _localizer.Format("finished.noMatch", search);
    }

    private static DateTimeOffset ClosedAt(ArchivedTask task) => task.Closed ?? task.Started ?? DateTimeOffset.MinValue;

    // 今天, 昨天, 本週稍早 (from Monday of this week), then the month.
    private (string Key, string Title) DayGroup(DateTime today, DateTime at)
    {
        var days = (today - at.Date).Days;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        return days <= 0 ? ("today", _localizer.Get("finished.group.today"))
            : days == 1 ? ("yesterday", _localizer.Get("finished.group.yesterday"))
            : at.Date >= monday ? ("week", _localizer.Get("finished.group.week"))
            : (at.ToString("yyyy-MM", CultureInfo.InvariantCulture), _localizer.Format("finished.group.month", at));
    }

    private FinishedRowViewModel FinishedRow(ArchivedTask task, DateTime today)
    {
        var closed = Local(_time, ClosedAt(task));
        return new FinishedRowViewModel(
            task.Id,
            task.Title,
            task.Type,
            task.Status,
            ResultText(_localizer, task.Status),
            IsAbandoned(task.Status) && !string.IsNullOrWhiteSpace(task.Reason) ? _localizer.Format("finished.reason", task.Reason) : null,
            PrNumber(task.Pr),
            string.IsNullOrWhiteSpace(task.Pr) ? null : task.Pr,
            closed.Date == today ? closed.ToString("HH:mm", CultureInfo.InvariantCulture) : ClosedDay(_localizer, _time, closed),
            Span(_localizer, task.Started, task.Closed) is { } span ? _localizer.Format("finished.duration", span) : null);
    }

    /// <summary>已合併, 已發佈 or 已放棄; any other status as the CLI wrote it.</summary>
    internal static string ResultText(Localizer localizer, string status) => status switch
    {
        "merged" or "released" or "abandoned" => localizer.Get("finished.result." + status),
        _ => status,
    };

    internal static bool IsAbandoned(string status) => string.Equals(status, "abandoned", StringComparison.Ordinal);

    /// <summary>"#n" of a PR link that ends in its number; "PR" for another link; null without one.</summary>
    internal static string? PrNumber(string? url) =>
        string.IsNullOrWhiteSpace(url) ? null
        : Regex.Match(url, @"(\d+)/?$") is { Success: true } match ? "#" + match.Groups[1].Value
        : "PR";

    /// <summary>"MM/dd（週）HH:mm" in the local time zone.</summary>
    internal static string ClosedDay(Localizer localizer, TimeProvider time, DateTimeOffset at)
    {
        var local = Local(time, at);
        var weekday = localizer.Get("finished.weekdays").Split(',')[(int)local.DayOfWeek];
        return localizer.Format(
            "finished.closedDay",
            local.ToString("MM/dd", CultureInfo.InvariantCulture),
            weekday,
            local.ToString("HH:mm", CultureInfo.InvariantCulture));
    }

    /// <summary>"5 分", "5 小時 23 分", "1 天 23 小時" from start to end; null when either is missing.</summary>
    internal static string? Span(Localizer localizer, DateTimeOffset? start, DateTimeOffset? end)
    {
        if (start is not { } from || end is not { } to)
        {
            return null;
        }

        var minutes = Math.Max(0, (int)(to - from).TotalMinutes);
        return minutes < 60 ? localizer.Format("finished.span.minutes", minutes)
            : minutes < 24 * 60 ? localizer.Format("finished.span.hours", minutes / 60, minutes % 60)
            : localizer.Format("finished.span.days", minutes / (24 * 60), minutes / 60 % 24);
    }

    internal static DateTimeOffset Local(TimeProvider time, DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, time.LocalTimeZone);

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
        if (_newTaskTexts.HasSwitched(state, () => NewTaskText, out var typed, out var isLeftKept) && (typed is not null || isLeftKept))
        {
            NewTaskText = typed ?? string.Empty;
        }

        var pending = PendingRows(state);
        _liveCount = state.Workspaces.Count + pending.Count;
        _liveLoading = state.RepositoryPath is not null && !state.Loaded;
        _liveEmpty = state.Loaded && state.Workspaces.Count == 0 && pending.Count == 0;
        _liveError = state.Error is { } error ? _localizer.Format("workspaces.error", error) : null;
        TrackArchive(state);
        RefreshText = state.Refreshing ? _localizer.Get("workspaces.refreshing")
            : state.RefreshedAt is { } at ? _localizer.Format("workspaces.refreshed", Ago(at))
            : string.Empty;

        // The badges come from the same rule as the inbox, so the rows and the inbox agree.
        var counts = InboxBuilder.Build(state).ByWorkspace;
        var all = state.Workspaces.Select(w => Row(w, WorkspaceAttention.Of(state, w, state.Details.GetValueOrDefault(w.Id)), counts.GetValueOrDefault(w.Id))).ToArray();

        // What waits comes from the same rule as the numbers (one-waiting-rule). It also has what a workspace's own state
        // does not show, a merged one last.
        var waiting = WorkRows.Of(state).Where(r => r is { Kind: WorkRowKind.Workspace, IsWaiting: true }).Select(r => r.WorkspaceId!).Distinct(StringComparer.Ordinal).ToList();
        var late = waiting.SelectMany(id => all.Where(r => r.Id == id && r.StateKey != "waiting" && !r.IsFailed)).ToArray();

        Groups.Clear();
        foreach (var key in GroupOrder)
        {
            // A workspace whose agent failed waits for the developer too: first in 等你. So does a new task whose claude
            // did not start, above every row of 等你; the new tasks are above the workspaces of their group.
            var own = all.Where(r => r.StateKey == key);
            var rows = key == "waiting" ? [.. all.Where(r => r.IsFailed), .. own, .. late] : own.Except(late).ToArray();
            var mine = pending.Where(r => r.StateKey == key);
            PendingRowViewModel[] news = key == "waiting" ? [.. pending.Where(r => r.StateKey == "failed"), .. mine] : [.. mine];
            if (rows.Length + news.Length > 0)
            {
                Groups.Add(new WorkspaceGroupViewModel(key, _localizer.Get("workspaces.state." + key), rows.Length + news.Length, rows) { PendingRows = news });
            }
        }

        ShowView();
    }

    // The new tasks whose chat has not linked to a workspace and whose row was not removed, newest first (pending-row).
    private List<PendingRowViewModel> PendingRows(HubState state) =>
        [.. state.ShownSessions
            .Where(s => s.IsNewTask && s.WorkspaceId is null && !s.HiddenFromPending)
            .Select(s => (Session: s, First: state.Transcripts.GetValueOrDefault(s.SessionId)?.Entries.OfType<DeveloperMessage>().FirstOrDefault()))
            .OrderByDescending(p => p.First?.At ?? p.Session.At)
            .Select(p => PendingRow(state, p.Session, p.First))];

    // Its state comes from its chat (pending-model): failed when claude did not start, running while a turn runs and
    // nothing waits for an answer, otherwise waiting for the developer (pending-no-workspace).
    private PendingRowViewModel PendingRow(HubState state, AgentSessionInfo session, DeveloperMessage? first)
    {
        var request = first is null ? session.Name : NewTaskPrompt.RequestOf(first.Text);
        var key = WorkspaceSessions.TurnActivityOf(state, session) switch
        {
            SessionActivity.Failed => "failed",
            SessionActivity.Working => "running",
            _ => "waiting",
        };
        var status = key switch
        {
            "failed" => _localizer.Format("workspaces.pending.failed", Reason(session)),
            "running" => _localizer.Get("workspaces.pending.creating"),
            _ => _localizer.Get("workspaces.pending.noWorkspace"),
        };
        return new PendingRowViewModel(
            session.SessionId,
            FirstLine(request) ?? session.Name,
            request,
            status,
            key,
            _localizer.Get("workspaces.state." + key),
            Sent(first?.At ?? session.At));
    }

    private string Reason(AgentSessionInfo session) => Reason(_localizer, session);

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

    // Another repository starts on 進行中 and forgets the archive (a read still running is dropped); a workspace that
    // left the live list makes the archive stale (archive-reads).
    private void TrackArchive(HubState state)
    {
        if (!RepositoryPaths.Same(state.RepositoryPath, _repository))
        {
            _repository = state.RepositoryPath;
            _archiveReads++;
            _finished = null;
            _finishedError = null;
            _finishedLoading = false;
            _archiveStale = false;
            _liveIds = new HashSet<string>(StringComparer.Ordinal);
            SearchText = string.Empty;
            ShowFinished = false;
            BuildFinished();
        }

        if (!state.Loaded)
        {
            return;
        }

        var ids = state.Workspaces.Select(w => w.Id).ToHashSet(StringComparer.Ordinal);
        if (_liveIds.Any(id => !ids.Contains(id)))
        {
            _archiveStale = true;
        }

        _liveIds = ids;
    }

    private WorkspaceRowViewModel Row(WorkspaceInfo workspace, WorkspaceAttention attention, WorkspaceInboxCounts? counts)
    {
        var status = attention.Status;
        var key = StateKey(attention.Activity);
        return new WorkspaceRowViewModel(
            workspace.Id,
            workspace.Title,
            workspace.Type,
            ShowTerminal: status.IsTerminal,
            _localizer.Get("workspaces.terminal"),
            PhaseText(workspace.Phase),
            Segments(workspace.Phase),
            key,
            _localizer.Get("workspaces.state." + key),
            status.At is { } active ? _localizer.Format("workspaces.updated", Ago(active)) : null)
        {
            Badges = counts is null ? [] : Badges(workspace.Id, attention, counts),
            IsFailed = attention.Activity == SessionActivity.Failed,
        };
    }

    // The review stops that wait, 待決定, 權限確認 (warning red when one is risky), 要驗收, 已合併, in that order; none for a count of 0.
    private List<WorkspaceBadgeViewModel> Badges(string id, WorkspaceAttention attention, WorkspaceInboxCounts counts)
    {
        var badges = attention.Stops
            .Select((stop, k) => new WorkspaceBadgeViewModel(id, "review", ReviewStopTexts.Badge(_localizer, stop, attention.LowConfidence), BadgeTone.Attention) { Number = k + 1 })
            .ToList();
        if (counts.Decisions > 0)
        {
            badges.Add(new(id, "decide", _localizer.Format("workspaces.badge.decide", counts.Decisions), BadgeTone.Attention));
        }

        if (counts.Permissions > 0)
        {
            badges.Add(new(id, "permission", _localizer.Format("workspaces.badge.permission", counts.Permissions),
                counts.AnyRiskyPermission ? BadgeTone.Warning : BadgeTone.Attention));
        }

        if (counts.ManualCases > 0)
        {
            badges.Add(new(id, "verify", _localizer.Format("workspaces.badge.verify", counts.ManualCases), BadgeTone.Attention));
        }

        if (counts.Merged)
        {
            badges.Add(new(id, "merged", _localizer.Get("workspaces.badge.merged"), BadgeTone.Success));
        }

        return badges;
    }

    private string Ago(DateTimeOffset at) => Ago(_localizer, _time, at);
}

/// <summary>A state group of the list: its key (waiting, running, idle), title, count, and rows.</summary>
public sealed record WorkspaceGroupViewModel(string Key, string Title, int Count, IReadOnlyList<WorkspaceRowViewModel> Rows)
{
    public string AutomationId => $"WorkspaceGroup-{Key}";

    /// <summary>The new tasks shown above <see cref="Rows"/>, newest first (pending-row); <see cref="Count"/> counts them.</summary>
    public IReadOnlyList<PendingRowViewModel> PendingRows { get; init; } = [];

    // UI Automation names the list item after it.
    public override string ToString() => Title;
}

/// <summary>
/// The section of one repository of the open group: <see cref="StateText"/> "1 等你 · 2 執行中" also while it is
/// collapsed, <see cref="MessageText"/> the one line of a repository without work or that cannot be read, and
/// <see cref="Groups"/> its rows, the waiting ones first.
/// </summary>
public sealed record WorkspaceRepositoryViewModel(string Key, string Path, string StateText, string? MessageText, IReadOnlyList<WorkspaceGroupViewModel> Groups)
{
    public string AutomationId => "WorkspaceRepo-" + Key;

    public bool IsCollapsed { get; init; }

    /// <summary>"編輯專案組 ›" or "到檢查頁 ›" of one that cannot be read (WorkspaceRepoFix-…); null otherwise.</summary>
    public string? FixText { get; init; }

    /// <summary>"再顯示 N 個閒置" (WorkspaceRepoMore-…); null while all show.</summary>
    public string? MoreText { get; init; }

    // UI Automation names the list item after it.
    public override string ToString() => Key;
}

/// <summary>A repository to start a new task in, by its name in the group.</summary>
public sealed record RepositoryChoice(string Key, string Path)
{
    // The combo box and UI Automation show it.
    public override string ToString() => Key;
}

/// <summary>
/// One row of the list. <see cref="TimeText"/> is "最後更新 …" with the last activity of the agent whose state the row
/// shows, null when none ever ran; <see cref="ShowTerminal"/> marks a row whose agent is a terminal's.
/// </summary>
public sealed record WorkspaceRowViewModel(
    string Id,
    string Title,
    string Type,
    bool ShowTerminal,
    string TerminalText,
    string PhaseText,
    IReadOnlyList<PhaseSegment> Segments,
    string StateKey,
    string StateText,
    string? TimeText)
{
    /// <summary>What the inbox has of the workspace (review stops, 待決定, 權限確認, 要驗收, 已合併), in that order; empty when it has none.</summary>
    public IReadOnlyList<WorkspaceBadgeViewModel> Badges { get; init; } = [];

    /// <summary>True when the workspace's app session ended on its own: state 已停止（錯誤）, red dot and border, first in 等你.</summary>
    public bool IsFailed { get; init; }

    /// <summary>What the AutomationIds of the row end in: the id, and in a group "&lt;repo&gt;-&lt;id&gt;".</summary>
    public string Key { get; init; } = Id;

    /// <summary>The folder of the row's repository, which every action passes on; null for the only one.</summary>
    public string? Repository { get; init; }

    /// <summary>The most urgent matter (WorkspaceReason-…); null when nothing waits.</summary>
    public string? ReasonText { get; init; }

    /// <summary>"另有 …" (WorkspaceOther-…); null when nothing else waits.</summary>
    public string? OtherText { get; init; }

    public bool CanClose { get; init; }

    public bool CanRestart { get; init; }

    public bool CanDismiss { get; init; }

    public bool IsConfirmingClose { get; init; }

    /// <summary>無法收尾：…; null otherwise.</summary>
    public string? CloseError { get; init; }

    /// <summary>無法重新啟動 agent：…; null otherwise.</summary>
    public string? RestartError { get; init; }

    /// <summary>"開啟 PR #n ↗" or "開啟 MR !n ↗" while a PR / MR card waits (WorkspaceOpenPr-…); null otherwise.</summary>
    public string? OpenPrText { get; init; }

    public IRelayCommand? OpenPrCommand { get; init; }

    // UI Automation names the list item after it.
    public override string ToString() => Title;
}

/// <summary>
/// A new task started from the workspaces page whose chat has not linked to a workspace yet (pending-row):
/// <see cref="StateKey"/> is running (正在建立工作區…), failed (claude did not start; 再試一次) or waiting (the turn
/// ended without a workspace). <see cref="Title"/> is the first line of the request, <see cref="Request"/> all of it.
/// </summary>
public sealed record PendingRowViewModel(
    Guid SessionId,
    string Title,
    string Request,
    string StatusText,
    string StateKey,
    string StateText,
    string TimeText)
{
    /// <summary>True when claude did not start: 再試一次 shows.</summary>
    public bool CanRetry => StateKey == "failed";

    /// <summary>True when the row can be removed (failed or waiting); a running one cannot.</summary>
    public bool CanRemove => StateKey != "running";

    public string AutomationId => $"PendingRow-{SessionId}";

    // UI Automation names the list item after it.
    public override string ToString() => Title;
}

/// <summary>A closing-day group of 已結束: key today, yesterday, week, or yyyy-MM; its title, count and rows.</summary>
public sealed record FinishedGroupViewModel(string Key, string Title, int Count, IReadOnlyList<FinishedRowViewModel> Rows)
{
    public string AutomationId => $"WorkspaceGroup-{Key}";

    // UI Automation names the list item after it.
    public override string ToString() => Title;
}

/// <summary>
/// One finished workshop of 已結束. <see cref="ResultKey"/> is merged, released or abandoned; <see cref="ReasonText"/>
/// "原因：…" only for an abandoned one with a reason; <see cref="PrText"/> "#n" and <see cref="PrUrl"/> only with a PR;
/// <see cref="ClosedText"/> HH:mm today, else MM/dd（週）HH:mm; <see cref="DurationText"/> "歷時 …" (closed - started).
/// </summary>
public sealed record FinishedRowViewModel(
    string Id,
    string Title,
    string Type,
    string ResultKey,
    string ResultText,
    string? ReasonText,
    string? PrText,
    string? PrUrl,
    string ClosedText,
    string? DurationText)
{
    /// <summary>What the AutomationIds of the row end in: the id, and in a group "&lt;repo&gt;-&lt;id&gt;".</summary>
    public string Key { get; init; } = Id;

    /// <summary>The name of the row's repository (FinishedRepo-…); null without a group.</summary>
    public string? RepositoryText { get; init; }

    /// <summary>✓ for merged and released, ✕ for abandoned: the result never rests on color alone.</summary>
    public string ResultGlyph => ResultKey == "abandoned" ? "✕" : "✓";

    /// <summary>True for merged and released (ok green); false for abandoned (muted gray).</summary>
    public bool IsSuccess => ResultKey != "abandoned";

    // UI Automation names the list item after it.
    public override string ToString() => Title;
}

/// <summary>How a badge stands out: attention (the accent), warning red, or success green.</summary>
public enum BadgeTone
{
    Attention,
    Warning,
    Success,
}

/// <summary>One badge of a workspace row; <see cref="Kind"/> is review, decide, permission, verify, or merged.</summary>
public sealed record WorkspaceBadgeViewModel(string WorkspaceId, string Kind, string Text, BadgeTone Tone)
{
    /// <summary>Tells the badges of one kind apart: the mockup and the spec may both wait.</summary>
    public int Number { get; init; } = 1;

    public string AutomationId => $"WorkspaceBadge-{Kind}-{WorkspaceId}" + (Number > 1 ? "-" + Number : string.Empty);
}
