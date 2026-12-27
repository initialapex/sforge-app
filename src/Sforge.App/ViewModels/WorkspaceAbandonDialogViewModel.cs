using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The confirmation of 放棄 on the workspace detail page (abandon-mockup, DetailAbandonDialog): it reads what would be
/// lost (<see cref="ReadAsync"/>), shows the agent notes, takes an optional reason, and runs the abandon. A text that
/// is not shown in the current state is null.
/// </summary>
public sealed partial class WorkspaceAbandonDialogViewModel : ObservableObject
{
    private readonly string _workspaceId;

    // Fixed when the dialog opens: the abandon deletes a worktree and a branch, and another repository of the group may
    // have a workspace of the same id.
    private readonly RepositoryHome _home;
    private readonly IWorkspaceAbandoner _abandoner;
    private readonly IAgentSessions _sessions;
    private readonly INavigationService _navigation;
    private readonly INotificationService _notifications;
    private readonly Localizer _localizer;

    // What the last read found; null while it runs or after it failed, so 放棄工作區 stays disabled (abandon-read-failure).
    private AbandonPreview? _preview;
    private bool _isReading;
    private string _title;

    public WorkspaceAbandonDialogViewModel(
        string workspaceId,
        ForgeHub hub,
        IWorkspaceAbandoner abandoner,
        IAgentSessions sessions,
        INavigationService navigation,
        INotificationService notifications,
        Localizer localizer)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        ArgumentNullException.ThrowIfNull(localizer);
        _workspaceId = workspaceId;
        _home = RepositoryHome.Of(hub);
        _abandoner = abandoner;
        _sessions = sessions;
        _navigation = navigation;
        _notifications = notifications;
        _localizer = localizer;

