using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Issues;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The Issues page (issues-mockup): the tracker's open issues of the repository, read live through
/// <see cref="IIssueSource"/> (refresh-trigger), filtered on the page (list-filters), the selected issue's body
/// (issue-detail), the new-issue form (create-issue), and a task started from an issue (start-from-issue,
/// issue-session-link).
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
        nameof(IsNoMatch), nameof(NoMatchText), nameof(LabelFilter), nameof(LabelFilterText),
    ];

    private readonly ForgeHub _hub;
    private readonly IIssueSource _source;
    private readonly IssueSettings? _settings;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;
    private readonly IWorkspaceOpener? _opener;
    private readonly IChatPanel? _chat;
    private readonly ILinkOpener? _links;
    private readonly IConversations? _conversations;
    private readonly IAgentSessions? _sessions;
    private readonly IClaudeAvailability? _claude;
    private readonly INotificationService? _notifications;

    // The repository the list is of; another one starts the page over.
    private string? _repository;

    // The last list that was read (null before one), its platform and time; whether a read runs, the first one ended,
    // and how the last one failed. A read that a newer one overtook is dropped (_reads).
    private IReadOnlyList<IssueSummary>? _list;
    private string? _platform;
    private DateTimeOffset? _readAt;
    private bool _reading;
    private bool _firstReadEnded;
    private bool _tooOld;
    private string? _error;
    private int _reads;
    private bool _shown;

    // Every row of the last list, in the CLI's order; Rows holds the ones the search and the label leave.
    private List<IssueRowViewModel> _all = [];
    private string? _labelFilter;
    private bool _rebuilding;

    // The selected issue whose body shows, and the read of it that counts.
    private int? _detailNumber;
    private int _detailReads;

    // The issue to select once a list is read (ShowIssue).
    private int? _wantedNumber;

    // The tasks this page started: the issues whose start runs, and the chats they got (issue-session-link reads the
    // rest from each chat's first message). Two repositories may both have an issue of that number.
    private readonly List<(RepositoryHome Home, int Number)> _starting = [];
    private readonly Dictionary<Guid, (RepositoryHome Home, int Number)> _startedChats = [];

    // The new-issue forms of the group's repositories that are not shown.
    private readonly KeptByRepository<NewIssueForm> _forms;

    // True while the saved 只看指派給我 is put back: that is no change of the developer's.
    private bool _loadingSettings;

    /// <param name="settings">Keeps 只看指派給我 per repository (mine-only-store); null keeps nothing.</param>
    /// <param name="conversations">Starts a task's chat; null leaves 開工作 without effect.</param>
    /// <param name="sessions">Restarts a chat whose claude did not start (再試一次).</param>
    /// <param name="claude">Whether Claude Code was found; null counts as found.</param>
    /// <param name="notifications">The Snackbar for 已建立 #N.</param>
    public IssuesViewModel(
        ForgeHub hub,
        IIssueSource source,
        IssueSettings? settings,
        Localizer localizer,
        TimeProvider time,
        IWorkspaceOpener? opener,
        IChatPanel? chat,
        ILinkOpener? links,
        IConversations? conversations,
        IAgentSessions? sessions,
        IClaudeAvailability? claude,
        INotificationService? notifications)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(time);
        _hub = hub;
        _source = source;
        _settings = settings;
        _localizer = localizer;
        _time = time;
        _opener = opener;
        _chat = chat;
        _links = links;
        _conversations = conversations;
        _sessions = sessions;
        _claude = claude;
        _notifications = notifications;

        Title = localizer.Get("issues.title");
        LoadingText = localizer.Get("issues.loading");
        EmptyText = localizer.Get("issues.empty");
        TooOldText = localizer.Get("issues.tooOld");
        LimitNoteText = localizer.Format("issues.limit", ListLimit);
        DetailNoneText = localizer.Get("issues.detail.none");
        UseRepository(hub.State.RepositoryPath);
        _forms = new(_repository);

        // A chat's state reaches the rows at once (row-link-timing): its sending, its turns, its end and its link.
        // The many other inputs of a conversation change nothing here.
        hub.Changed += (_, e) =>
        {
            if (!RepositoryPaths.Same(e.State.RepositoryPath, _repository))
            {
                StartOver(e.State);
            }

            if (e.IsConversationOnly && e.Input is not MessageSent)
            {
                return;
            }

            UpdateRowStates(e.State);
            OnPropertyChanged(nameof(RefreshText));

            // An issue's chat that linked to its workspace: the list reads again to show the workshop (row-link-timing).
            if (_shown && e.Changes.OfType<ChatLinked>().Any(c => IssueOfChat(e.State, c.SessionId) is not null))
            {
                _ = ReadAsync();
            }
        };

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

    /// <summary>The View brings this row into view and focuses it.</summary>
    public event EventHandler<IssueRowViewModel>? RowFocusRequested;

    /// <summary>Selects the issue once the next list has it: the page shows right after this (a row of 總覽).</summary>
    public void ShowIssue(int number) => _wantedNumber = number;

    /// <summary>IssuesPageTitle.</summary>
    public string Title { get; }

    /// <summary>IssuesLead: names the tracker's platform once a list was read.</summary>
    public string Lead => _platform is { Length: > 0 } platform
        ? _localizer.Format("issues.lead", PlatformName(platform))
        : _localizer.Get("issues.leadNoPlatform");

    /// <summary>False before the first list and while the CLI is too old.</summary>
    public bool IsCountShown => _list is not null && !_tooOld;

    /// <summary>IssuesCount: the number of issues, "shown / all" while a search or a label filters them.</summary>
    public string CountText => IsFiltering
        ? _localizer.Format("issues.countFiltered", Rows.Count, _all.Count)
        : _all.Count.ToString(CultureInfo.InvariantCulture);

    /// <summary>IssuesRefreshText: 剛剛更新, N 分鐘前更新, or 正在更新… while a read runs.</summary>
    public string RefreshText =>
        _reading ? _localizer.Get("workspaces.refreshing")
        : _readAt is not { } at ? string.Empty
        : _error is not null ? _localizer.Format("issues.refreshFailed", Ago(at))
        : _localizer.Format("workspaces.refreshed", Ago(at));

    /// <summary>The old rows fade while a read runs and after a read failed.</summary>
    public bool IsListFaded => _list is not null && (_reading || _error is not null);

    /// <summary>IssuesRefresh (F5).</summary>
    [RelayCommand]
    private Task RefreshAsync() => ReadAsync();

    /// <summary>The label of IssuesRefresh.</summary>
    public string RefreshLabel => _localizer.Get("workspaces.refresh");

    /// <summary>IssuesLoading: true until the first read ended.</summary>
    public bool IsLoading => !_firstReadEnded;

    public string LoadingText { get; }

    /// <summary>IssuesEmpty: the last read had no open issue.</summary>
    public bool IsEmpty => _list is { Count: 0 } && !_tooOld;

    public string EmptyText { get; }

    /// <summary>IssuesError: "無法讀取 issue：&lt;CLI message&gt;" after a failed read; null otherwise.</summary>
    public string? ErrorText => _tooOld ? null : _error;

    /// <summary>IssuesTooOld: the exe has no issue command; the page shows only <see cref="TooOldText"/> and 重新整理.</summary>
    public bool IsTooOld => _tooOld;

    public string TooOldText { get; }

    /// <summary>The list, the search, the filters and 新增 issue show (not while the CLI is too old, not before a list).</summary>
    public bool IsListShown => _list is not null && !_tooOld;

    /// <summary>IssuesLimitNote: the read returned exactly the CLI's limit (100).</summary>
    public bool IsLimitNoteShown => IsListShown && _list!.Count == ListLimit;

    public string LimitNoteText { get; }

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

    /// <summary>IssuesMineOnly: reads again with <c>--assignee @me</c>; remembered per repository.</summary>
    [ObservableProperty]
    private bool _mineOnly;

    /// <summary>The text of IssuesMineOnly.</summary>
    public string MineOnlyText => _localizer.Get("issues.mineOnly");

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

    /// <summary>The rows the search and the label leave, in the CLI's order.</summary>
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
    private Task StartAsync(IssueRowViewModel row) => StartIssueAsync(Shown, row.Number, row.Title);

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
            _opener?.Open(id);
        }
    }

    /// <summary>IssueChat-&lt;n&gt; and IssueDetailChat-&lt;n&gt;: shows the issue's chat in the panel.</summary>
    [RelayCommand]
    private void ShowChat(IssueRowViewModel row)
    {
        if (row.SessionId is { } session)
        {
            _chat?.ShowSession(session);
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
        IsNewIssueOpen = true;
    }

    private bool CanOpenNewIssue() => !IsNewIssueOpen;

    public string NewIssueText => _localizer.Get("issues.new");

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

    private bool CanCreateIssue() => IsNewIssueOpen && !IsCreating && !string.IsNullOrWhiteSpace(NewIssueTitle);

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

        if (_repository is { } repository)
        {
            _settings?.SaveMineOnly(repository, value);
        }

        _ = ReadAsync();
    }

    // A row that the rebuilt list still has keeps its body: only another issue reads one.
    partial void OnSelectedRowChanged(IssueRowViewModel? value)
    {
        if (_rebuilding || value?.Number == _detailNumber)
        {
            return;
        }

        if (value is null)
        {
            _detailNumber = null;
            _detailReads++;
            DetailState = "none";
            return;
        }

        _ = ReadDetailAsync(value);
    }

    private string Search => SearchText.Trim();

    private bool IsFiltering => Search.Length > 0 || _labelFilter is not null;

    // Never throws: a failed or too old CLI shows on the page. The await stays on the UI thread.
    private async Task ReadAsync()
    {
        var read = ++_reads;
        _reading = true;
        NotifyPage();
        var result = await _source.ListAsync(MineOnly).ConfigureAwait(true);
        if (read != _reads)
        {
            // A newer read runs (another switch, another repository); its answer is the one to show.
            return;
        }

        _reading = false;
        _firstReadEnded = true;
        switch (result.Status)
        {
            case CliStatus.Ok:
                _list = result.Value!.Issues;
                _platform = result.Value.Platform;
                _readAt = _time.GetUtcNow();
                _error = null;
                _tooOld = false;
                BuildRows();
                break;
            case CliStatus.TooOld:
                _tooOld = true;
                _error = null;
                break;
            default:
                _tooOld = false;
                _error = _localizer.Format("issues.error", result.Message);
                break;
        }

        NotifyPage();
        ShowWanted();
    }

    private void ShowWanted()
    {
        if (_wantedNumber is not { } number || _list is null || _error is not null)
        {
            return;
        }

        if (MineOnly && _all.All(r => r.Number != number))
        {
            // The overview lists everyone's issues: read them here too. The developer's own choice stays saved.
            _loadingSettings = true;
            MineOnly = false;
            _loadingSettings = false;
            _ = ReadAsync();
            return;
        }

        _wantedNumber = null;
        Select(number);
        if (SelectedRow is { } row && row.Number == number)
        {
            RowFocusRequested?.Invoke(this, row);
        }
    }

    // New rows for a new list; the selected issue stays selected when the list still has it.
    private void BuildRows()
    {
        var chats = IssueChats(_hub.State);
        _all = [.. _list!.Select(issue => new IssueRowViewModel(issue, _localizer, _time))];
        foreach (var row in _all)
        {
            row.Apply(StateOf(row, _hub.State, chats), IsStartAvailable);
        }

        ShowRows();
    }

    private void ShowRows()
    {
        var keep = SelectedRow?.Number;
        _rebuilding = true;
        try
        {
            Rows.Clear();
            foreach (var row in _all.Where(Matches))
            {
                Rows.Add(row);
            }

            SelectedRow = keep is { } number ? Rows.FirstOrDefault(r => r.Number == number) : null;
        }
        finally
        {
            _rebuilding = false;
        }

        if (SelectedRow is null && _detailNumber is not null)
        {
            // The selected issue left the rows: nothing is selected any more.
            OnSelectedRowChanged(null);
        }

        NotifyPage();
    }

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
        _detailNumber = issue.Number;
        DetailNumberText = _localizer.Format("issues.detail.state", issue.Number);
        DetailTitle = issue.Title;
        DetailMeta = Meta(issue.Author, null, issue.UpdatedAt, issue.Assignees);
        DetailLabels = [.. issue.Labels.Select(l => new IssueLabelViewModel(l, "IssueDetailLabel-" + IssueLabelViewModel.IdOf(l)))];
        DetailBody = null;
        DetailErrorText = null;
        DetailState = "loading";

        var result = await _source.ShowAsync(issue.Number).ConfigureAwait(true);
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
        DetailNumberText = _localizer.Format(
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
        var home = Shown;
        var title = NewIssueTitle.Trim();
        var body = NewIssueBody;
        IsDiscardConfirmShown = false;
        NewIssueErrorText = null;
        NewIssueStatusText = _localizer.Get("issues.form.creating");
        IsCreating = true;
        CliResult<CreatedIssue> result;
        try
        {
            result = await _source.CreateAsync(title, string.IsNullOrWhiteSpace(body) ? null : body).ConfigureAwait(true);
        }
        finally
        {
            ChangeForm(home, form => form with { IsCreating = false, StatusText = null });
        }

        if (result.Status != CliStatus.Ok)
        {
            ChangeForm(home, form => form with { ErrorText = _localizer.Format("issues.form.failed", result.Message) });
            return;
        }

        var created = result.Value!;
        ChangeForm(home, _ => NewIssueForm.Closed);
        if (IsShown(home))
        {
            await ReadAsync().ConfigureAwait(true);
        }

        if (IsShown(home))
        {
            Select(created.Number);
        }

        _notifications?.Show(
            _localizer.Format("issues.created", created.Number),
            _localizer.Get("issues.created.open"),
            () => _links?.Open(created.Url));
        if (start)
        {
            await StartIssueAsync(home, created.Number, title).ConfigureAwait(true);
        }
    }

    private void CloseForm() => Form = NewIssueForm.Closed;

    /// <summary>The form as it is now; setting it shows another one.</summary>
    private NewIssueForm Form
    {
        get => new(IsNewIssueOpen, NewIssueTitle, NewIssueBody, IsCreating, NewIssueStatusText, NewIssueErrorText, IsDiscardConfirmShown);
        set => (IsDiscardConfirmShown, NewIssueErrorText, NewIssueStatusText, NewIssueTitle, NewIssueBody, IsCreating, IsNewIssueOpen) =
            (value.IsDiscardConfirmShown, value.ErrorText, value.StatusText, value.Title, value.Body, value.IsCreating, value.IsOpen);
    }

    // The form a create came from: the shown one, or the one put away when the developer left its repository.
    private void ChangeForm(RepositoryHome home, Func<NewIssueForm, NewIssueForm> change)
    {
        if (IsShown(home))
        {
            Form = change(Form);
        }
        else if (_forms.Of(home.Repository) is { } kept)
        {
            _forms.Put(home.Repository, change(kept));
        }
    }

    // The repository the page shows, which an action of the page belongs to.
    private RepositoryHome Shown => new(_hub, _repository);

    private bool IsShown(RepositoryHome home) => RepositoryPaths.Same(home.Repository, _repository);

    // Selects the issue's row; a search or label that hides it is cleared first.
    private void Select(int number)
    {
        if (Rows.All(r => r.Number != number) && _all.Any(r => r.Number == number))
        {
            _labelFilter = null;
            SearchText = string.Empty;
            ShowRows();
        }

        SelectedRow = Rows.FirstOrDefault(r => r.Number == number) ?? SelectedRow;
    }

    // The row shows 建立中… at once; the chat shows in the panel, the page and its selection stay (start-from-issue).
    private async Task StartIssueAsync(RepositoryHome home, int number, string title)
    {
        if (_conversations is null)
        {
            return;
        }

        _starting.Add((home, number));
        UpdateRowStates(_hub.State);
        Guid? started;
        try
        {
            started = await _conversations.StartIssueTaskAsync(home.Repository, number, title).ConfigureAwait(true);
        }
        finally
        {
            _starting.Remove((home, number));
        }

        if (started is { } session)
        {
            _startedChats[session] = (home, number);
        }

        UpdateRowStates(_hub.State);
        if (started is { } shown && IsShown(home))
        {
            _chat?.ShowSession(shown);
        }
    }

    private void UpdateRowStates(HubState state)
    {
        var chats = IssueChats(state);
        foreach (var row in _all)
        {
            row.Apply(StateOf(row, state, chats), IsStartAvailable);
        }

        StartCommand.NotifyCanExecuteChanged();
        RetryCommand.NotifyCanExecuteChanged();
    }

    // The app's chats for each issue, newest first: the ones this page started, and every chat whose first message
    // was composed for an issue (issue-session-link).
    private Dictionary<int, List<AgentSessionInfo>> IssueChats(HubState state)
    {
        var chats = new Dictionary<int, List<AgentSessionInfo>>();
        foreach (var session in state.ShownSessions.Reverse())
        {
            if (IssueOfChat(state, session.SessionId) is { } number)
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

    private int? IssueOfChat(HubState state, Guid sessionId) =>
        _startedChats.TryGetValue(sessionId, out var started) && IsShown(started.Home) ? started.Number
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

        if (_starting.Any(s => s.Number == row.Number && IsShown(s.Home)))
        {
            return new("creating", _localizer.Get("workspaces.pending.creating"), null, null);
        }

        // Started here, and the hub has not seen its chat yet.
        foreach (var (session, (home, number)) in _startedChats)
        {
            if (number == row.Number && IsShown(home) && state.Sessions.All(s => s.SessionId != session))
            {
                return new("creating", _localizer.Get("workspaces.pending.creating"), null, session);
            }
        }

        return IssueRowState.None;
    }

    // Another repository: its own list, filters, form and switch.
    private void StartOver(HubState state)
    {
        _forms.HasSwitched(state, () => Form, out var form, out _);
        _reads++;
        _detailReads++;
        _list = null;
        _platform = null;
        _readAt = null;
        _reading = false;
        _firstReadEnded = false;
        _tooOld = false;
        _error = null;
        _all = [];
        _labelFilter = null;
        _detailNumber = null;
        _wantedNumber = null;
        DetailState = "none";
        Form = form ?? NewIssueForm.Closed;
        SearchText = string.Empty;
        UseRepository(state.RepositoryPath);
        ShowRows();
    }

    private void UseRepository(string? repository)
    {
        _repository = repository;
        _loadingSettings = true;
        try
        {
            MineOnly = repository is not null && _settings?.LoadMineOnly(repository) == true;
        }
        finally
        {
            _loadingSettings = false;
        }
    }

    private void NotifyPage()
    {
        foreach (var name in PageProperties)
        {
            OnPropertyChanged(name);
        }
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

/// <summary>What the new-issue form holds (NewIssuePanel).</summary>
internal sealed record NewIssueForm(
    bool IsOpen, string Title, string Body, bool IsCreating, string? StatusText, string? ErrorText, bool IsDiscardConfirmShown)
{
    public static NewIssueForm Closed { get; } = new(false, string.Empty, string.Empty, false, null, null, false);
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

    internal IssueRowViewModel(IssueSummary issue, Localizer localizer, TimeProvider time)
    {
        Issue = issue;
        _localizer = localizer;
        Labels = [.. issue.Labels.Select(l => new IssueLabelViewModel(l, $"IssueLabel-{issue.Number}-{IssueLabelViewModel.IdOf(l)}"))];
        AssigneesText = issue.Assignees.Count > 0 ? IssuesViewModel.Assignees(issue.Assignees) : null;
        TimeText = issue.UpdatedAt is { } at ? localizer.Format("issues.updated", WorkspacesViewModel.Ago(localizer, time, at)) : string.Empty;
    }

    internal IssueSummary Issue { get; }

    public int Number => Issue.Number;

    /// <summary>IssueRow-&lt;n&gt;.</summary>
    public string AutomationId => $"IssueRow-{Number}";

    /// <summary>IssueNumber-&lt;n&gt;: "#58".</summary>
    public string NumberText => "#" + Number.ToString(CultureInfo.InvariantCulture);

    public string Title => Issue.Title;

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
    public override string ToString() => $"#{Number} {Title}";
}

/// <summary>A label chip: <see cref="AutomationId"/> is IssueLabel-&lt;n&gt;-&lt;label with blanks as -&gt;.</summary>
public sealed record IssueLabelViewModel(string Name, string AutomationId)
{
    /// <summary>The label as a part of an AutomationId: blanks become -.</summary>
    internal static string IdOf(string label) => label.Replace(' ', '-');

    // UI Automation names the button after it.
    public override string ToString() => Name;
}
