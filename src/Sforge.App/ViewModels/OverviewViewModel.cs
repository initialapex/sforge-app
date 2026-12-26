using System.Globalization;
using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// 總覽: one list of the work of every repository of the open group, what waits on top (overview-list), and the issues. A
/// click on a row raises <see cref="OpenRequested"/>; its buttons close a merged workspace, restart or dismiss a failed
/// agent, and open the PR / MR page, all without leaving the page (overview-row-actions).
/// </summary>
/// <remarks>
/// Every hub change that is not a conversation's own derives the rows again, so relative times stay current as on the
/// other pages. The rows are records told apart by <see cref="IOverviewRow.AutomationId"/>; the View keeps the focus and
/// the scroll position by it, and what the developer began on a row (a confirmation, an error) is kept here by it.
/// </remarks>
public sealed partial class OverviewViewModel : ObservableObject
{
    /// <summary>How many rows that neither wait nor have an agent that stopped show before "show more".</summary>
    public const int WorkspacesShown = 8;

    /// <summary>How many issues show before "show more".</summary>
    public const int IssuesShown = 6;

    private const string DefaultBase = "develop";

    private readonly ForgeHub _hub;
    private readonly IOpenGroup _groups;
    private readonly IGroupIssues _issueSource;
    private readonly IFileSystem _files;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;

    // What the last read of the issues gave, by repository; one without an entry was not read yet.
    private readonly Dictionary<string, CliResult<IssueList>> _issueResults = new(RepositoryPaths.Comparer);
    private readonly HashSet<string> _issuesBeingRead = new(RepositoryPaths.Comparer);

    // The base branches the copies for the agents follow, by repository; read when the page shows, not on every change.
    private readonly Dictionary<string, string> _baseBranches = new(RepositoryPaths.Comparer);

    // The rows that expand in their place; null in a page that only opens them.
    private readonly InPlaceRows? _inPlace;

    // Where the rows stand, by AutomationId; empty when they take the places of the rule.
    private List<string> _places = [];

    private string? _groupId;
    private int _issueRead;
    private bool _isShown;
    private bool _isRefreshing;
    private bool _showsAllWorkspaces;
    private bool _showsAllIssues;

