using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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
        throw new NotImplementedException();
    }

    /// <summary>The page was shown (NavIssues): reads the list again, keeping the old one meanwhile.</summary>
    public Task ShowAsync() => throw new NotImplementedException();

    /// <summary>IssuesPageTitle.</summary>
    public string Title => throw new NotImplementedException();

    /// <summary>IssuesLead: names the tracker's platform once a list was read.</summary>
    public string Lead => throw new NotImplementedException();

    /// <summary>False before the first list and while the CLI is too old.</summary>
    public bool IsCountShown => throw new NotImplementedException();

    /// <summary>IssuesCount: the number of issues, "shown / all" while a search or a label filters them.</summary>
    public string CountText => throw new NotImplementedException();

    /// <summary>IssuesRefreshText: 剛剛更新, N 分鐘前更新, or 正在更新… while a read runs.</summary>
    public string RefreshText => throw new NotImplementedException();

    /// <summary>IssuesRefresh (F5).</summary>
    public IAsyncRelayCommand RefreshCommand => throw new NotImplementedException();

    /// <summary>IssuesLoading: true until the first read ended.</summary>
    public bool IsLoading => throw new NotImplementedException();

    public string LoadingText => throw new NotImplementedException();

    /// <summary>IssuesEmpty: the last read had no open issue.</summary>
    public bool IsEmpty => throw new NotImplementedException();

    public string EmptyText => throw new NotImplementedException();

    /// <summary>IssuesError: "無法讀取 issue：&lt;CLI message&gt;" after a failed read; null otherwise.</summary>
    public string? ErrorText => throw new NotImplementedException();

    /// <summary>IssuesTooOld: the exe has no issue command; the page shows only <see cref="TooOldText"/> and 重新整理.</summary>
    public bool IsTooOld => throw new NotImplementedException();

    public string TooOldText => throw new NotImplementedException();

    /// <summary>The list, the search, the filters and 新增 issue show (not while the CLI is too old, not before a list).</summary>
    public bool IsListShown => throw new NotImplementedException();

    /// <summary>IssuesLimitNote: the read returned exactly the CLI's limit (100).</summary>
    public bool IsLimitNoteShown => throw new NotImplementedException();

    public string LimitNoteText => throw new NotImplementedException();

    /// <summary>IssuesSearch: filters title, number (58 or #58) and labels of the read list, without a new read.</summary>
    public string SearchText
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    /// <summary>IssuesSearchClear and IssuesNoMatchClear.</summary>
    public IRelayCommand ClearSearchCommand => throw new NotImplementedException();

    /// <summary>IssuesNoMatch: a search or label left no row of a non-empty list.</summary>
    public bool IsNoMatch => throw new NotImplementedException();

    public string? NoMatchText => throw new NotImplementedException();

    /// <summary>IssuesMineOnly: reads again with <c>--assignee @me</c>; remembered per repository.</summary>
    public bool MineOnly
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    /// <summary>The label the rows are filtered by; null for none.</summary>
    public string? LabelFilter => throw new NotImplementedException();

    /// <summary>IssuesLabelFilter: "標籤：bug" while a label filters; null otherwise.</summary>
    public string? LabelFilterText => throw new NotImplementedException();

    /// <summary>IssueLabel-&lt;n&gt;-&lt;label&gt; and IssueDetailLabel-&lt;label&gt;: filters by the label, or clears it when it already does.</summary>
    public IRelayCommand<string> FilterByLabelCommand => throw new NotImplementedException();

    /// <summary>IssuesLabelFilterClear.</summary>
    public IRelayCommand ClearLabelFilterCommand => throw new NotImplementedException();

    /// <summary>The rows the search and the label leave, in the CLI's order.</summary>
    public ObservableCollection<IssueRowViewModel> Rows => throw new NotImplementedException();

    /// <summary>The selected row; its body shows in IssueDetail.</summary>
    public IssueRowViewModel? SelectedRow
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    /// <summary>False when Claude Code was not found: no 開工作 and no 建立並開工作.</summary>
    public bool IsStartAvailable => throw new NotImplementedException();

    /// <summary>IssuesStartUnavailableText; null while Claude Code is found.</summary>
    public string? StartUnavailableText => throw new NotImplementedException();

    /// <summary>IssueStart-&lt;n&gt; and IssueDetailStart-&lt;n&gt;: starts the issue's task (start-from-issue).</summary>
    public IAsyncRelayCommand<IssueRowViewModel> StartCommand => throw new NotImplementedException();

    /// <summary>IssueRetry-&lt;n&gt; and IssueDetailRetry-&lt;n&gt;: restarts the same chat whose claude did not start.</summary>
    public IAsyncRelayCommand<IssueRowViewModel> RetryCommand => throw new NotImplementedException();

    /// <summary>IssueWorkspace-&lt;n&gt; and IssueDetailWorkspace-&lt;n&gt;: shows the workspace's detail.</summary>
    public IRelayCommand<IssueRowViewModel> OpenWorkspaceCommand => throw new NotImplementedException();

    /// <summary>IssueChat-&lt;n&gt; and IssueDetailChat-&lt;n&gt;: shows the issue's chat in the panel.</summary>
    public IRelayCommand<IssueRowViewModel> ShowChatCommand => throw new NotImplementedException();

    /// <summary>The body area: none (IssueDetailNone), loading, error (IssueDetailError), or loaded.</summary>
    public string DetailState => throw new NotImplementedException();

    public string DetailNoneText => throw new NotImplementedException();

    /// <summary>IssueDetailNumber: "#58 · 未關閉".</summary>
    public string? DetailNumberText => throw new NotImplementedException();

    /// <summary>IssueDetailTitle.</summary>
    public string? DetailTitle => throw new NotImplementedException();

    /// <summary>IssueDetailMeta: author, opening date, update time, assignees.</summary>
    public string? DetailMeta => throw new NotImplementedException();

    /// <summary>IssueDetailBody: the Markdown body, or "這個 issue 沒有內文。".</summary>
    public string? DetailBody => throw new NotImplementedException();

    /// <summary>IssueDetailError: "無法讀取內文：&lt;CLI message&gt;".</summary>
    public string? DetailErrorText => throw new NotImplementedException();

    /// <summary>IssueDetailReload.</summary>
    public IAsyncRelayCommand ReloadDetailCommand => throw new NotImplementedException();

    /// <summary>IssueDetailOpenBrowser: the selected issue's url.</summary>
    public IRelayCommand OpenInBrowserCommand => throw new NotImplementedException();

    /// <summary>NewIssuePanel is open.</summary>
    public bool IsNewIssueOpen => throw new NotImplementedException();

    /// <summary>IssuesNew: opens the form; disabled while it is open.</summary>
    public IRelayCommand NewIssueCommand => throw new NotImplementedException();

    /// <summary>NewIssueTitle (required).</summary>
    public string NewIssueTitle
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    /// <summary>NewIssueBody (optional, Markdown).</summary>
    public string NewIssueBody
    {
        get => throw new NotImplementedException();
        set => throw new NotImplementedException();
    }

    /// <summary>NewIssueCreate (Ctrl+Enter).</summary>
    public IAsyncRelayCommand CreateIssueCommand => throw new NotImplementedException();

    /// <summary>NewIssueCreateAndStart: creates the issue, then starts its task.</summary>
    public IAsyncRelayCommand CreateIssueAndStartCommand => throw new NotImplementedException();

    /// <summary>NewIssueCancel (Esc): closes an empty form; asks first when something was typed.</summary>
    public IRelayCommand CancelNewIssueCommand => throw new NotImplementedException();

    /// <summary>True while the create runs: the form is locked.</summary>
    public bool IsCreating => throw new NotImplementedException();

    /// <summary>NewIssueStatus: "正在建立 issue…" while the create runs.</summary>
    public string? NewIssueStatusText => throw new NotImplementedException();

    /// <summary>NewIssueError: "無法建立 issue：&lt;CLI message&gt;"; the typed text stays.</summary>
    public string? NewIssueErrorText => throw new NotImplementedException();

    /// <summary>The question whether to discard the typed text (NewIssueDiscardConfirm) shows.</summary>
    public bool IsDiscardConfirmShown => throw new NotImplementedException();

    /// <summary>NewIssueDiscard: discards the typed text and closes the form.</summary>
    public IRelayCommand DiscardNewIssueCommand => throw new NotImplementedException();

    /// <summary>NewIssueKeepEditing: back to the form, the text kept.</summary>
    public IRelayCommand KeepEditingCommand => throw new NotImplementedException();
}

