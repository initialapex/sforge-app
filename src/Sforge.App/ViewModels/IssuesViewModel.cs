using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Issues;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The Issues page: the tracker's open issues, read live (refresh-trigger), filtered on the page (list-filters), the
/// selected issue's body (issue-detail), the new-issue form (create-issue), and a task started from an issue
/// (start-from-issue, issue-session-link). It shows the issues of the repository, or in a group those of all its
/// repositories as one list (overview-issues), which stays as it is when another one of them becomes the current one.
/// </summary>
public partial class IssuesViewModel : ObservableObject
{
    // The CLI lists at most this many issues (its default --limit): a list of exactly this many may have left some out.
    private const int ListLimit = 100;

    // The page state the computed properties read; every change raises them together.
    private static readonly string[] PageProperties =
    [
        nameof(Lead), nameof(IsCountShown), nameof(CountText), nameof(RefreshText), nameof(IsListFaded), nameof(IsLoading),
        nameof(IsEmpty), nameof(ErrorText), nameof(IsTooOld), nameof(IsListShown), nameof(IsLimitNoteShown),
        nameof(LimitNoteText), nameof(EmptyText), nameof(IsNoMatch), nameof(NoMatchText), nameof(LabelFilter), nameof(LabelFilterText),
    ];

    private readonly ForgeHub _hub;
    private readonly IIssueSource _source;
    private readonly IssueSettings? _settings;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;
    private readonly ILinkOpener? _links;
    private readonly IConversations? _conversations;
    private readonly IAgentSessions? _sessions;
    private readonly IClaudeAvailability? _claude;
    private readonly INotificationService? _notifications;
    private readonly IOpenGroup? _openGroup;
    private readonly IGroupIssues? _groupIssues;
    private readonly IFileSystem? _files;

    // The repositories whose issues show: those of the open group, or the one that is open. Another group or repository
    // starts the page over (_scope), and what was on its way for the one before is dropped.
    private List<RepositoryIssues> _parts = [];
    private string? _groupId;
    private int _scope;
    private bool _shown;

    // Every row of the repositories in view, the latest change first; Rows holds the ones the search and the label leave.
    private List<IssueRowViewModel> _all = [];
    private string? _filterPath;
    private string? _labelFilter;
    private bool _rebuilding;

    // The selected issue whose body shows, and the read of it that counts.
    private (RepositoryIssues Home, int Number)? _detail;
    private int _detailReads;

    // Where the new issue goes, and whether the page itself changes a choice.
    private string? _newIssuePath;
    private bool _isChoosing;

    // The tasks this page started: the issues whose start runs, and the chats they got (issue-session-link reads the
    // rest from each chat's first message). Two repositories may both have an issue of that number.
    private readonly List<(string? Repository, int Number)> _starting = [];
    private readonly Dictionary<Guid, (string? Repository, int Number)> _startedChats = [];

    // True while the saved 只看指派給我 is put back: that is no change of the developer's.
    private bool _loadingSettings;

    /// <param name="source">The issues of the repository that is open on its own.</param>
    /// <param name="settings">Keeps 只看指派給我 per repository (mine-only-store); null keeps nothing.</param>
    /// <param name="conversations">Starts a task's chat; null leaves 開工作 without effect.</param>
    /// <param name="sessions">Restarts a chat whose claude did not start (再試一次).</param>
    /// <param name="claude">Whether Claude Code was found; null counts as found.</param>
    /// <param name="notifications">The Snackbar for 已建立 #N.</param>
    /// <param name="groups">The open group; <paramref name="groupIssues"/> has the issues of its repositories, and <paramref name="files"/> says whether their folders are there.</param>
    public IssuesViewModel(
        ForgeHub hub,
        IIssueSource source,
        IssueSettings? settings,
        Localizer localizer,
        TimeProvider time,
        ILinkOpener? links,
        IConversations? conversations,
        IAgentSessions? sessions,
        IClaudeAvailability? claude,
        INotificationService? notifications,
        IOpenGroup? groups = null,
        IGroupIssues? groupIssues = null,
        IFileSystem? files = null)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(time);
        if (groups is not null)
        {
            ArgumentNullException.ThrowIfNull(groupIssues);
            ArgumentNullException.ThrowIfNull(files);
        }

        _hub = hub;
        _source = source;
        _settings = settings;
        _localizer = localizer;
        _time = time;
        _links = links;
        _conversations = conversations;
        _sessions = sessions;
        _claude = claude;
        _notifications = notifications;
        _openGroup = groups;
        _groupIssues = groupIssues;
        _files = files;

        Title = localizer.Get("issues.title");
        LoadingText = localizer.Get("issues.loading");
        TooOldText = localizer.Get("issues.tooOld");
        DetailNoneText = localizer.Get("issues.detail.none");
        StartOver(hub.State);

        // A chat's state reaches the rows at once (row-link-timing): its sending, its turns, its end and its link.
        // The many other inputs of a conversation change nothing here.
        hub.Changed += (_, e) =>
        {
            if (IsElsewhere(e.State))
            {
                StartOver(e.State);
            }

            if (e.IsConversationOnly && e.Input is not MessageSent)
            {
                return;
            }

            UpdateRowStates(e.State);
            OnPropertyChanged(nameof(RefreshText));
            if (IsNewIssueOpen)
            {
                ShowNewIssueRepositories(e.State);
            }

            // An issue's chat that linked to its workspace: the list reads again to show the workshop (row-link-timing).
            if (_shown && e.Changes.OfType<ChatLinked>().ToList() is { Count: > 0 } linked)
            {
                foreach (var part in _parts.FindAll(p => StateOf(p, e.State) is { } state
                    && linked.Exists(c => state.ShownSessions.Any(s => s.SessionId == c.SessionId) && IssueOfChat(p, state, c.SessionId) is not null)))
                {
                    _ = ReadAsync(part);
                }
            }
        };
        if (groups is not null)
        {
            groups.Changed += (_, _) => FollowGroup();
        }