    public OverviewViewModel(
        ForgeHub hub,
        IOpenGroup groups,
        IGroupIssues issues,
        IFileSystem files,
        Localizer localizer,
        TimeProvider time,
        ILinkOpener? links = null,
        IWorkspaceCloser? closer = null,
        IAgentSessions? sessions = null,
        INotificationService? notifications = null,
        IFolderOpener? folders = null,
        QuestionDesk? desk = null,
        WaitDesk? waits = null)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(localizer);
        _hub = hub;
        _groups = groups;
        _issueSource = issues;
        _files = files;
        _localizer = localizer;
        _time = time;
        _inPlace = waits is null ? null : new InPlaceRows(waits, () => Build(_hub.State));
        Actions = new WorkRowActions(hub, localizer, time, () => Build(_hub.State), closer, sessions, links, notifications, folders, desk);
        hub.Changed += (_, e) =>
        {
            if (!e.IsConversationOnly)
            {
                Build(e.State);
                ReadMissingIssues(e.State);
            }
        };
        groups.Changed += (_, _) => OnGroupChanged();
        OnGroupChanged();
    }

    /// <summary>The developer chose something to open.</summary>
    public event EventHandler<OverviewTarget>? OpenRequested;

    /// <summary>The group's settings were asked for (the link, or the line of a folder that is gone).</summary>
    public event EventHandler? EditRequested;

    /// <summary>重新整理 was pressed: the window lists the current repository again, which the group does not follow.</summary>
    public event EventHandler? RefreshRequested;

    public string Title => _localizer.Get("nav.overview");

    public string RefreshLabel => _localizer.Get("workspaces.refresh");

    public string EditLabel => _localizer.Get("overview.edit");

    public string CurrentText => _localizer.Get("overview.current");

    public string WorkspacesTitle => _localizer.Get("overview.work");

    public string IssuesTitle => _localizer.Get("nav.issues");

    /// <summary>The expanded row; the View moves the focus for it.</summary>
    internal InPlaceRows? InPlace => _inPlace;

    /// <summary>The buttons of the rows; what was begun on one is kept by its AutomationId.</summary>
    public WorkRowActions Actions { get; }

    /// <summary>「X」的 N 個 repo：等你的排在最上面，再來是停下來的、執行中和閒置。</summary>
    [ObservableProperty]
    private string _lead = string.Empty;

    /// <summary>剛剛更新, N 分鐘前更新, or 正在更新… while a read runs.</summary>
    [ObservableProperty]
    private string _refreshText = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<OverviewRepository> _repositories = [];

    /// <summary>Those that cannot be read: each has a line with the reason and the way to repair it.</summary>
    [ObservableProperty]
    private IReadOnlyList<OverviewRepository> _unreadableRepositories = [];

    /// <summary>How many rows of the group wait.</summary>
    [ObservableProperty]
    private int _waitingCount;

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
        _places = [];
        _inPlace?.ForgetSent();
        Build(_hub.State);
    }

    // resume-sorting: an expanded row holds the places also while nothing else does.
    partial void OnIsListInUseChanged(bool value)
    {
        if (!value && _inPlace is not { IsExpanded: true })
        {
            ApplyOrder();
        }
    }

    /// <summary>"N 件等你" (OverviewWaitingCount); null when nothing waits.</summary>
    [ObservableProperty]
    private string? _waitingText;

    /// <summary>"✓ 沒有事等你。…" (OverviewNothingWaiting); null while something waits or an agent stopped, while it is still read, or without any row.</summary>
    [ObservableProperty]
    private string? _nothingWaitingText;

    /// <summary>"不含讀不到的 X" or "還在讀 X…"; null when every repository was read.</summary>
    [ObservableProperty]
    private string? _note;

    /// <summary>"正在讀取 N 個 repo…" until the first repository was read; null afterwards.</summary>
    [ObservableProperty]
    private string? _loadingText;

    /// <summary>
    /// Every row that waits or whose agent stopped, then the first <see cref="WorkspacesShown"/> of the others, or all
    /// after <see cref="ShowAllWorkspacesCommand"/>.
    /// </summary>
    [ObservableProperty]
    private IReadOnlyList<OverviewWorkspace> _workspaces = [];

    /// <summary>How many rows there are, also those behind <see cref="MoreWorkspacesText"/>.</summary>
    [ObservableProperty]
    private int _workspaceCount;

    [ObservableProperty]
    private string? _workspacesEmptyText;

    /// <summary>"再顯示 N 個" or "只顯示前 N 個"; null while all fit.</summary>
    [ObservableProperty]
    private string? _moreWorkspacesText;

    [ObservableProperty]
    private IReadOnlyList<OverviewIssue> _issues = [];

    [ObservableProperty]
    private int _issueCount;

    /// <summary>The number of open issues (OverviewIssuesCount); null while none could be read (issues-truth decision).</summary>
    [ObservableProperty]
    private string? _issueCountText;

    /// <summary>As <see cref="Note"/>, for the issues: a repository can be read while its tracker cannot.</summary>
    [ObservableProperty]
    private string? _issuesNote;

    [ObservableProperty]
    private string? _issuesLoadingText;

    [ObservableProperty]
    private string? _issuesEmptyText;

    [ObservableProperty]
    private string? _moreIssuesText;

    /// <summary>Which repository's issues could not be read, and why; null when all were.</summary>
    [ObservableProperty]
    private string? _issuesError;

    /// <summary>Which repositories an agent started now can read.</summary>
    [ObservableProperty]
    private string _agentsReadText = string.Empty;

    /// <summary>What <see cref="AgentsReadText"/> means for the current repository; null while the switch is off.</summary>
    [ObservableProperty]
    private string? _agentsReadTip;

    /// <summary>True when the folder of a repository is there.</summary>
    public bool FolderExists(string repository) => _files.DirectoryExists(repository);

    /// <summary>Called when the page shows: reads the issues of every repository.</summary>
    public Task ShowAsync()
    {
        // The page may show at the hub's change, before the group says that it changed.
        FollowGroup();
        _isShown = _groups.Current is not null;
        ReadBaseBranches();
        return ReadIssuesAsync();
    }

    /// <summary>Reads every repository and its issues again.</summary>
    [RelayCommand]
    private async Task RefreshAsync()
    {
        _isRefreshing = true;
        ApplyOrder();
        try
        {
            RefreshRequested?.Invoke(this, EventArgs.Empty);
            ReadBaseBranches();
            await Task.WhenAll(_groups.RefreshAsync(), ReadIssuesAsync()).ConfigureAwait(true);
        }
        finally
        {
            _isRefreshing = false;
            ApplyOrder();
        }
    }

    /// <summary>Shows every workspace, or the first ones again.</summary>
    [RelayCommand]
    private void ShowAllWorkspaces()
    {
        _showsAllWorkspaces = !_showsAllWorkspaces;
        Build(_hub.State);
    }

    /// <summary>Shows every issue, or the first ones again.</summary>
    [RelayCommand]
    private void ShowAllIssues()
    {
        _showsAllIssues = !_showsAllIssues;
        Build(_hub.State);
    }

    /// <summary>OverviewClose-…: reads the uncommitted files, and the row asks for the confirmation.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task CloseAsync(OverviewWorkspace row) => Actions.AskToCloseAsync(row.AutomationId, row.RepositoryPath, row);

    /// <summary>OverviewCloseRetry-…: reads the uncommitted files again.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RetryCloseAsync(OverviewWorkspace row) => CloseAsync(row);

    /// <summary>OverviewCloseOpenFolder-…: opens the workspace's folder.</summary>
    [RelayCommand]
    private void OpenCloseFolder(OverviewWorkspace row) => Actions.OpenFolder(row);

    /// <summary>OverviewCloseCancel-….</summary>
    [RelayCommand]
    private void CancelClose(OverviewWorkspace row) => Actions.CancelClose(row.AutomationId);

    /// <summary>OverviewCloseConfirm-… and OverviewCloseDiscard-…: closes the workspace in the row's repository; the app stays where it is.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ConfirmCloseAsync(OverviewWorkspace row) => Actions.ConfirmCloseAsync(row.AutomationId);

    /// <summary>OverviewRestart-…: starts the row's failed agent again.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RestartAsync(OverviewWorkspace row)
    {
        _inPlace?.Act(row.AutomationId);
        return Actions.RestartAsync(row.AutomationId, row.FailedSessionId);
    }

    /// <summary>OverviewDismiss-…: the row's failure, or its agent that stopped, needs nothing.</summary>
    [RelayCommand]
    private void Dismiss(OverviewWorkspace row)
    {
        _inPlace?.Act(row.AutomationId);
        Actions.Dismiss(row);
    }

    /// <summary>OverviewLastLineButton-…: the conversation of the row's agent, beside its page.</summary>
    [RelayCommand]
    private void Chat(OverviewWorkspace row) => OpenRequested?.Invoke(this, new WorkspaceChatTarget(row.RepositoryPath, row.Id));

    [RelayCommand]
    private void Edit() => EditRequested?.Invoke(this, EventArgs.Empty);

    private void OnGroupChanged()
    {
        FollowGroup();
        ReadBaseBranches();
        Build(_hub.State);
    }

    // Another group, or none: what still runs belongs to the one before.
    private void FollowGroup()
    {
        var id = _groups.Current?.Id;
        if (id == _groupId)
        {
            return;
        }

        _groupId = id;
        _inPlace?.Leave();
        _inPlace?.ForgetSent();
        _issueRead++;
        _issueResults.Clear();
        _issuesBeingRead.Clear();
        _isShown = false;
        _showsAllWorkspaces = false;
        _showsAllIssues = false;
        _places = [];
        Actions.Clear();
    }

    private Task ReadIssuesAsync()
    {
        _issueRead++;
        _issuesBeingRead.Clear();

        // The card of a repository without sforge says so; its tracker is not known, so there is nothing to read.
        var reads = (_groups.Current?.Folders ?? []).Where(f => GroupRepository.IsSetUpIn(f, _files)).ToList().ConvertAll(ReadIssuesAsync);
        Build(_hub.State);
        return Task.WhenAll(reads);
    }

    // A repository that joined the open group, or that was repaired, while the page shows: nobody read its issues yet.
    private void ReadMissingIssues(HubState state)
    {
        if (!_isShown)
        {
            return;
        }

        foreach (var folder in _groups.Current?.Folders ?? [])
        {
            if (!_issueResults.ContainsKey(folder) && !_issuesBeingRead.Contains(folder) && state.In(folder) is { Loaded: true, Error: null })
            {
                _ = ReadIssuesAsync(folder);
            }
        }
    }

    private async Task ReadIssuesAsync(string repository)
    {
        var read = _issueRead;
        _issuesBeingRead.Add(repository);
        CliResult<IssueList> result;
        try
        {
            result = await _issueSource.ListAsync(repository).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            result = CliResult<IssueList>.Failed(ex.Message);
        }

        // A newer read, or another group, made this one late.
        if (read == _issueRead)
        {
            _issuesBeingRead.Remove(repository);
            _issueResults[repository] = result;
            Build(_hub.State);
        }
    }

    private void ReadBaseBranches()
    {
        _baseBranches.Clear();
        foreach (var folder in _groups.Current?.Folders ?? [])
        {
            _baseBranches[folder] = BaseBranchOf(folder);
        }
    }

    private string BaseBranchOf(string repository)
    {
        try
        {
            if (_files.ReadAllText(Path.Combine(repository, ".sforge.json")) is { Length: > 0 } text)
            {
                using var config = JsonDocument.Parse(text);
                if (config.RootElement.ValueKind == JsonValueKind.Object
                    && config.RootElement.TryGetProperty("baseBranch", out var value)
                    && value.ValueKind == JsonValueKind.String
                    && value.GetString() is { Length: > 0 } branch)
                {
                    return branch;
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // The check page says what is wrong with the file; this line only names a branch.
        }

        return DefaultBase;
    }

    private void Build(HubState state)
    {
        if (_groups.Current is not { } group)
        {
            Clear();
            return;
        }

        var parts = GroupRepository.Of(state, group, _files);
        Lead = _localizer.Format("overview.lead", parts.Count, group.Name);
        BuildWorkspaces(state, group, parts);
        BuildIssues(parts);
        Repositories = [.. parts.Select(Card)];
        UnreadableRepositories = [.. Repositories.Where(r => r.IsUnreadable)];
        Note = NoteOf(parts, p => p.IsReading, p => p.IsUnreadable);
        LoadingText = LoadingOf(parts, p => p.IsReading, p => p.IsUnreadable);

        // A list alone, without what each workspace says, would read as "nothing waits"; so would an agent that stopped.
        NothingWaitingText = LoadingText is null && WaitingCount == 0 && WorkspaceCount > 0 && !Workspaces.Any(NeedsALook) && !parts.Any(p => p.IsReading || p.IsUnsettled)
            ? _localizer.Get("overview.nothingWaiting")
            : null;
        WorkspacesEmptyText = LoadingText is null && WorkspaceCount == 0 ? _localizer.Get("overview.workspacesEmpty") : null;
        RefreshText = RefreshTextOf(state, parts);
        BuildAgentsRead(group, parts);

        // Last: it may change the hub.
        _inPlace?.Settle([.. Workspaces.Select(r => new InPlaceStop(r.AutomationId, r.AutomationId, r.IsWaiting && r.Countdown is null))]);
    }

    private void Clear()
    {
        Repositories = [];
        UnreadableRepositories = [];
        WaitingCount = 0;
        WaitingText = null;
        Workspaces = [];
        WorkspaceCount = 0;
        HasNewOrder = false;
        Issues = [];
        (IssueCount, IssueCountText) = (0, null);
        (Note, LoadingText, NothingWaitingText, WorkspacesEmptyText, MoreWorkspacesText) = (null, null, null, null, null);
        (IssuesNote, IssuesLoadingText, IssuesEmptyText, MoreIssuesText, IssuesError) = (null, null, null, null, null);
        (Lead, RefreshText, AgentsReadText, AgentsReadTip) = (string.Empty, string.Empty, string.Empty, null);
    }

    // A workspace or an issue that is listed twice: each row still needs a name of its own,
    // which the list keeps its control and the focus by.
    private static List<T> Named<T>(IEnumerable<T> rows, Func<T, string, T> rename)
        where T : IOverviewRow
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var named = new List<T>();
        foreach (var row in rows)
        {
            var id = row.AutomationId;
            for (var n = 2; !used.Add(id); n++)
            {
                id = row.AutomationId + "-" + n;
            }

            named.Add(id == row.AutomationId ? row : rename(row, id));
        }

        return named;
    }

    private void BuildWorkspaces(HubState state, RepositoryGroup group, List<GroupRepository> parts)
    {
        var listed = WorkRows.Of(state, group.Folders);
        var all = Named(
            from row in listed
            let part = parts.First(p => RepositoryPaths.Same(p.Path, row.Repository))
            where part.State is not null && part.Shows(row.Row)
            select RowOf(part, part.State!, row.Row),
            (row, id) => row with { AutomationId = id });
        if (_inPlace is not null)
        {
            var kept = _inPlace.Update(all.ConvertAll(r => new InPlaceSource(r.AutomationId, r.RepositoryPath, r.Origin.Row, r.Origin.State) { Title = r.Title }));
            if (kept is not null && parts.Find(p => RepositoryPaths.Same(p.Path, kept.Repository)) is { } home)
            {
                all.Add(RowOf(home, kept.State, kept.Row));
            }

            all = all.ConvertAll(_inPlace.Show);
        }

        Actions.KeepOnly(all, r => r.AutomationId);
        all = all.ConvertAll(r => Actions.WithState(r.AutomationId, r));
        var waiting = WorkRows.CountWaiting(listed.Select(r => r.Row));
        WaitingCount = waiting;
        WaitingText = waiting > 0 ? _localizer.Format("overview.waits", waiting) : null;
        WorkspaceCount = all.Count;

        // While the list is in use, or one of them is expanded, the rows stay where they are, also when they begin to wait; new ones come last.
        var isHeld = (IsListInUse || _inPlace is { IsExpanded: true }) && _places.Count > 0;
        List<OverviewWorkspace> standing = isHeld
            ? [.. all.OrderBy(r => _places.IndexOf(r.AutomationId) is >= 0 and var at ? at : int.MaxValue)]
            : all;
        HasNewOrder = !standing.SequenceEqual(all);
        _places = standing.ConvertAll(r => r.AutomationId);

        // Nor does a row that shows go behind "show more" then.
        HashSet<string> stay = isHeld ? [.. Workspaces.Select(r => r.AutomationId)] : [];
        var others = 0;
        Workspaces = [.. standing.Where(r => NeedsALook(r) || ++others <= WorkspacesShown || _showsAllWorkspaces || stay.Contains(r.AutomationId))];
        MoreWorkspacesText = _showsAllWorkspaces ? others > WorkspacesShown ? _localizer.Format("overview.less", WorkspacesShown) : null
            : all.Count > Workspaces.Count ? _localizer.Format("overview.more", all.Count - Workspaces.Count)
            : null;
    }

    // What waits, and an agent that stopped: "show more" never hides them.
    private static bool NeedsALook(OverviewWorkspace row) => row.IsWaiting || row.PausedSessionId is not null || row.InPlace is { IsExpanded: true };

    private OverviewWorkspace RowOf(GroupRepository part, HubState state, WorkRow row)
    {
        var workspace = row.WorkspaceId is null ? null : state.Workspaces.First(w => w.Id == row.WorkspaceId);
        var session = row.SessionId is { } id ? state.Sessions.FirstOrDefault(s => s.SessionId == id) : null;
        var last = workspace is not null ? row.Attention?.Status.At ?? workspace.ActivityUpdatedAt
            : session is not null ? WorkspaceSessions.LastActivityAt(state, session)
            : null;
        var key = row.WorkspaceId ?? row.SessionId?.ToString("D") ?? string.Empty;
        return Actions.Describe(new OverviewWorkspace(
            part.Key,
            key,
            $"Overview{OverviewWorkspace.NameOf(row.Kind)}-{part.Key}-{key}",
            workspace?.Title ?? (session is null ? string.Empty : ChatsViewModel.TitleOf(state, session)),
            workspace is null ? string.Empty : WorkspacesViewModel.PhaseText(workspace.Phase),
            row.Activity,
            row.IsWaiting ? WorkRowTexts.Waited(_localizer, _time, row.WaitingSince) ?? string.Empty : Ago(last),
            Open(WorkRowTexts.Target(part.Path, row)))
        {
            Kind = row.Kind,
            Origin = (row, state),
            OpenText = _inPlace is null ? null : _localizer.Get(row.Kind == WorkRowKind.Workspace ? "inPlace.openWorkspace" : "inPlace.openChat"),
            SessionId = row.SessionId,
            RepositoryPath = part.Path,
            KindText = row.Kind switch
            {
                WorkRowKind.Chat => _localizer.Get("overview.kind.chat"),
                WorkRowKind.NewTask => _localizer.Get("overview.kind.newTask"),
                _ => null,
            },
            StatusText = row is { Kind: WorkRowKind.NewTask, Activity: SessionActivity.Working } ? _localizer.Get("workspaces.pending.creating") : null,
            Segments = workspace is null ? [] : WorkspacesViewModel.Segments(workspace.Phase),
        }, row, state);
    }

    private void BuildIssues(List<GroupRepository> parts)
    {
        var all = Named(parts
            .Where(p => !p.IsUnreadable)
            .SelectMany(p => (_issueResults.GetValueOrDefault(p.Path)?.Value?.Issues ?? []).Select(i => (Part: p, Issue: i)))
            .OrderByDescending(x => x.Issue.UpdatedAt ?? DateTimeOffset.MinValue)
            .Select(x => new OverviewIssue(
                x.Part.Key,
                x.Issue.Number,
                $"OverviewIssue-{x.Part.Key}-{x.Issue.Number}",
                x.Issue.Title,
                x.Issue.UpdatedAt is { } at ? _localizer.Format("issues.updated", Ago(at)) : string.Empty,
                Open(new IssueTarget(x.Part.Path, x.Issue.Number)))),
            (row, id) => row with { AutomationId = id });
        IssueCount = all.Count;
        Issues = _showsAllIssues ? all : [.. all.Take(IssuesShown)];
        MoreIssuesText = MoreText(all.Count, IssuesShown, _showsAllIssues);

        bool IsReading(GroupRepository part) => !part.IsUnreadable && !_issueResults.ContainsKey(part.Path);
        bool IsFailed(GroupRepository part) => !part.IsUnreadable && _issueResults.TryGetValue(part.Path, out var result) && result.Value is null;
        bool IsWithout(GroupRepository part) => part.IsUnreadable || IsFailed(part);
        var errors = parts.Where(IsFailed).Select(p => _localizer.Format("overview.issuesFailed", p.Key, _issueResults[p.Path].Message)).ToList();
        IssuesError = errors.Count > 0 ? string.Join(Environment.NewLine, errors) : null;
        IssuesNote = NoteOf(parts, IsReading, IsWithout);
        IssuesLoadingText = LoadingOf(parts, IsReading, IsWithout);

        // issues-truth: what was not read is not said to be empty, and no number stands for it.
        IssueCountText = parts.Exists(p => !IsReading(p) && !IsWithout(p)) ? all.Count.ToString(CultureInfo.CurrentCulture) : null;
        IssuesEmptyText = all.Count == 0 && !parts.Exists(p => IsReading(p) || IsWithout(p)) ? _localizer.Get("overview.issuesEmpty") : null;
    }

    private OverviewRepository Card(GroupRepository part)
    {
        var isWaiting = part is { IsReading: false, IsUnreadable: false, WaitingCount: > 0 };
        var switchText = part.Place < 9
            ? _localizer.Format("overview.switchKey", part.Key, "Ctrl+" + (part.Place + 1))
            : _localizer.Format("overview.switch", part.Key);
        var state = part.IsUnreadable ? part.UnreadableText(_localizer)
            : part.IsReading || part.IsUnsettled ? _localizer.Get("overview.reading")
            : isWaiting ? _localizer.Format("overview.waits", part.WaitingCount)
            : part.PausedCount > 0 ? _localizer.Format("overview.paused", part.PausedCount)
            : _localizer.Get("overview.noWaits");
        var details = part.IsReading || part.IsUnreadable ? string.Empty : CountsText(part);
        return new OverviewRepository(
            part.Key,
            part.Path,
            part.IsCurrent,
            part.IsUnreadable,
            part.IsMissing,
            part.WaitingCount,
            state,
            details,
            part.IsMissing ? new RelayCommand(Edit) : Open(new RepositoryTarget(part.Path)))
        {
            IsReading = part.IsReading || part.IsUnsettled,
            IsWaiting = isWaiting,
            GoToText = part.FixText(_localizer),
            LabelText = part.IsUnreadable ? _localizer.Get("overview.unread") : state,
            ErrorText = part.IsUnreadable ? _localizer.Format("overview.repoError", part.Key, state, part.Path) : null,
            ToolTipText = part.IsUnreadable ? part.Path : details.Length > 0 ? switchText + Environment.NewLine + details : switchText,
        };
    }

    private string CountsText(GroupRepository part)
    {
        var count = part.State!.Workspaces.Count;
        var workspaces = count > 0 ? _localizer.Format("start.workshops", count) : _localizer.Get("start.noWorkshops");
        return !_issueResults.TryGetValue(part.Path, out var issues) ? workspaces
            : workspaces + " · " + (issues.Value is { } list ? _localizer.Format("overview.issueCount", list.Issues.Count) : _localizer.Get("overview.issuesBad"));
    }

    // A repository that is still read comes before one that cannot be read: its numbers are about to change.
    private string? NoteOf(List<GroupRepository> parts, Func<GroupRepository, bool> isReading, Func<GroupRepository, bool> isWithout) =>
        LoadingOf(parts, isReading, isWithout) is not null ? null
        : parts.Any(isReading) ? _localizer.Format("overview.late", Names(parts.Where(isReading)))
        : parts.Any(isWithout) ? _localizer.Format("overview.without", Names(parts.Where(isWithout)))
        : null;

    private string? LoadingOf(List<GroupRepository> parts, Func<GroupRepository, bool> isReading, Func<GroupRepository, bool> isWithout)
    {
        var reading = parts.Count(isReading);
        return reading > 0 && parts.All(p => isReading(p) || isWithout(p)) ? _localizer.Format("overview.loading", reading) : null;
    }

    private string? MoreText(int count, int shown, bool showsAll) =>
        count <= shown ? null
        : showsAll ? _localizer.Format("overview.less", shown)
        : _localizer.Format("overview.more", count - shown);

    private string RefreshTextOf(HubState state, List<GroupRepository> parts) =>
        _isRefreshing || _issuesBeingRead.Count > 0 || state.Refreshing || parts.Any(p => p.IsReading)
            ? _localizer.Get("workspaces.refreshing")
            : GroupRepository.RefreshText(parts, _localizer, _time);

    private void BuildAgentsRead(RepositoryGroup group, List<GroupRepository> parts)
    {
        var others = parts.Where(p => p is { IsCurrent: false, IsMissing: false }).ToList();
        var bases = others.Select(p => _baseBranches.GetValueOrDefault(p.Path, DefaultBase)).ToList();
        AgentsReadText = !group.AgentsRead ? _localizer.Get("agentsRead.off")
            : others.Count == 0 ? _localizer.Get("agentsRead.none")
            : bases.Distinct(StringComparer.Ordinal).Count() == 1 ? _localizer.Format("agentsRead.same", Names(others), bases[0])
            : _localizer.Format("agentsRead.mixed", Join(others.Select((p, i) => _localizer.Format("agentsRead.branch", p.Key, bases[i]))));
        AgentsReadTip = group.AgentsRead && parts.FirstOrDefault(p => p.IsCurrent) is { } current
            ? _localizer.Format("agentsRead.tip", current.Key)
            : null;
    }

    private RelayCommand Open(OverviewTarget target) => new(() => OpenRequested?.Invoke(this, target));

    private string Names(IEnumerable<GroupRepository> parts) => Join(parts.Select(p => p.Key));

    private string Join(IEnumerable<string> names) => string.Join(_localizer.Get("inbox.verify.separator"), names);

    private string Ago(DateTimeOffset? at) => at is { } time ? WorkspacesViewModel.Ago(_localizer, _time, time) : string.Empty;
}