/// <summary>
/// One issue of the list (IssueRow-&lt;n&gt;). <see cref="StateKey"/> is none (開工作), creating (建立中…), waiting
/// (the agent answered without a workspace), failed (claude did not start) or working (a workspace has it).
/// </summary>
public sealed class IssueRowViewModel
{
    public int Number => throw new NotImplementedException();

    /// <summary>IssueRow-&lt;n&gt;.</summary>
    public string AutomationId => throw new NotImplementedException();

    /// <summary>IssueNumber-&lt;n&gt;: "#58".</summary>
    public string NumberText => throw new NotImplementedException();

    public string Title => throw new NotImplementedException();

    public string Url => throw new NotImplementedException();

    public IReadOnlyList<IssueLabelViewModel> Labels => throw new NotImplementedException();

    /// <summary>IssueAssignees-&lt;n&gt;: "@a, @b"; null without assignees.</summary>
    public string? AssigneesText => throw new NotImplementedException();

    /// <summary>IssueTime-&lt;n&gt;: "12 分鐘前更新".</summary>
    public string TimeText => throw new NotImplementedException();

    public string StateKey => throw new NotImplementedException();

    /// <summary>IssueStatus-&lt;n&gt;; null in state none.</summary>
    public string? StatusText => throw new NotImplementedException();

    /// <summary>The workspace of state working.</summary>
    public string? WorkspaceId => throw new NotImplementedException();

    /// <summary>The chat started for the issue, if any.</summary>
    public Guid? SessionId => throw new NotImplementedException();

    /// <summary>IssueStart-&lt;n&gt; shows (states none, creating, waiting).</summary>
    public bool IsStartShown => throw new NotImplementedException();

    /// <summary>開工作 can be pressed (state none and Claude Code found).</summary>
    public bool CanStart => throw new NotImplementedException();

    /// <summary>開工作 or 建立中….</summary>
    public string StartText => throw new NotImplementedException();

    /// <summary>IssueRetry-&lt;n&gt; shows (state failed).</summary>
    public bool IsRetryShown => throw new NotImplementedException();

    /// <summary>IssueWorkspace-&lt;n&gt; shows (state working).</summary>
    public bool IsWorkspaceShown => throw new NotImplementedException();

    /// <summary>IssueChat-&lt;n&gt; shows (states waiting and failed).</summary>
    public bool IsChatShown => throw new NotImplementedException();
}

/// <summary>A label chip: <see cref="AutomationId"/> is IssueLabel-&lt;n&gt;-&lt;label with blanks as -&gt;.</summary>
public sealed record IssueLabelViewModel(string Name, string AutomationId);