        Text = localizer.Get("detail.abandon.text");
        ReasonLabel = localizer.Get("detail.abandon.reason");
        ReasonHelpText = localizer.Get("detail.abandon.reasonHelp");
        CancelText = localizer.Get("detail.abandon.cancel");
        RetryText = localizer.Get("detail.abandon.retry");
        ConfirmText = localizer.Get("detail.abandon.confirm");
        _title = hub.State.Workspaces.FirstOrDefault(w => string.Equals(w.Id, workspaceId, StringComparison.Ordinal))?.Title ?? workspaceId;
        TitleText = localizer.Format("detail.abandon.title", _title);
    }

    /// <summary>The workspace this dialog abandons.</summary>
    public string WorkspaceId => _workspaceId;

    /// <summary>What is deleted, and that it cannot be undone.</summary>
    public string Text { get; }

    public string ReasonLabel { get; }

    public string ReasonHelpText { get; }

    public string CancelText { get; }

    public string RetryText { get; }

    public string ConfirmText { get; }

    /// <summary>放棄「&lt;title&gt;」？ (DetailAbandonTitle).</summary>
    [ObservableProperty]
    private string _titleText = string.Empty;

    /// <summary>True until the dialog closes (取消, or after a successful abandon).</summary>
    [ObservableProperty]
    private bool _isOpen = true;

    /// <summary>"正在檢查會遺失哪些 commit…" while the preview runs (DetailAbandonReading).</summary>
    [ObservableProperty]
    private string? _readingText;

    /// <summary>"沒有會遺失的 commit：…" when the preview lists none (DetailAbandonNoCommits).</summary>
    [ObservableProperty]
    private string? _noCommitsText;

    /// <summary>"會遺失 N 個 commit" when the preview lists some (DetailAbandonCommitCount).</summary>
    [ObservableProperty]
    private string? _commitCountText;

    /// <summary>The lost commits, "sha subject" each (DetailAbandonCommit-&lt;n&gt;).</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _commits = [];

    /// <summary>The lost commits as the dialog draws them: line n from 1, short sha and subject.</summary>
    [ObservableProperty]
    private IReadOnlyList<AbandonCommitLine> _commitLines = [];

    /// <summary>"另有 N 個檔案的修改還沒 commit，也會遺失。" when N &gt; 0 (DetailAbandonUncommitted).</summary>
    [ObservableProperty]
    private string? _uncommittedText;

    /// <summary>The read failure with its message (DetailAbandonReadError).</summary>
    [ObservableProperty]
    private string? _readErrorText;

    /// <summary>True when 重試 shows: after a failed read (DetailAbandonRetry).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand))]
    private bool _canRetry;

    /// <summary>The app's agent session of the workspace is stopped first (DetailAbandonAgentNote).</summary>
    [ObservableProperty]
    private string? _agentNoteText;

    /// <summary>A terminal's agent, or the app's chat of another workspace, works or waits in the workspace (DetailAbandonTerminalWarning).</summary>
    [ObservableProperty]
    private string? _terminalWarningText;

    /// <summary>The optional reason (DetailAbandonReason); kept after a failed abandon.</summary>
    [ObservableProperty]
    private string _reason = string.Empty;

    /// <summary>"無法放棄：…" after a failed abandon (DetailAbandonError).</summary>
    [ObservableProperty]
    private string? _errorText;

    /// <summary>True while the abandon runs: every input and button is disabled and 取消 does nothing.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand), nameof(CancelCommand), nameof(RetryCommand))]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool _isBusy;

    /// <summary>"正在放棄…" while the abandon runs (DetailAbandonBusy).</summary>
    [ObservableProperty]
    private string? _busyText;

    /// <summary>False while the abandon runs: the reason box is read-only then.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>Reads what would be lost: one preview of the abandoner, and the agents of the workspace from the hub.</summary>
    public async Task ReadAsync()
    {
        var state = _home.State;
        var workspace = state?.Workspaces.FirstOrDefault(w => string.Equals(w.Id, _workspaceId, StringComparison.Ordinal));
        if (workspace is not null)
        {
            _title = workspace.Title;
            TitleText = _localizer.Format("detail.abandon.title", _title);
        }

        AgentNoteText = state is not null && WorkspaceSessions.Find(state, _workspaceId) is { State: AgentSessionState.Running }
            ? _localizer.Get("detail.abandon.agentNote")
            : null;
        TerminalWarningText = state is null || workspace is null ? null : OtherAgentWarning(state, workspace);
        var baseBranch = state?.Details.GetValueOrDefault(_workspaceId)?.Req?.Frontmatter.GetValueOrDefault("base");

        SetReading(true);
        AbandonPreviewResult result;
        try
        {
            result = workspace is null
                ? new AbandonPreviewResult(null, _localizer.Get("wsDetail.gone"))
                : await _abandoner.PreviewAsync(_home.Repository, _workspaceId, workspace.Path).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            // No repository open, or the exe vanished: the developer sees why and can retry.
            result = new AbandonPreviewResult(null, ex.Message);
        }

        Show(result, baseBranch);
    }

    // Abandoning stops the workspace's own session only; any other agent in the folder is the developer's to stop.
    private string? OtherAgentWarning(HubState state, WorkspaceInfo workspace) => WorkspaceSessions.TerminalAgentOf(state, workspace)?.Activity switch
    {
        AgentActivity.Running => _localizer.Get("detail.abandon.terminalWorking"),
        AgentActivity.Waiting => _localizer.Get("detail.abandon.terminalWaiting"),
        _ => WorkspaceSessions.VisitorOf(state, workspace) is not { } visitor ? null : WorkspaceSessions.TurnActivityOf(state, visitor) switch
        {
            SessionActivity.Working => _localizer.Get("detail.abandon.visitorWorking"),
            SessionActivity.Waiting => _localizer.Get("detail.abandon.visitorWaiting"),
            _ => null,
        },
    };

    /// <summary>重試 after a failed read.</summary>
    [RelayCommand(CanExecute = nameof(CanRetryRead))]
    private Task RetryAsync() => ReadAsync();

    /// <summary>放棄工作區: ends the app's session of the workspace, then abandons it.</summary>
    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task ConfirmAsync()
    {
        ErrorText = null;
        BusyText = _localizer.Get(string.IsNullOrWhiteSpace(Reason) ? "detail.abandon.busyNoReason" : "detail.abandon.busy");
        IsBusy = true;
        string? error;
        try
        {
            // The app's claude holds the worktree as its folder; Windows refuses the delete while it runs (abandon-running-agent).
            await _sessions.EndWorkspaceSessionAsync(_home.Repository, _workspaceId).ConfigureAwait(true);
            error = await _abandoner.AbandonAsync(_home.Repository, _workspaceId, Reason).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            error = ex.Message;
        }

        IsBusy = false;
        BusyText = null;
        if (error is not null)
        {
            ErrorText = _localizer.Format("detail.abandon.error", error.Trim().TrimEnd('.', '。'));
            return;
        }

        IsDone = true;
        IsOpen = false;
        if (_home.IsCurrent)
        {
            _navigation.NavigateTo<WorkspacesViewModel>();
        }

        _notifications.Show(_localizer.Format("detail.abandon.done", _title));
    }

    /// <summary>True once the workspace is deleted.</summary>
    public bool IsDone { get; private set; }

    /// <summary>取消: closes the dialog without running anything.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Cancel() => IsOpen = false;

    private bool CanConfirm() => _preview is not null && !_isReading && !IsBusy;

    private bool CanRetryRead() => CanRetry && !_isReading && !IsBusy;

    private void SetReading(bool reading)
    {
        _isReading = reading;
        if (reading)
        {
            _preview = null;
            ReadErrorText = NoCommitsText = CommitCountText = UncommittedText = null;
            Commits = [];
            CommitLines = [];
            CanRetry = false;
        }

        ReadingText = reading ? _localizer.Get("detail.abandon.reading") : null;
        ConfirmCommand.NotifyCanExecuteChanged();
        RetryCommand.NotifyCanExecuteChanged();
    }

    private void Show(AbandonPreviewResult result, string? baseBranch)
    {
        _preview = result.Preview;
        if (result.Preview is not { } preview)
        {
            ReadErrorText = _localizer.Format("detail.abandon.readError", (result.Error ?? string.Empty).Trim().TrimEnd('.', '。'));
            CanRetry = true;
        }
        else
        {
            var count = preview.LostCommits.Count;
            CommitCountText = count > 0 ? _localizer.Format("detail.abandon.commitCount", count) : null;
            NoCommitsText = count == 0
                ? _localizer.Format("detail.abandon.noCommits", string.IsNullOrWhiteSpace(baseBranch) ? _localizer.Get("inbox.close.baseUnknown") : baseBranch)
                : null;
            Commits = preview.LostCommits;
            CommitLines = [.. preview.LostCommits.Select((line, k) => AbandonCommitLine.Of(k + 1, line))];
            UncommittedText = preview.UncommittedFiles > 0 ? _localizer.Format("detail.abandon.uncommitted", preview.UncommittedFiles) : null;
        }

        SetReading(false);
    }
}

/// <summary>Line <see cref="Number"/> (from 1) of the lost commits: the short sha and the subject (DetailAbandonCommit-&lt;n&gt;).</summary>
public sealed record AbandonCommitLine(int Number, string Sha, string Subject, string Text)
{
    /// <summary>Splits the CLI's "sha subject" at its first space.</summary>
    public static AbandonCommitLine Of(int number, string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var space = line.IndexOf(' ', StringComparison.Ordinal);
        return space < 0
            ? new(number, line, string.Empty, line)
            : new(number, line[..space], line[(space + 1)..], line);
    }
}
