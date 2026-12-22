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
/// 總覽: what waits, the workspaces and the issues of every repository of the open group (overview-page decision). It
/// handles nothing itself: a click raises <see cref="OpenRequested"/>, except 開啟 PR, which opens the web page.
/// </summary>
/// <remarks>
/// Every hub change that is not a conversation's own derives the rows again, so relative times stay current as on the
/// other pages. The rows are records told apart by <see cref="IOverviewRow.AutomationId"/>; the View keeps the focus and
/// the scroll position by it.
/// </remarks>
public sealed partial class OverviewViewModel : ObservableObject
{
    /// <summary>How many workspaces show before "show more".</summary>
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
    private readonly ILinkOpener? _links;
    private readonly IWorkspaceCloser? _closer;
    private readonly IAgentSessions? _sessions;

    // What the last read of the issues gave, by repository; one without an entry was not read yet.
    private readonly Dictionary<string, CliResult<IssueList>> _issueResults = new(RepositoryPaths.Comparer);
    private readonly HashSet<string> _issuesBeingRead = new(RepositoryPaths.Comparer);

    // The base branches the copies for the agents follow, by repository; read when the page shows, not on every change.
    private readonly Dictionary<string, string> _baseBranches = new(RepositoryPaths.Comparer);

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
        IAgentSessions? sessions = null)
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
        _links = links;
        _closer = closer;
        _sessions = sessions;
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

    /// <summary>The group's settings were asked for (the link, or the card of a folder that is gone).</summary>
    public event EventHandler? EditRequested;

    /// <summary>重新整理 was pressed: the window lists the current repository again, which the group does not follow.</summary>
    public event EventHandler? RefreshRequested;

    public string Title => _localizer.Get("nav.overview");

    public string RefreshLabel => _localizer.Get("workspaces.refresh");

    public string EditLabel => _localizer.Get("overview.edit");

    public string CurrentText => _localizer.Get("overview.current");

    public string WaitingTitle => _localizer.Get("overview.waiting");

    public string WorkspacesTitle => _localizer.Get("nav.workspaces");

    public string IssuesTitle => _localizer.Get("nav.issues");

    /// <summary>「X」的 N 個 repo 裡要你處理的事、工作區和 issue。</summary>
    [ObservableProperty]
    private string _lead = string.Empty;

    /// <summary>剛剛更新, N 分鐘前更新, or 正在更新… while a read runs.</summary>
    [ObservableProperty]
    private string _refreshText = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<OverviewRepository> _repositories = [];

    [ObservableProperty]
    private IReadOnlyList<OverviewWaiting> _waiting = [];

    /// <summary>The sum of the inbox counts.</summary>
    [ObservableProperty]
    private int _waitingCount;

    /// <summary>"N 件等你" (OverviewWaitingCount); null when nothing waits.</summary>
    [ObservableProperty]
    private string? _waitingText;

    /// <summary>"✓ 沒有事等你。…" (OverviewNothingWaiting); null while something waits or is still read.</summary>
    [ObservableProperty]
    private string? _nothingWaitingText;

    /// <summary>"不含讀不到的 X" or "還在讀 X…"; null when every repository was read.</summary>
    [ObservableProperty]
    private string? _note;

    /// <summary>"正在讀取 N 個 repo…" until the first repository was read; null afterwards.</summary>
    [ObservableProperty]
    private string? _loadingText;

    /// <summary>The same for 等你處理, which also needs what each workspace says: a list alone would read as "nothing waits".</summary>
    [ObservableProperty]
    private string? _waitingLoadingText;

    /// <summary>沒有要你處理的事 when no repository has anything; null otherwise.</summary>
    [ObservableProperty]
    private string? _waitingEmptyText;

    /// <summary>The first <see cref="WorkspacesShown"/>, or all after <see cref="ShowAllWorkspacesCommand"/>.</summary>
    [ObservableProperty]
    private IReadOnlyList<OverviewWorkspace> _workspaces = [];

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
        try
        {
            RefreshRequested?.Invoke(this, EventArgs.Empty);
            ReadBaseBranches();
            await Task.WhenAll(_groups.RefreshAsync(), ReadIssuesAsync()).ConfigureAwait(true);
        }
        finally
        {
            _isRefreshing = false;
            Build(_hub.State);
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

    /// <summary>OverviewClose-…: the row asks for the confirmation.</summary>
    [RelayCommand]
    private void Close(OverviewWorkspace row) => throw new NotImplementedException();

    /// <summary>OverviewCloseCancel-….</summary>
    [RelayCommand]
    private void CancelClose(OverviewWorkspace row) => throw new NotImplementedException();

    /// <summary>OverviewCloseConfirm-…: closes the workspace in the row's repository; the app stays where it is.</summary>
    [RelayCommand]
    private Task ConfirmCloseAsync(OverviewWorkspace row) => throw new NotImplementedException(_closer?.ToString());

    /// <summary>OverviewRestart-…: starts the row's failed agent again.</summary>
    [RelayCommand]
    private Task RestartAsync(OverviewWorkspace row) => throw new NotImplementedException(_sessions?.ToString());

    /// <summary>OverviewDismiss-…: the row's failure needs nothing.</summary>
    [RelayCommand]
    private void Dismiss(OverviewWorkspace row) => throw new NotImplementedException();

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
        _issueRead++;
        _issueResults.Clear();
        _issuesBeingRead.Clear();
        _isShown = false;
        _showsAllWorkspaces = false;
        _showsAllIssues = false;
    }

    private Task ReadIssuesAsync()
    {
        _issueRead++;
        _issuesBeingRead.Clear();

        // The card of a repository without sforge says so; its tracker is not known, so there is nothing to read.
        var reads = (_groups.Current?.Folders ?? []).Where(IsSetUp).ToList().ConvertAll(ReadIssuesAsync);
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

    private bool IsSetUp(string repository) => _files.FileExists(Path.Combine(repository, ".sforge.json"));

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

        var parts = Parts(state, group);
        Lead = _localizer.Format("overview.lead", parts.Count, group.Name);
        BuildWaiting(state, group, parts);
        BuildWorkspaces(parts);
        BuildIssues(parts);
        Repositories = [.. parts.Select(Card)];
        Note = NoteOf(parts, p => p.IsReading, p => p.IsUnreadable);
        LoadingText = LoadingOf(parts, p => p.IsReading, p => p.IsUnreadable);
        var unsettled = parts.Count(p => p.IsReading || p.IsUnsettled);
        WaitingLoadingText = LoadingText
            ?? (Waiting.Count == 0 && unsettled > 0 ? _localizer.Format("overview.loading", unsettled) : null);
        WaitingEmptyText = WaitingLoadingText is null && Waiting.Count == 0 ? _localizer.Get("inbox.empty") : null;
        WorkspacesEmptyText = LoadingText is null && WorkspaceCount == 0 ? _localizer.Get("overview.workspacesEmpty") : null;
        RefreshText = RefreshTextOf(state, parts);
        BuildAgentsRead(group, parts);
    }

    private void Clear()
    {
        Repositories = [];
        Waiting = [];
        WaitingCount = 0;
        Workspaces = [];
        WorkspaceCount = 0;
        Issues = [];
        IssueCount = 0;
        WaitingLoadingText = null;
        (Note, LoadingText, WaitingEmptyText, WorkspacesEmptyText, MoreWorkspacesText) = (null, null, null, null, null);
        (IssuesNote, IssuesLoadingText, IssuesEmptyText, MoreIssuesText, IssuesError) = (null, null, null, null, null);
        (Lead, RefreshText, AgentsReadText, AgentsReadTip) = (string.Empty, string.Empty, string.Empty, null);
    }

    private List<Part> Parts(HubState state, RepositoryGroup group)
    {
        var keys = RepositoryNames.Keys(group.Folders);
        return [.. group.Folders.Select((folder, i) =>
        {
            var slice = state.In(folder);
            var inbox = slice is null ? null : InboxBuilder.Build(slice);

            // A list that fails later keeps the rows it had; only what makes every later read fail too takes them away.
            var isMissing = slice?.Error is not null && !_files.DirectoryExists(folder);

            // Without sforge, sforge list does not fail: it is empty, which would read as "nothing to do".
            var isSetUp = IsSetUp(folder);
            return new Part(
                keys[i],
                folder,
                i,
                slice,
                IsCurrent: RepositoryPaths.Same(folder, state.RepositoryPath),
                IsReading: slice is null or { Loaded: false, Error: null },
                IsUnreadable: isMissing || slice is { Loaded: true } && !isSetUp || slice is { Loaded: false, Error: not null },
                isMissing,
                isSetUp,
                inbox?.Count ?? 0,
                inbox?.ByWorkspace,
                IsUnsettled: slice is { Loaded: true } && !isMissing && isSetUp && inbox is { IsReady: false, Count: 0 });
        })];
    }

    private void BuildWaiting(HubState state, RepositoryGroup group, List<Part> parts)
    {
        var inbox = GroupInbox.Build(state, group.Folders);
        WaitingCount = inbox.Count;
        var rows = new List<OverviewWaiting>();
        foreach (var item in inbox.Items)
        {
            if (parts.FirstOrDefault(p => RepositoryPaths.Same(p.Path, item.Repository)) is not { State: { } slice } part)
            {
                continue;
            }

            rows.Add(WaitingRow(part, slice, item));
        }

        Waiting = Named(rows, (row, id) => row with { AutomationId = id });
    }

    // Several prompts of one workspace, or a workspace that is listed twice: each row still needs a name of its own,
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

    private OverviewWaiting WaitingRow(Part part, HubState state, GroupInboxItem item)
    {
        var (detail, isError, at) = Describe(item.Item);
        var session = item.Item.WorkspaceId is null ? SessionOf(state, item.Item) : null;
        var workspace = state.Workspaces.FirstOrDefault(w => w.Id == item.Item.WorkspaceId);
        var section = item.Section.ToString().ToLowerInvariant();
        var card = item.Item is PermissionItem { Permission.Ask.Questions: { } questions } ? PrCard.Read(questions) : null;
        return new OverviewWaiting(
            part.Key,
            item.Section,
            $"OverviewWaiting-{part.Key}-{section}-{item.Item.WorkspaceId ?? session?.SessionId.ToString("D")}",
            workspace?.Title ?? (session is not null ? ChatsViewModel.TitleOf(state, session) : item.Item.WorkspaceId ?? string.Empty),
            _localizer.Get("inbox.section." + section),
            detail,
            isError,
            Ago(at ?? (workspace is null ? null : WorkspaceStatus.Of(state, workspace).At)),
            Open(new InboxTarget(part.Path, item.Section, item.Item.WorkspaceId, session?.SessionId)))
        {
            OpenPrText = QuestionItemViewModel.OpenPrTextOf(card, _localizer),
            OpenPrCommand = card?.Url is { } url ? new RelayCommand(() => _links?.Open(url)) : null,
        };
    }

    // The one line of a row: what the inbox item says first.
    private (string Detail, bool IsError, DateTimeOffset? At) Describe(InboxItem item) => item switch
    {
        PermissionItem { Permission: { Ask.Questions: { } questions } asked } => (_localizer.Format("ask.title", questions.Count), false, asked.At),
        PermissionItem permission => (
            _localizer.Format("overview.permission", FirstLine(ConversationText.Permission(permission.Permission.Ask, _localizer).CommandText)),
            false,
            permission.Permission.At),
        FailedSessionItem failed => (_localizer.Format("overview.runFailed", failed.Session.ExitCode ?? 0), true, failed.Session.At),
        TerminalWaitItem terminal => (_localizer.Get("inbox.terminal.title"), false, terminal.At),
        ReviewStopItem stop => (ReviewStopTexts.Sentence(_localizer, stop.Stop, stop.LowConfidenceCount), false, ReviewStopTexts.RequestedAt(stop.Stop)),
        DecisionGroupItem group => (_localizer.Format("inbox.decide.count", group.Cards.Count), false, group.Workspace.ActivityUpdatedAt),
        VerifyItem verify => (_localizer.Format("overview.verify", verify.ManualCaseIds.Count), false, verify.Workspace.ActivityUpdatedAt),
        CloseItem close => (
            _localizer.Format("overview.merged", close.BaseBranch ?? _localizer.Get("inbox.close.baseUnknown")),
            false,
            close.Workspace.ActivityUpdatedAt),
        _ => throw new ArgumentException($"The overview does not know the item {item.GetType().Name}.", nameof(item)),
    };

    private static AgentSessionInfo? SessionOf(HubState state, InboxItem item) => item switch
    {
        PermissionItem permission => state.Sessions.FirstOrDefault(s => s.SessionId == permission.Permission.Ask.SessionId),
        FailedSessionItem failed => failed.Session,
        _ => null,
    };

    private void BuildWorkspaces(List<Part> parts)
    {
        var all = Named(parts
            .Where(p => p is { State: not null, IsUnreadable: false })
            .SelectMany(p => p.State!.Workspaces.Select(w => (Part: p, Workspace: w, Attention: WorkspaceAttention.Of(p.State, w, p.State.Details.GetValueOrDefault(w.Id)))))
            .Select(x => (x.Part, x.Workspace, x.Attention, At: x.Attention.Status.At ?? x.Workspace.ActivityUpdatedAt))
            .OrderBy(x => Rank(x.Attention.Activity))
            .ThenByDescending(x => x.At ?? DateTimeOffset.MinValue)
            .Select(x => WorkspaceRow(x.Part, x.Workspace, x.Attention, x.At)),
            (row, id) => row with { AutomationId = id });
        WorkspaceCount = all.Count;
        Workspaces = _showsAllWorkspaces ? all : [.. all.Take(WorkspacesShown)];
        MoreWorkspacesText = MoreText(all.Count, WorkspacesShown, _showsAllWorkspaces);
    }

    private static int Rank(SessionActivity activity) => activity switch
    {
        SessionActivity.Working => 0,
        SessionActivity.Waiting => 1,
        SessionActivity.Failed => 2,
        _ => 3,
    };

    private OverviewWorkspace WorkspaceRow(Part part, WorkspaceInfo workspace, WorkspaceAttention attention, DateTimeOffset? at)
    {
        var key = WorkspacesViewModel.StateKey(attention.Activity);
        var state = _localizer.Get("workspaces.state." + key);
        return new OverviewWorkspace(
            part.Key,
            workspace.Id,
            $"OverviewWorkspace-{part.Key}-{workspace.Id}",
            workspace.Title,
            WorkspacesViewModel.PhaseText(workspace.Phase),
            attention.Activity,
            ReasonOf(attention, part.ByWorkspace?.GetValueOrDefault(workspace.Id)) is { } reason ? state + " · " + reason : state,
            Ago(at),
            Open(new WorkspaceTarget(part.Path, workspace.Id)))
        {
            StateKey = key,
            Segments = WorkspacesViewModel.Segments(workspace.Phase),
        };
    }

    // What a workspace waits for, as the badge of the workspace list says it (stop-reason-place, overview-other-reasons);
    // null when no badge does.
    private string? ReasonOf(WorkspaceAttention attention, WorkspaceInboxCounts? counts) => attention.Rule switch
    {
        AttentionRule.Prompt => Count("workspaces.badge.permission", counts?.Permissions),
        AttentionRule.MockupStop => ReviewStopTexts.Badge(_localizer, attention.MockupStop!, attention.LowConfidence),
        AttentionRule.SpecStop => ReviewStopTexts.Badge(_localizer, attention.SpecStop!, attention.LowConfidence),
        AttentionRule.Open => Count("workspaces.badge.decide", counts?.Decisions),
        AttentionRule.ManualCases => Count("workspaces.badge.verify", counts?.ManualCases),
        _ => null,
    };

    private string? Count(string key, int? count) => count > 0 ? _localizer.Format(key, count) : null;

    private void BuildIssues(List<Part> parts)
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

        bool IsReading(Part part) => !part.IsUnreadable && !_issueResults.ContainsKey(part.Path);
        bool IsFailed(Part part) => !part.IsUnreadable && _issueResults.TryGetValue(part.Path, out var result) && result.Value is null;
        bool IsWithout(Part part) => part.IsUnreadable || IsFailed(part);
        var errors = parts.Where(IsFailed).Select(p => _localizer.Format("overview.issuesFailed", p.Key, _issueResults[p.Path].Message)).ToList();
        IssuesError = errors.Count > 0 ? string.Join(Environment.NewLine, errors) : null;
        IssuesNote = NoteOf(parts, IsReading, IsWithout);
        IssuesLoadingText = LoadingOf(parts, IsReading, IsWithout);
        IssuesEmptyText = IssuesLoadingText is null && all.Count == 0 ? _localizer.Get("overview.issuesEmpty") : null;
    }

    private OverviewRepository Card(Part part)
    {
        var isWaiting = part is { IsReading: false, IsUnreadable: false, Count: > 0 };
        var switchText = part.Place < 9
            ? _localizer.Format("overview.switchKey", part.Key, "Ctrl+" + (part.Place + 1))
            : _localizer.Format("overview.switch", part.Key);
        return new OverviewRepository(
            part.Key,
            part.Path,
            part.IsCurrent,
            part.IsUnreadable,
            part.IsMissing,
            part.Count,
            part.IsUnreadable ? UnreadableText(part)
                : part.IsReading || part.IsUnsettled ? _localizer.Get("overview.reading")
                : isWaiting ? _localizer.Format("overview.waits", part.Count)
                : _localizer.Get("overview.noWaits"),
            part.IsReading || part.IsUnreadable ? string.Empty : CountsText(part),
            part.IsMissing ? new RelayCommand(Edit) : Open(new RepositoryTarget(part.Path)))
        {
            IsReading = part.IsReading || part.IsUnsettled,
            IsWaiting = isWaiting,
            GoToText = !part.IsUnreadable ? null : _localizer.Get(part.IsMissing ? "overview.toEdit" : "overview.toCheck"),
            ToolTipText = part.IsUnreadable ? part.Path : switchText,
        };
    }

    private string UnreadableText(Part part) =>
        part.IsMissing ? _localizer.Get("overview.missing")
        : !part.IsSetUp ? _localizer.Get("overview.notSetUp")
        : _localizer.Format("overview.failed", part.State?.Error ?? string.Empty);

    private string CountsText(Part part)
    {
        var count = part.State!.Workspaces.Count;
        var workspaces = count > 0 ? _localizer.Format("start.workshops", count) : _localizer.Get("start.noWorkshops");
        return !_issueResults.TryGetValue(part.Path, out var issues) ? workspaces
            : workspaces + " · " + (issues.Value is { } list ? _localizer.Format("overview.issueCount", list.Issues.Count) : _localizer.Get("overview.issuesBad"));
    }

    // A repository that is still read comes before one that cannot be read: its numbers are about to change.
    private string? NoteOf(List<Part> parts, Func<Part, bool> isReading, Func<Part, bool> isWithout) =>
        LoadingOf(parts, isReading, isWithout) is not null ? null
        : parts.Any(isReading) ? _localizer.Format("overview.late", Names(parts.Where(isReading)))
        : parts.Any(isWithout) ? _localizer.Format("overview.without", Names(parts.Where(isWithout)))
        : null;

    private string? LoadingOf(List<Part> parts, Func<Part, bool> isReading, Func<Part, bool> isWithout)
    {
        var reading = parts.Count(isReading);
        return reading > 0 && parts.All(p => isReading(p) || isWithout(p)) ? _localizer.Format("overview.loading", reading) : null;
    }

    private string? MoreText(int count, int shown, bool showsAll) =>
        count <= shown ? null
        : showsAll ? _localizer.Format("overview.less", shown)
        : _localizer.Format("overview.more", count - shown);

    // The oldest read counts: the page is no newer than that. A read that failed after a good one says so.
    private string RefreshTextOf(HubState state, List<Part> parts)
    {
        if (_isRefreshing || _issuesBeingRead.Count > 0 || state.Refreshing || parts.Any(p => p.IsReading))
        {
            return _localizer.Get("workspaces.refreshing");
        }

        var readable = parts.Where(p => p is { IsUnreadable: false, State: not null }).Select(p => p.State!).ToList();
        return readable.Min(s => s.RefreshedAt) is { } at
            ? _localizer.Format(readable.Any(s => s.Error is not null) ? "issues.refreshFailed" : "workspaces.refreshed", Ago(at))
            : string.Empty;
    }

    private void BuildAgentsRead(RepositoryGroup group, List<Part> parts)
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

    private string Names(IEnumerable<Part> parts) => Join(parts.Select(p => p.Key));

    private string Join(IEnumerable<string> names) => string.Join(_localizer.Get("inbox.verify.separator"), names);

    private string Ago(DateTimeOffset? at) => at is { } time ? WorkspacesViewModel.Ago(_localizer, _time, time) : string.Empty;

    private static string FirstLine(string? text) => text?.Split('\n', 2)[0].TrimEnd() ?? string.Empty;

    // One repository of the group as this build of the page sees it; State is null while the hub does not hold it.
    private sealed record Part(
        string Key,
        string Path,
        int Place,
        HubState? State,
        bool IsCurrent,
        bool IsReading,
        bool IsUnreadable,
        bool IsMissing,
        bool IsSetUp,
        int Count,

        // What the badges of the workspace list count.
        IReadOnlyDictionary<string, WorkspaceInboxCounts>? ByWorkspace,

        // Listed, but the workspaces are still being read and nothing has shown up that waits.
        bool IsUnsettled);
}
