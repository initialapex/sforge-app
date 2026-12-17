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
    private readonly ForgeHub _hub;
    private readonly IWorkspaceAbandoner _abandoner;
    private readonly IAgentSessions _sessions;
    private readonly INavigationService _navigation;
    private readonly INotificationService _notifications;
    private readonly Localizer _localizer;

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
        _hub = hub;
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

    /// <summary>"另有 N 個檔案的修改還沒 commit，也會遺失。" when N &gt; 0 (DetailAbandonUncommitted).</summary>
    [ObservableProperty]
    private string? _uncommittedText;

    /// <summary>The read failure with its message (DetailAbandonReadError).</summary>
    [ObservableProperty]
    private string? _readErrorText;

    /// <summary>True when 重試 shows: after a failed read (DetailAbandonRetry).</summary>
    [ObservableProperty]
    private bool _canRetry;

    /// <summary>The app's agent session of the workspace is stopped first (DetailAbandonAgentNote).</summary>
    [ObservableProperty]
    private string? _agentNoteText;

    /// <summary>A terminal's agent works or waits in the workspace (DetailAbandonTerminalWarning).</summary>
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
    private bool _isBusy;

    /// <summary>"正在放棄…" while the abandon runs (DetailAbandonBusy).</summary>
    [ObservableProperty]
    private string? _busyText;

    /// <summary>Reads what would be lost: one preview of the abandoner, and the agents of the workspace from the hub.</summary>
    public Task ReadAsync() => throw new NotImplementedException();

    /// <summary>重試 after a failed read.</summary>
    [RelayCommand]
    private Task RetryAsync() => Task.CompletedTask;

    /// <summary>放棄工作區: ends the app's session of the workspace, then abandons it.</summary>
    [RelayCommand]
    private Task ConfirmAsync() => Task.CompletedTask;

    /// <summary>取消: closes the dialog without running anything.</summary>
    [RelayCommand]
    private void Cancel()
    {
    }
}