        if (claude is not null)
        {
            claude.Changed += (_, _) =>
            {
                OnPropertyChanged(nameof(IsStartAvailable));
                OnPropertyChanged(nameof(StartUnavailableText));
                UpdateRowStates(_hub.State);
                CreateIssueAndStartCommand.NotifyCanExecuteChanged();
            };
        }
    }

    /// <summary>The page was shown (NavIssues): reads the list again, keeping the old one meanwhile.</summary>
    public Task ShowAsync()
    {
        _shown = true;
        return ReadAsync();
    }

    /// <summary>IssuesPageTitle.</summary>
    public string Title { get; }

    /// <summary>Something of an issue to open: its workspace, or its chat, also that of a task that just started (issue-start).</summary>
    public event EventHandler<OpenTarget>? OpenRequested;

    private bool IsGroup => _groupId is not null;

    // The repositories that the filter leaves.
    private List<RepositoryIssues> InView => _filterPath is null ? _parts : _parts.FindAll(p => RepositoryPaths.Same(p.Path, _filterPath));

    private List<RepositoryIssues> Listed => InView.FindAll(p => p.IsListed);

    /// <summary>IssuesLead: names the tracker's platform once a list was read.</summary>
    public string Lead => IsGroup ? _localizer.Get("issues.leadGroup")
        : _parts[0].Platform is { Length: > 0 } platform
        ? _localizer.Format("issues.lead", PlatformName(platform))
        : _localizer.Get("issues.leadNoPlatform");

    /// <summary>False before the first list and while the CLI is too old.</summary>
    public bool IsCountShown => IsListShown;

    /// <summary>IssuesCount: the number of issues, "shown / all" while a search or a label filters them.</summary>
    public string CountText => IsFiltering
        ? _localizer.Format("issues.countFiltered", Rows.Count, _all.Count)
        : _all.Count.ToString(CultureInfo.InvariantCulture);

    /// <summary>IssuesRefreshText: 剛剛更新, N 分鐘前更新, or 正在更新… while a read runs.</summary>
    /// <remarks>The oldest read counts: the list is no newer than that.</remarks>
    public string RefreshText =>
        _parts.Exists(p => p.IsReading) ? _localizer.Get("workspaces.refreshing")
        : _parts.Min(p => p.ReadAt) is not { } at ? string.Empty
        : _parts.Exists(p => p is { ReadAt: not null, Error: not null }) ? _localizer.Format("issues.refreshFailed", Ago(at))
        : _localizer.Format("workspaces.refreshed", Ago(at));

    /// <summary>The old rows fade while a read runs and after a read failed.</summary>
    public bool IsListFaded => Listed is { Count: > 0 } listed && listed.TrueForAll(p => p.IsReading || p.Error is not null);

    /// <summary>IssuesRefresh (F5).</summary>
    [RelayCommand]
    private Task RefreshAsync() => ReadAsync();

    /// <summary>The label of IssuesRefresh.</summary>
    public string RefreshLabel => _localizer.Get("workspaces.refresh");

    /// <summary>IssuesLoading: true until the first read ended; in a group until one has an issue to show, or all ended.</summary>
    public bool IsLoading => InView.Exists(p => !p.HasRead) && Listed.TrueForAll(p => p.List!.Count == 0);

    public string LoadingText { get; }

    /// <summary>IssuesEmpty: the last read had no open issue.</summary>
    public bool IsEmpty => IsListShown && _all.Count == 0;

    public string EmptyText => _localizer.Get(InView.Count == 1 ? "issues.empty" : Listed.Count == InView.Count ? "issues.emptyGroup" : "issues.emptyOthers");

    /// <summary>IssuesError: "無法讀取 issue：&lt;CLI message&gt;" after a failed read; null otherwise.</summary>
    public string? ErrorText => !IsGroup && _parts[0] is { IsTooOld: false, Error: { } error } ? _localizer.Format("issues.error", error) : null;

    /// <summary>IssuesError-&lt;repo&gt;: a line for each repository of the group that could not be read; the others show below.</summary>
    [ObservableProperty]
    private IReadOnlyList<IssuesErrorLine> _errorLines = [];

    /// <summary>IssuesTooOld: the exe has no issue command; the page shows only <see cref="TooOldText"/> and 重新整理.</summary>
    public bool IsTooOld => _parts.Count > 0 && _parts.TrueForAll(p => p.IsTooOld);

    public string TooOldText { get; }

    /// <summary>The list, the search, the filters and 新增 issue show (not while the CLI is too old, not before a list).</summary>
    public bool IsListShown => Listed.Count > 0 && !IsLoading;

    /// <summary>IssuesLimitNote: the read returned exactly the CLI's limit (100).</summary>
    public bool IsLimitNoteShown => IsListShown && Listed.Exists(p => p.List!.Count == ListLimit);

    public string LimitNoteText => _localizer.Format(IsGroup ? "issues.limitGroup" : "issues.limit", ListLimit);

    /// <summary>IssuesSearch: filters title, number (58 or #58) and labels of the read list, without a new read.</summary>
    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>The hint and name of IssuesSearch.</summary>
    public string SearchPlaceholder => _localizer.Get("issues.search.placeholder");

    /// <summary>The tooltip of IssuesSearchClear and the text of IssuesNoMatchClear.</summary>
    public string ClearSearchText => _localizer.Get("finished.search.clear");

    /// <summary>IssuesSearchClear and IssuesNoMatchClear.</summary>
    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    /// <summary>IssuesNoMatch: a search or label left no row of a non-empty list.</summary>
    public bool IsNoMatch => IsListShown && _all.Count > 0 && Rows.Count == 0;

    public string? NoMatchText => IsNoMatch ? _localizer.Format("issues.noMatch", Search.Length > 0 ? Search : _labelFilter ?? string.Empty) : null;

    /// <summary>IssuesMineOnly: reads again with <c>--assignee @me</c>; remembered per repository, in a group for each of them.</summary>
    [ObservableProperty]
    private bool _mineOnly;

    /// <summary>The text of IssuesMineOnly.</summary>
    public string MineOnlyText => _localizer.Get("issues.mineOnly");

    /// <summary>所有 repo and the group's repositories (IssuesRepoFilterComboBox); empty without a group.</summary>
    [ObservableProperty]
    private IReadOnlyList<RepositoryChoice> _repositoryFilters = [];

    /// <summary>The repository whose issues show; the first choice shows those of all.</summary>
    [ObservableProperty]
    private RepositoryChoice? _repositoryFilter;

    /// <summary>What a screen reader calls IssuesRepoFilterComboBox.</summary>
    public string RepositoryFilterLabel => _localizer.Get("issues.repository.filter");

    /// <summary>The label the rows are filtered by; null for none.</summary>
    public string? LabelFilter => _labelFilter;

    /// <summary>IssuesLabelFilter: "標籤：bug" while a label filters; null otherwise.</summary>
    public string? LabelFilterText => _labelFilter is { } label ? _localizer.Format("issues.labelFilter", label) : null;

    /// <summary>The tooltip of IssuesLabelFilterClear.</summary>
    public string ClearLabelFilterText => _localizer.Get("issues.labelFilter.clear");

    /// <summary>IssueLabel-&lt;n&gt;-&lt;label&gt; and IssueDetailLabel-&lt;label&gt;: filters by the label, or clears it when it already does.</summary>
    [RelayCommand]
    private void FilterByLabel(string label)
    {
        _labelFilter = string.Equals(_labelFilter, label, StringComparison.OrdinalIgnoreCase) ? null : label;
        ShowRows();
    }

    /// <summary>IssuesLabelFilterClear.</summary>
    [RelayCommand]
    private void ClearLabelFilter()
    {
        _labelFilter = null;
        ShowRows();
    }

    /// <summary>The rows the search and the label leave, in the CLI's order; in a group the latest change first.</summary>
    public ObservableCollection<IssueRowViewModel> Rows { get; } = [];

    /// <summary>The selected row; its body shows in IssueDetail.</summary>
    [ObservableProperty]
    private IssueRowViewModel? _selectedRow;

    /// <summary>False when Claude Code was not found: no 開工作 and no 建立並開工作.</summary>
    public bool IsStartAvailable => _claude?.IsAvailable ?? true;

    /// <summary>IssuesStartUnavailableText; null while Claude Code is found.</summary>
    public string? StartUnavailableText => IsStartAvailable ? null : _localizer.Get("issues.startUnavailable");

    /// <summary>The texts of a row's and the detail's buttons.</summary>
    public string WorkspaceLabel => _localizer.Get("issues.toWorkspace");

    public string RetryLabel => _localizer.Get("issues.retry");

    public string ChatLabel => _localizer.Get("issues.chat");

    /// <summary>IssueStart-&lt;n&gt; and IssueDetailStart-&lt;n&gt;: starts the issue's task (start-from-issue).</summary>
    [RelayCommand(CanExecute = nameof(CanStartRow), AllowConcurrentExecutions = true)]
    private Task StartAsync(IssueRowViewModel row) => StartIssueAsync(row.Home, row.Number, row.Title);

    private bool CanStartRow(IssueRowViewModel? row) => row is { CanStart: true } && _conversations is not null;

    /// <summary>IssueRetry-&lt;n&gt; and IssueDetailRetry-&lt;n&gt;: restarts the same chat whose claude did not start.</summary>
    [RelayCommand(CanExecute = nameof(CanRetryRow), AllowConcurrentExecutions = true)]
    private async Task RetryAsync(IssueRowViewModel row)
    {
        if (row.SessionId is not { } session)
        {
            return;
        }

        try
        {
            await _sessions!.RestartAsync(session).ConfigureAwait(true);
        }
        catch (InvalidOperationException)
        {
            // Nothing is left to restart: the row and its chat still say that it did not start.
        }
    }

    private bool CanRetryRow(IssueRowViewModel? row) => row is { IsRetryShown: true, SessionId: not null } && IsStartAvailable && _sessions is not null;

    /// <summary>IssueWorkspace-&lt;n&gt; and IssueDetailWorkspace-&lt;n&gt;: shows the workspace's detail.</summary>
    [RelayCommand]
    private void OpenWorkspace(IssueRowViewModel row)
    {
        if (row.WorkspaceId is { } id)
        {
            OpenRequested?.Invoke(this, new WorkspaceTarget(row.Home.Path ?? string.Empty, id));
        }
    }

    /// <summary>IssueChat-&lt;n&gt; and IssueDetailChat-&lt;n&gt;: shows the issue's chat.</summary>
    [RelayCommand]
    private void ShowChat(IssueRowViewModel row)
    {
        if (row.SessionId is { } session)
        {
            OpenRequested?.Invoke(this, new ChatTarget(row.Home.Path ?? string.Empty, session));
        }
    }

    /// <summary>Enter on the list: the selected row's button (開工作, 再試一次 or 到工作區).</summary>
    [RelayCommand]
    private Task ActAsync(IssueRowViewModel? row)
    {
        if (row is null)
        {
            return Task.CompletedTask;
        }

        if (row.IsWorkspaceShown)
        {
            OpenWorkspace(row);
            return Task.CompletedTask;
        }

        return CanRetryRow(row) ? RetryCommand.ExecuteAsync(row)
            : CanStartRow(row) ? StartCommand.ExecuteAsync(row)
            : Task.CompletedTask;
    }

    /// <summary>The body area: none (IssueDetailNone), loading, error (IssueDetailError), or loaded.</summary>
    [ObservableProperty]
    private string _detailState = "none";

    public string DetailNoneText { get; }

    public string DetailLoadingText => _localizer.Get("issues.detail.loading");

    public string DetailReloadText => _localizer.Get("issues.detail.reload");

    public string OpenInBrowserText => _localizer.Get("issues.openBrowser");

    /// <summary>IssueDetailNumber: "#58 · 未關閉".</summary>
    [ObservableProperty]
    private string? _detailNumberText;

    /// <summary>IssueDetailTitle.</summary>
    [ObservableProperty]
    private string? _detailTitle;

    /// <summary>IssueDetailMeta: author, opening date, update time, assignees.</summary>
    [ObservableProperty]
    private string? _detailMeta;

    /// <summary>IssueDetailLabel-&lt;label&gt;: the selected issue's labels.</summary>
    [ObservableProperty]
    private IReadOnlyList<IssueLabelViewModel> _detailLabels = [];

    /// <summary>IssueDetailBody: the Markdown body, or "這個 issue 沒有內文。".</summary>
    [ObservableProperty]
    private string? _detailBody;

    /// <summary>IssueDetailError: "無法讀取內文：&lt;CLI message&gt;".</summary>
    [ObservableProperty]
    private string? _detailErrorText;

    /// <summary>IssueDetailReload.</summary>
    [RelayCommand]
    private Task ReloadDetailAsync() => SelectedRow is { } row ? ReadDetailAsync(row) : Task.CompletedTask;

    /// <summary>IssueDetailOpenBrowser: the selected issue's url.</summary>
    [RelayCommand]
    private void OpenInBrowser()
    {
        if (SelectedRow is { Url: { Length: > 0 } url })
        {
            _links?.Open(url);
        }
    }

    /// <summary>NewIssuePanel is open.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NewIssueCommand))]
    [NotifyCanExecuteChangedFor(nameof(CreateIssueCommand))]
    [NotifyCanExecuteChangedFor(nameof(CreateIssueAndStartCommand))]
    private bool _isNewIssueOpen;

    /// <summary>IssuesNew: opens the form; disabled while it is open.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenNewIssue))]
    private void NewIssue()
    {
        NewIssueErrorText = null;
        IsDiscardConfirmShown = false;
        _newIssuePath = _hub.State.RepositoryPath;
        ShowNewIssueRepositories(_hub.State);
        IsNewIssueOpen = true;
    }

    private bool CanOpenNewIssue() => !IsNewIssueOpen;

    public string NewIssueText => _localizer.Get("issues.new");

    /// <summary>The group's repositories to create the issue in (NewIssueRepoComboBox); empty without a group.</summary>
    [ObservableProperty]
    private IReadOnlyList<RepositoryChoice> _newIssueRepositories = [];

    /// <summary>Where the issue is created: the repository that was the current one when the form opened, until another one is picked.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateIssueCommand))]
    [NotifyCanExecuteChangedFor(nameof(CreateIssueAndStartCommand))]
    private RepositoryChoice? _newIssueRepository;

    /// <summary>The label of NewIssueRepoComboBox.</summary>
    public string NewIssueRepositoryLabel => _localizer.Get("issues.repository.new");

    /// <summary>NewIssueTitle (required).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateIssueCommand))]
    [NotifyCanExecuteChangedFor(nameof(CreateIssueAndStartCommand))]
    private string _newIssueTitle = string.Empty;

    /// <summary>NewIssueBody (optional, Markdown).</summary>
    [ObservableProperty]
    private string _newIssueBody = string.Empty;

    /// <summary>The labels, hints and buttons of the form.</summary>
    public string FormTitleLabel => _localizer.Get("issues.form.title");

    public string FormTitlePlaceholder => _localizer.Get("issues.form.titlePlaceholder");

    public string FormBodyLabel => _localizer.Get("issues.form.body");

    public string FormBodyPlaceholder => _localizer.Get("issues.form.bodyPlaceholder");

    public string FormHint => _localizer.Get("issues.form.hint");

    public string CreateText => _localizer.Get("issues.form.create");

    public string CreateAndStartText => _localizer.Get("issues.form.createAndStart");

    public string CancelText => _localizer.Get("issues.form.cancel");

    public string DiscardQuestion => _localizer.Get("issues.form.discardConfirm");

    public string DiscardText => _localizer.Get("issues.form.discard");

    public string KeepEditingText => _localizer.Get("issues.form.keepEditing");

    /// <summary>NewIssueCreate (Ctrl+Enter).</summary>
    [RelayCommand(CanExecute = nameof(CanCreateIssue))]
    private Task CreateIssueAsync() => CreateAsync(start: false);

    /// <summary>NewIssueCreateAndStart: creates the issue, then starts its task.</summary>
    [RelayCommand(CanExecute = nameof(CanCreateIssueAndStart))]
    private Task CreateIssueAndStartAsync() => CreateAsync(start: true);

    private bool CanCreateIssue() => IsNewIssueOpen && !IsCreating && NewIssueRepository is not { CanStart: false } && !string.IsNullOrWhiteSpace(NewIssueTitle);

    private bool CanCreateIssueAndStart() => CanCreateIssue() && IsStartAvailable && _conversations is not null;

    /// <summary>NewIssueCancel (Esc): closes an empty form; asks first when something was typed.</summary>
    [RelayCommand(CanExecute = nameof(CanCancelNewIssue))]
    private void CancelNewIssue()
    {
        if (IsDiscardConfirmShown)
        {
            // Esc on the question keeps the text.
            IsDiscardConfirmShown = false;
        }
        else if (string.IsNullOrWhiteSpace(NewIssueTitle) && string.IsNullOrWhiteSpace(NewIssueBody))
        {
            CloseForm();
        }
        else
        {
            IsDiscardConfirmShown = true;
        }
    }

    private bool CanCancelNewIssue() => !IsCreating;

    /// <summary>True while the create runs: the form is locked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFormEditable))]
    [NotifyCanExecuteChangedFor(nameof(CreateIssueCommand))]
    [NotifyCanExecuteChangedFor(nameof(CreateIssueAndStartCommand))]
    [NotifyCanExecuteChangedFor(nameof(CancelNewIssueCommand))]
    private bool _isCreating;

    /// <summary>NewIssueStatus: "正在建立 issue…" while the create runs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFormHintShown))]
    private string? _newIssueStatusText;

    /// <summary>NewIssueError: "無法建立 issue：&lt;CLI message&gt;"; the typed text stays.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFormHintShown))]
    private string? _newIssueErrorText;

    /// <summary>The fields can be edited: not while the create runs.</summary>
    public bool IsFormEditable => !IsCreating;

    /// <summary>The keys hint shows while the form says nothing else.</summary>
    public bool IsFormHintShown => NewIssueStatusText is null && NewIssueErrorText is null;

    /// <summary>The question whether to discard the typed text (NewIssueDiscardConfirm) shows.</summary>
    [ObservableProperty]
    private bool _isDiscardConfirmShown;

    /// <summary>NewIssueDiscard: discards the typed text and closes the form.</summary>
    [RelayCommand]
    private void DiscardNewIssue() => CloseForm();

    /// <summary>NewIssueKeepEditing: back to the form, the text kept.</summary>
    [RelayCommand]
    private void KeepEditing() => IsDiscardConfirmShown = false;

    partial void OnSearchTextChanged(string value) => ShowRows();

    partial void OnMineOnlyChanged(bool value)
    {
        if (_loadingSettings)
        {
            return;
        }

        foreach (var part in _parts.Where(p => p.Path is not null))
        {
            _settings?.SaveMineOnly(part.Path!, value);
        }

        _ = ReadAsync();
    }

    // A row that the rebuilt list still has keeps its body: only another issue reads one.
    partial void OnSelectedRowChanged(IssueRowViewModel? value)
    {
        (RepositoryIssues, int)? selected = value is null ? null : (value.Home, value.Number);
        if (_rebuilding || selected == _detail)
        {
            return;
        }

        if (value is null)
        {
            _detail = null;
            _detailReads++;
            DetailState = "none";
            return;
        }

        _ = ReadDetailAsync(value);
    }

    // The list of a combo box clears the choice while it gets new items; the page keeps it.
    partial void OnRepositoryFilterChanged(RepositoryChoice? value)
    {
        if (!_isChoosing && value is not null)
        {
            _filterPath = value.Path.Length == 0 ? null : value.Path;
            ShowRows();
        }
    }

    partial void OnNewIssueRepositoryChanged(RepositoryChoice? value)
    {
        if (!_isChoosing && value is not null)
        {
            _newIssuePath = value.Path;
        }
    }

    private string Search => SearchText.Trim();

    private bool IsFiltering => Search.Length > 0 || _labelFilter is not null;

    // Each repository shows its issues as soon as it has them: a slow one does not hold back the others.
    private Task ReadAsync() => Task.WhenAll(_parts.Select(ReadAsync));

    // Never throws: a failed or too old CLI shows on the page. The await stays on the UI thread.
    private async Task ReadAsync(RepositoryIssues part)
    {
        var read = ++part.Reads;
        part.IsReading = true;
        NotifyPage();
        var result = await (IsGroup ? _groupIssues!.ListAsync(part.Path!, MineOnly) : _source.ListAsync(MineOnly)).ConfigureAwait(true);
        if (read != part.Reads || !_parts.Contains(part))
        {
            // A newer read runs (another switch), or the page is of other repositories by now.
            return;
        }

        part.IsReading = false;
        part.HasRead = true;
        part.IsTooOld = result.Status == CliStatus.TooOld;
        part.Error = result.Status is CliStatus.Ok or CliStatus.TooOld ? null : result.Message;
        if (result.Status == CliStatus.Ok)
        {
            part.List = result.Value!.Issues;
            part.Platform = result.Value.Platform;
            part.ReadAt = _time.GetUtcNow();
            BuildRows(part);
        }

        ShowRows();
    }

    // New rows for a new list; the selected issue stays selected when the list still has it.
    private void BuildRows(RepositoryIssues part)
    {
        part.Rows = [.. (part.List ?? []).Select(issue => new IssueRowViewModel(issue, part, _localizer, _time))];
        UpdateRowStates(part, _hub.State);
    }

    private void ShowRows()
    {
        var keep = SelectedRow;
        var rows = Listed.SelectMany(p => p.Rows);
        _all = [.. IsGroup ? rows.OrderByDescending(r => r.Issue.UpdatedAt ?? DateTimeOffset.MinValue) : rows];
        _rebuilding = true;
        try
        {
            Rows.Clear();
            foreach (var row in _all.Where(Matches))
            {
                Rows.Add(row);
            }

            SelectedRow = keep is null ? null : Find(keep.Home, keep.Number);
        }
        finally
        {
            _rebuilding = false;
        }

        if (SelectedRow is null && _detail is not null)
        {
            // The selected issue left the rows: nothing is selected any more.
            OnSelectedRowChanged(null);
        }

        NotifyPage();
    }

    private IssueRowViewModel? Find(RepositoryIssues home, int number) => Rows.FirstOrDefault(r => r.Home == home && r.Number == number);

    // The label (any case), then the search in the title, the labels, or the number (58 or #58).
    private bool Matches(IssueRowViewModel row)
    {
        var issue = row.Issue;
        if (_labelFilter is { } label && !issue.Labels.Contains(label, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        var search = Search;
        if (search.Length == 0)
        {
            return true;
        }

        var number = search.TrimStart('#');
        return (number.Length > 0 && string.Equals(number, issue.Number.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
            || issue.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
            || issue.Labels.Any(l => l.Contains(search, StringComparison.OrdinalIgnoreCase));
    }

    private async Task ReadDetailAsync(IssueRowViewModel row)
    {
        var read = ++_detailReads;
        var issue = row.Issue;
        var repository = row.RepositoryName is { } name ? name + " · " : string.Empty;
        _detail = (row.Home, issue.Number);
        DetailNumberText = repository + _localizer.Format("issues.detail.state", issue.Number);
        DetailTitle = issue.Title;
        DetailMeta = Meta(issue.Author, null, issue.UpdatedAt, issue.Assignees);
        DetailLabels = [.. issue.Labels.Select(l => new IssueLabelViewModel(l, "IssueDetailLabel-" + IssueLabelViewModel.IdOf(l)))];
        DetailBody = null;
        DetailErrorText = null;
        DetailState = "loading";

        var result = await (IsGroup ? _groupIssues!.ShowAsync(row.Home.Path!, issue.Number) : _source.ShowAsync(issue.Number)).ConfigureAwait(true);
        if (read != _detailReads)
        {
            // Another issue was selected meanwhile; its body is the one to show.
            return;
        }

        if (result.Status != CliStatus.Ok)
        {
            DetailErrorText = _localizer.Format("issues.detail.error", result.Message);
            DetailState = "error";
            return;
        }

        var detail = result.Value!;
        DetailNumberText = repository + _localizer.Format(
            string.Equals(detail.State, "closed", StringComparison.OrdinalIgnoreCase) ? "issues.detail.stateClosed" : "issues.detail.state",
            detail.Number);
        DetailTitle = detail.Title;
        DetailMeta = Meta(detail.Author, detail.CreatedAt, detail.UpdatedAt, detail.Assignees);
        DetailBody = string.IsNullOrWhiteSpace(detail.Body) ? _localizer.Get("issues.detail.noBody") : detail.Body;
        DetailState = "loaded";
    }

    // "scottchang 開立於 2026/12/15 · 12 分鐘前更新 · 指派給 @initialapex"; the parts that are not known are left out.
    private string Meta(string? author, DateTimeOffset? created, DateTimeOffset? updated, IReadOnlyList<string> assignees)
    {
        var parts = new List<string>();
        if (author is { Length: > 0 } && created is { } at)
        {
            parts.Add(_localizer.Format("issues.detail.opened", author, WorkspacesViewModel.Local(_time, at).ToString("yyyy/MM/dd", CultureInfo.InvariantCulture)));
        }
        else if (author is { Length: > 0 })
        {
            parts.Add(author);
        }

        if (updated is { } changed)
        {
            parts.Add(_localizer.Format("issues.updated", Ago(changed)));
        }

        if (assignees.Count > 0)
        {
            parts.Add(_localizer.Format("issues.detail.assigned", Assignees(assignees)));
        }

        return string.Join(" · ", parts);
    }

    private async Task CreateAsync(bool start)
    {
        var scope = _scope;
        var home = _parts.Find(p => RepositoryPaths.Same(p.Path, _newIssuePath)) ?? _parts[0];
        var title = NewIssueTitle.Trim();
        var body = string.IsNullOrWhiteSpace(NewIssueBody) ? null : NewIssueBody;
        IsDiscardConfirmShown = false;
        NewIssueErrorText = null;
        NewIssueStatusText = _localizer.Get("issues.form.creating");
        IsCreating = true;
        CliResult<CreatedIssue> result;
        try
        {
            result = await (IsGroup ? _groupIssues!.CreateAsync(home.Path!, title, body) : _source.CreateAsync(title, body)).ConfigureAwait(true);
        }
        finally
        {
            // The form of what was opened since then is another one.
            if (scope == _scope)
            {
                (IsCreating, NewIssueStatusText) = (false, null);
            }
        }

        if (result.Status != CliStatus.Ok)
        {
            if (scope == _scope)
            {
                NewIssueErrorText = _localizer.Format("issues.form.failed", result.Message);
            }

            return;
        }

        var created = result.Value!;
        if (scope == _scope)
        {
            CloseForm();
            await ReadAsync(home).ConfigureAwait(true);
        }

        if (scope == _scope)
        {
            Select(home, created.Number);
        }

        _notifications?.Show(
            home.Key is { } name ? _localizer.Format("issues.createdIn", created.Number, name) : _localizer.Format("issues.created", created.Number),
            _localizer.Get("issues.created.open"),
            () => _links?.Open(created.Url));
        if (start)
        {
            await StartIssueAsync(home, created.Number, title).ConfigureAwait(true);
        }
    }

    private void CloseForm() =>
        (IsDiscardConfirmShown, NewIssueErrorText, NewIssueStatusText, NewIssueTitle, NewIssueBody, IsCreating, IsNewIssueOpen) =
            (false, null, null, string.Empty, string.Empty, false, false);

    // Selects the issue's row; a search or filter that hides it is cleared first.
    private void Select(RepositoryIssues home, int number)
    {
        if (Find(home, number) is null && home.Rows.Exists(r => r.Number == number))
        {
            _labelFilter = null;
            SearchText = string.Empty;
            ShowRepositoryFilters(null);
            ShowRows();
        }

        SelectedRow = Find(home, number) ?? SelectedRow;
    }

    // The row shows 建立中… at once; the chat shows beside the workspace list, as after a start on the start page (issue-start).
    private async Task StartIssueAsync(RepositoryIssues home, int number, string title)
    {
        if (_conversations is null)
        {
            return;
        }

        _starting.Add((home.Path, number));
        UpdateRowStates(_hub.State);
        Guid? started;
        try
        {
            started = await _conversations.StartIssueTaskAsync(home.Path, number, title).ConfigureAwait(true);
        }
        finally
        {
            _starting.Remove((home.Path, number));
        }

        if (started is { } session)
        {
            _startedChats[session] = (home.Path, number);
        }

        UpdateRowStates(_hub.State);
        if (started is { } shown && _parts.Exists(p => RepositoryPaths.Same(p.Path, home.Path)))
        {
            OpenRequested?.Invoke(this, new ChatTarget(home.Path ?? string.Empty, shown, ChatFocus.Composer));
        }
    }

    private void UpdateRowStates(HubState state)
    {
        foreach (var part in _parts)
        {
            UpdateRowStates(part, state);
        }

        StartCommand.NotifyCanExecuteChanged();
        RetryCommand.NotifyCanExecuteChanged();
    }

    private void UpdateRowStates(RepositoryIssues part, HubState state)
    {
        var own = StateOf(part, state);
        var chats = own is null ? [] : IssueChats(part, own);
        foreach (var row in part.Rows)
        {
            row.Apply(own is null ? IssueRowState.None : StateOf(row, own, chats), IsStartAvailable);
        }
    }

    // The snapshot as the repository sees it; null while the hub does not hold it.
    private static HubState? StateOf(RepositoryIssues part, HubState state) => part.Path is null ? state : state.In(part.Path);

    // The app's chats for each issue, newest first: the ones this page started, and every chat whose first message
    // was composed for an issue (issue-session-link).
    private Dictionary<int, List<AgentSessionInfo>> IssueChats(RepositoryIssues part, HubState state)
    {
        var chats = new Dictionary<int, List<AgentSessionInfo>>();
        foreach (var session in state.ShownSessions.Reverse())
        {
            if (IssueOfChat(part, state, session.SessionId) is { } number)
            {
                if (!chats.TryGetValue(number, out var list))
                {
                    chats[number] = list = [];
                }

                list.Add(session);
            }
        }

        return chats;
    }

    private int? IssueOfChat(RepositoryIssues part, HubState state, Guid sessionId) =>
        _startedChats.TryGetValue(sessionId, out var started) && RepositoryPaths.Same(started.Repository, part.Path) ? started.Number
        : FirstMessage(state, sessionId) is { } text ? NewTaskPrompt.IssueOf(text)
        : null;

    private static string? FirstMessage(HubState state, Guid sessionId) =>
        state.Transcripts.GetValueOrDefault(sessionId)?.Entries.OfType<DeveloperMessage>().FirstOrDefault()?.Text;

    // issue-session-link: the list's workshop, a chat linked to a listed workspace, the newest unlinked chat whose row
    // was not removed (running, waiting, stopped, failed), a start that runs, then none.
    private IssueRowState StateOf(IssueRowViewModel row, HubState state, Dictionary<int, List<AgentSessionInfo>> chats)
    {
        if (row.Issue.Workshop is { Length: > 0 } workshop)
        {
            return IssueRowState.Working(workshop, null, _localizer);
        }

        var mine = chats.GetValueOrDefault(row.Number) ?? [];
        if (mine.FirstOrDefault(s => s.WorkspaceId is { } id && state.Workspaces.Any(w => w.Id == id)) is { } linked)
        {
            return IssueRowState.Working(linked.WorkspaceId!, linked.SessionId, _localizer);
        }

        if (mine.FirstOrDefault(s => s.WorkspaceId is null && !s.HiddenFromPending) is { } pending)
        {
            // Before its first message is on the hub the chat is still starting.
            var activity = FirstMessage(state, pending.SessionId) is null ? SessionActivity.Working : WorkspaceSessions.ActivityOf(state, pending);
            return activity switch
            {
                SessionActivity.Failed => new("failed", _localizer.Format("issues.notStarted", WorkspacesViewModel.Reason(_localizer, pending)), null, pending.SessionId),
                SessionActivity.Working => new("creating", _localizer.Get("workspaces.pending.creating"), null, pending.SessionId),
                SessionActivity.Waiting => new("waiting", _localizer.Get("workspaces.state.waiting"), null, pending.SessionId),

                // new-task-text: its agent only stopped, as the lists of work say.
                _ => new("paused", _localizer.Get(state.Transcripts.GetValueOrDefault(pending.SessionId)?.Pause is null ? "workspaces.pending.noWorkspace" : "workspaces.pending.paused"), null, pending.SessionId),
            };
        }

        if (_starting.Exists(s => s.Number == row.Number && RepositoryPaths.Same(s.Repository, row.Home.Path)))
        {
            return new("creating", _localizer.Get("workspaces.pending.creating"), null, null);
        }

        // Started here, and the hub has not seen its chat yet.
        foreach (var (session, (repository, number)) in _startedChats)
        {
            if (number == row.Number && RepositoryPaths.Same(repository, row.Home.Path) && state.Sessions.All(s => s.SessionId != session))
            {
                return new("creating", _localizer.Get("workspaces.pending.creating"), null, session);
            }
        }

        return IssueRowState.None;
    }

    private bool IsElsewhere(HubState state) =>
        _openGroup?.Current?.Id != _groupId || (!IsGroup && !RepositoryPaths.Same(state.RepositoryPath, _parts[0].Path));

    // Another repository or group: its own lists, filters, form and switch.
    private void StartOver(HubState state)
    {
        _scope++;
        _detailReads++;
        _groupId = _openGroup?.Current?.Id;
        _parts = [];
        _parts = _openGroup?.Current is { } group ? PartsOf(group) : [new RepositoryIssues(null, state.RepositoryPath)];
        _labelFilter = null;
        _detail = null;
        DetailState = "none";
        CloseForm();
        SearchText = string.Empty;
        ShowRepositoryFilters(null);
        ShowNewIssueRepositories(state);
        _loadingSettings = true;
        try
        {
            MineOnly = _parts.TrueForAll(p => p.Path is not null && _settings?.LoadMineOnly(p.Path) == true);
        }
        finally
        {
            _loadingSettings = false;
        }

        ShowRows();
    }

    // The group was opened or edited: the repositories that stay keep what was read of them.
    private void FollowGroup()
    {
        if (IsElsewhere(_hub.State))
        {
            StartOver(_hub.State);
            return;
        }

        if (_openGroup?.Current is not { } group || PartsOf(group) is var parts && parts.Select(p => (p.Key, p.Path)).SequenceEqual(_parts.Select(p => (p.Key, p.Path))))
        {
            return;
        }

        _parts = parts;
        ShowRepositoryFilters(_filterPath);
        ShowNewIssueRepositories(_hub.State);
        ShowRows();
        foreach (var added in parts.Where(p => _shown && !p.HasRead && !p.IsReading))
        {
            _ = ReadAsync(added);
        }
    }

    // A repository may get another name when one with the same folder name joins or leaves.
    private List<RepositoryIssues> PartsOf(RepositoryGroup group) =>
        [.. group.Folders.Zip(RepositoryNames.Keys(group.Folders)).Select(f =>
        {
            var known = _parts.Find(p => p.Key is not null && RepositoryPaths.Same(p.Path, f.First));
            if (known is null || known.Key == f.Second)
            {
                return known ?? new RepositoryIssues(f.Second, f.First);
            }

            var renamed = known.Renamed(f.Second);
            BuildRows(renamed);
            return renamed;
        })];

    private void ShowRepositoryFilters(string? path)
    {
        _isChoosing = true;
        RepositoryFilters = IsGroup ? [new RepositoryChoice(_localizer.Get("issues.repository.all"), string.Empty), .. _parts.Select(p => new RepositoryChoice(p.Key!, p.Path!))] : [];
        RepositoryFilter = RepositoryFilters.FirstOrDefault(r => RepositoryPaths.Same(r.Path, path)) ?? RepositoryFilters.FirstOrDefault();
        _filterPath = RepositoryFilter is { Path.Length: > 0 } filter ? filter.Path : null;
        _isChoosing = false;
    }

    private void ShowNewIssueRepositories(HubState state)
    {
        List<RepositoryChoice> choices = _openGroup?.Current is { } group ? RepositoryChoice.Of(state, group, _files!, _localizer) : [];
        _isChoosing = true;
        if (!choices.SequenceEqual(NewIssueRepositories))
        {
            NewIssueRepositories = choices;
        }

        NewIssueRepository = choices.Find(r => RepositoryPaths.Same(r.Path, _newIssuePath)) ?? choices.Find(r => RepositoryPaths.Same(r.Path, state.RepositoryPath));
        _newIssuePath = NewIssueRepository?.Path;
        _isChoosing = false;
    }

    private void NotifyPage()
    {
        // The same lines again would be read out again.
        List<IssuesErrorLine> errors = IsGroup && !IsTooOld ? [.. InView.Select(ErrorOf).OfType<IssuesErrorLine>()] : [];
        if (!errors.SequenceEqual(ErrorLines))
        {
            ErrorLines = errors;
        }

        foreach (var name in PageProperties)
        {
            OnPropertyChanged(name);
        }
    }

    private IssuesErrorLine? ErrorOf(RepositoryIssues part)
    {
        if ((part.IsTooOld ? TooOldText : part.Error)?.Trim().TrimEnd('.', '。') is not { } reason)
        {
            return null;
        }

        var text = part is { IsListed: true, ReadAt: { } at }
            ? _localizer.Format("issues.errorKept", part.Key!, reason, WorkspacesViewModel.Local(_time, at).ToString("HH:mm", CultureInfo.InvariantCulture))
            : _localizer.Format(Listed.Exists(p => p.List!.Count > 0) ? "issues.errorOthers" : "issues.errorOf", part.Key!, reason);
        return new IssuesErrorLine("IssuesError-" + part.Key, text);
    }

    private string Ago(DateTimeOffset at) => WorkspacesViewModel.Ago(_localizer, _time, at);

    internal static string Assignees(IReadOnlyList<string> logins) => string.Join(", ", logins.Select(l => "@" + l));

    // The platform as people write it.
    private static string PlatformName(string platform) => platform.ToLowerInvariant() switch
    {
        "github" => "GitHub",
        "gitlab" => "GitLab",
        _ => platform,
    };
}

/// <summary>Why the issues of a repository of the group could not be read (IssuesError-&lt;repo&gt;).</summary>
public sealed record IssuesErrorLine(string AutomationId, string Text)
{
    // UI Automation names the line after it.
    public override string ToString() => Text;
}

/// <summary>
/// The issues of one repository of the page: what was read last, and how the read after it failed.
/// <paramref name="key"/> is its name in the group, null for the one that is open on its own.
/// </summary>
internal sealed class RepositoryIssues(string? key, string? path)
{
    public string? Key { get; } = key;

    /// <summary>Null only while no repository is open.</summary>
    public string? Path { get; } = path;

    /// <summary>The last list that was read; null before one.</summary>
    public IReadOnlyList<IssueSummary>? List { get; set; }

    public string? Platform { get; set; }

    public DateTimeOffset? ReadAt { get; set; }

    /// <summary>The count of its reads: one that a newer one overtook is dropped.</summary>
    public int Reads { get; set; }

    public bool IsReading { get; set; }

    /// <summary>The first read ended.</summary>
    public bool HasRead { get; set; }

    public bool IsTooOld { get; set; }

    /// <summary>The CLI's message of the last read when it failed.</summary>
    public string? Error { get; set; }

    /// <summary>A row for each issue of <see cref="List"/>, in its order.</summary>
    public List<IssueRowViewModel> Rows { get; set; } = [];

    public bool IsListed => List is not null && !IsTooOld;

    /// <summary>The same with another name; a read that runs is of the old one.</summary>
    public RepositoryIssues Renamed(string name) =>
        new(name, Path) { List = List, Platform = Platform, ReadAt = ReadAt, HasRead = HasRead && !IsReading, IsTooOld = IsTooOld, Error = Error };
}

/// <summary>What a row shows of its task: <see cref="Key"/> none, creating, waiting, failed or working.</summary>
internal readonly record struct IssueRowState(string Key, string? StatusText, string? WorkspaceId, Guid? SessionId)
{
    public static IssueRowState None => new("none", null, null, null);

    public static IssueRowState Working(string workspaceId, Guid? sessionId, Localizer localizer) =>
        new("working", localizer.Format("issues.inProgress", workspaceId), workspaceId, sessionId);
}

/// <summary>
/// One issue of the list (IssueRow-&lt;n&gt;). <see cref="StateKey"/> is none (開工作), creating (建立中…), waiting
/// (the agent answered without a workspace), failed (claude did not start) or working (a workspace has it).
/// </summary>
public sealed class IssueRowViewModel : ObservableObject
{
    private readonly Localizer _localizer;
    private IssueRowState _state = IssueRowState.None;
    private bool _startAvailable = true;

    internal IssueRowViewModel(IssueSummary issue, RepositoryIssues home, Localizer localizer, TimeProvider time)
    {
        Issue = issue;
        Home = home;
        _localizer = localizer;
        Labels = [.. issue.Labels.Select(l => new IssueLabelViewModel(l, $"IssueLabel-{Key}-{IssueLabelViewModel.IdOf(l)}"))];
        AssigneesText = issue.Assignees.Count > 0 ? IssuesViewModel.Assignees(issue.Assignees) : null;
        TimeText = issue.UpdatedAt is { } at ? localizer.Format("issues.updated", WorkspacesViewModel.Ago(localizer, time, at)) : string.Empty;
    }

    internal IssueSummary Issue { get; }

    /// <summary>The repository it belongs to.</summary>
    internal RepositoryIssues Home { get; }

    /// <summary>IssueRepo-&lt;n&gt;: the repository's name in the group; null for the one that is open on its own.</summary>
    public string? RepositoryName => Home.Key;

    /// <summary>What tells the row's elements from those of the others: "58", in a group "sforge-app-58".</summary>
    public string Key => RepositoryName is { } name ? $"{name}-{Number}" : Number.ToString(CultureInfo.InvariantCulture);

    public int Number => Issue.Number;

    /// <summary>IssueRow-&lt;n&gt;.</summary>
    public string AutomationId => $"IssueRow-{Key}";

    /// <summary>IssueNumber-&lt;n&gt;: "#58".</summary>
    public string NumberText => "#" + Number.ToString(CultureInfo.InvariantCulture);

    public string Title => Issue.Title;

    /// <summary>What a screen reader calls the row.</summary>
    public string AccessibleName => RepositoryName is { } name ? $"{name}, {Title}" : Title;

    public string Url => Issue.Url;

    public IReadOnlyList<IssueLabelViewModel> Labels { get; }

    /// <summary>IssueAssignees-&lt;n&gt;: "@a, @b"; null without assignees.</summary>
    public string? AssigneesText { get; }

    /// <summary>IssueTime-&lt;n&gt;: "12 分鐘前更新".</summary>
    public string TimeText { get; }

    public string StateKey => _state.Key;

    /// <summary>IssueStatus-&lt;n&gt;; null in state none.</summary>
    public string? StatusText => _state.StatusText;

    /// <summary>The workspace of state working.</summary>
    public string? WorkspaceId => _state.WorkspaceId;

    /// <summary>The chat started for the issue, if any.</summary>
    public Guid? SessionId => _state.SessionId;

    /// <summary>IssueStart-&lt;n&gt; shows (states none, creating, waiting, paused).</summary>
    public bool IsStartShown => StateKey is "none" or "creating" or "waiting" or "paused";

    /// <summary>開工作 can be pressed (state none and Claude Code found).</summary>
    public bool CanStart => StateKey == "none" && _startAvailable;

    /// <summary>開工作 or 建立中….</summary>
    public string StartText => _localizer.Get(StateKey == "none" ? "issues.start" : "issues.starting");

    /// <summary>IssueRetry-&lt;n&gt; shows (state failed).</summary>
    public bool IsRetryShown => StateKey == "failed";

    /// <summary>IssueWorkspace-&lt;n&gt; shows (state working).</summary>
    public bool IsWorkspaceShown => StateKey == "working";

    /// <summary>IssueChat-&lt;n&gt; shows (states waiting, paused and failed).</summary>
    public bool IsChatShown => StateKey is "waiting" or "paused" or "failed";

    /// <summary>True while its workspace is being created: the spinner of 建立中….</summary>
    public bool IsBusy => StateKey is "creating" or "waiting";

    internal void Apply(IssueRowState state, bool startAvailable)
    {
        if (state == _state && startAvailable == _startAvailable)
        {
            return;
        }

        _state = state;
        _startAvailable = startAvailable;

        // Everything a row shows of its task follows the state.
        OnPropertyChanged(string.Empty);
    }

    // UI Automation names the list item after it.
    public override string ToString() => RepositoryName is { } name ? $"{name} #{Number} {Title}" : $"#{Number} {Title}";
}

/// <summary>A label chip: <see cref="AutomationId"/> is IssueLabel-&lt;n&gt;-&lt;label with blanks as -&gt;.</summary>
public sealed record IssueLabelViewModel(string Name, string AutomationId)
{
    /// <summary>The label as a part of an AutomationId: blanks become -.</summary>
    internal static string IdOf(string label) => label.Replace(' ', '-');

    // UI Automation names the button after it.
    public override string ToString() => Name;
}
