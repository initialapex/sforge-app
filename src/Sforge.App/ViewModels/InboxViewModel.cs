using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The inbox (screen C, APP-15): what needs the developer, most urgent first, in the sections agent 停下來了, 要你決定,
/// 要你驗收 and 可以收尾. Items come from <see cref="InboxBuilder"/> over the hub snapshot; this ViewModel adds texts and
/// commands. A singleton that subscribes to the hub once, like the workspace list.
/// </summary>
public sealed partial class InboxViewModel : ObservableObject
{
    private readonly ForgeHub _hub;
    private readonly IAgentSessions _sessions;
    private readonly IWorkspaceCloser _closer;
    private readonly IClipboardService _clipboard;
    private readonly INotificationService _notifications;
    private readonly IFolderOpener _folders;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;

    public InboxViewModel(
        ForgeHub hub,
        IAgentSessions sessions,
        IWorkspaceCloser closer,
        IClipboardService clipboard,
        INotificationService notifications,
        IFolderOpener folders,
        Localizer localizer,
        TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _hub = hub;
        _sessions = sessions;
        _closer = closer;
        _clipboard = clipboard;
        _notifications = notifications;
        _folders = folders;
        _localizer = localizer;
        _time = time;
        Title = localizer.Get("nav.inbox");
    }

    /// <summary>收件匣.</summary>
    public string Title { get; }

    /// <summary>要你處理的事，最急的在最上面。處理完就會消失。</summary>
    public string Lead => throw new NotImplementedException();

    /// <summary>正在讀取…</summary>
    public string LoadingText => throw new NotImplementedException();

    /// <summary>沒有要你處理的事。agent 有需要時會出現在這裡。</summary>
    public string EmptyText => throw new NotImplementedException();

    /// <summary>The sections that have items, in the order stops, decide, verify, close.</summary>
    public ObservableCollection<InboxSectionViewModel> Sections { get; } = [];

    /// <summary>True while the repository is open but the first full read has not ended (no section shows).</summary>
    [ObservableProperty]
    private bool _isLoading;

    /// <summary>True when everything is read and nothing waits.</summary>
    [ObservableProperty]
    private bool _isEmpty;
}

/// <summary>
/// One section of the inbox: <see cref="Key"/> is stops, decide, verify, or close; <see cref="Count"/> counts each
/// decision card and every other item once.
/// </summary>
public sealed record InboxSectionViewModel(string Key, string Title, int Count, IReadOnlyList<InboxItemViewModel> Items);

/// <summary>An item of the inbox; <see cref="WorkspaceTitle"/> is plain text until the workspace detail page exists.</summary>
public abstract class InboxItemViewModel : ObservableObject
{
    public string? WorkspaceId { get; init; }

    public string? WorkspaceTitle { get; init; }

    /// <summary>"最後更新 …" or the item's own time; null when there is none.</summary>
    public string? TimeText { get; init; }
}

/// <summary>
/// A permission prompt of an app session. Risky: warning style, 仍要允許一次 then 拒絕… with deny the default; Normal:
/// 拒絕… then 允許一次 with allow the default (the default button is the last one).
/// </summary>
public sealed partial class PermissionItemViewModel : InboxItemViewModel
{
    public required string RequestId { get; init; }

    /// <summary>"有風險的指令，等你允許" or "等你允許".</summary>
    public required string KindText { get; init; }

    public bool IsWarning { get; init; }

    /// <summary>The command of a Bash or PowerShell call; otherwise the tool's input.</summary>
    public required string CommandText { get; init; }

    /// <summary>"sforge guard：&lt;reason&gt;", or null when guard gave none.</summary>
    public string? ReasonText { get; init; }

    public required string AllowLabel { get; init; }

    public required string DenyLabel { get; init; }

    public bool IsAllowDefault { get; init; }

    public bool IsDenyDefault { get; init; }

    public required string DenyPlaceholder { get; init; }

    public required string DenyCancelLabel { get; init; }

    public required string DenyConfirmLabel { get; init; }

    /// <summary>True while the reason box of 拒絕… is open.</summary>
    [ObservableProperty]
    private bool _isDenying;

    [ObservableProperty]
    private string _denyReason = string.Empty;

    [RelayCommand]
    private void Allow() => throw new NotImplementedException();

    [RelayCommand]
    private void Deny() => throw new NotImplementedException();

    [RelayCommand]
    private void DenyConfirm() => throw new NotImplementedException();

    [RelayCommand]
    private void DenyCancel() => throw new NotImplementedException();
}

/// <summary>An app session that ended on its own: 看記錄 shows its stderr tail under the item, 重新啟動 agent resumes it.</summary>
public sealed partial class FailedItemViewModel : InboxItemViewModel
{
    public required Guid SessionId { get; init; }

    /// <summary>執行失敗.</summary>
    public required string TitleText { get; init; }

    /// <summary>"agent 的工作階段意外結束（exit code N）。"</summary>
    public required string DetailText { get; init; }

    public bool IsWarning { get; init; }

    public required string LogLabel { get; init; }

    public required string RestartLabel { get; init; }

    public bool IsRestartDefault { get; init; }

    /// <summary>The stderr tail the session ended with.</summary>
    public string? LogText { get; init; }

    [ObservableProperty]
    private bool _isLogVisible;

    [RelayCommand]
    private void ToggleLog() => throw new NotImplementedException();

    [RelayCommand]
    private Task RestartAsync() => throw new NotImplementedException();
}

/// <summary>A workspace waiting in a terminal session; 開啟工作區資料夾 opens its worktree in File Explorer.</summary>
public sealed partial class TerminalItemViewModel : InboxItemViewModel
{
    /// <summary>agent 在終端機等你.</summary>
    public required string TitleText { get; init; }

    public required string Text { get; init; }

    public required string OpenFolderLabel { get; init; }

    [RelayCommand]
    private void OpenFolder() => throw new NotImplementedException();
}

/// <summary>The decision cards of one workspace, and the button that copies the picked answers as one message.</summary>
public sealed partial class DecisionGroupViewModel : InboxItemViewModel
{
    /// <summary>The workspace's phase, shown as a chip.</summary>
    public required string PhaseText { get; init; }

    /// <summary>"N 題等你決定".</summary>
    public required string CountText { get; init; }

    public required IReadOnlyList<DecisionCardViewModel> Cards { get; init; }

    /// <summary>The cards with an answer that counts (an option, or 其他 with text).</summary>
    public int AnsweredCount { get; init; }

    /// <summary>"複製回答（n）".</summary>
    public required string CopyLabel { get; init; }

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private void Copy() => throw new NotImplementedException();

    private bool CanCopy() => AnsweredCount > 0;
}

/// <summary>One Open entry of a workspace: the question, its options (建議 on the recommended one), 其他, and 理由.</summary>
public sealed partial class DecisionCardViewModel : ObservableObject
{
    public required string WorkspaceId { get; init; }

    public required string Slug { get; init; }

    public required string Question { get; init; }

    public required IReadOnlyList<CardOptionViewModel> Options { get; init; }

    /// <summary>其他.</summary>
    public required string OtherLabel { get; init; }

    /// <summary>"理由：…", or null when the entry has no why.</summary>
    public string? WhyText { get; init; }

    /// <summary>"已選，待複製" once an answer is picked; null otherwise.</summary>
    public string? PickedText { get; init; }

    /// <summary>Picking 其他 shows its text box; picking it sets the card's draft answer.</summary>
    [ObservableProperty]
    private bool _isOtherSelected;

    [ObservableProperty]
    private string _otherText = string.Empty;
}

/// <summary>One option of a decision card; checking it sets the card's draft answer.</summary>
public sealed partial class CardOptionViewModel : ObservableObject
{
    public required int Index { get; init; }

    public required string Text { get; init; }

    public bool IsRecommended { get; init; }

    /// <summary>建議.</summary>
    public required string RecommendText { get; init; }

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>A workspace with manual cases not passed at HEAD; no button until the detail page's 驗收 tab exists.</summary>
public sealed class VerifyItemViewModel : InboxItemViewModel
{
    /// <summary>"還有 N 個 case 要你手動檢查：&lt;ids&gt;".</summary>
    public required string Text { get; init; }

    public required IReadOnlyList<string> CaseIds { get; init; }
}

/// <summary>A merged workspace: 收尾 asks once, then runs <c>sforge close</c>; a failure stays on the item.</summary>
public sealed partial class CloseItemViewModel : InboxItemViewModel
{
    /// <summary>已合併 可以收尾.</summary>
    public required string TitleText { get; init; }

    /// <summary>"分支已合併進 &lt;base&gt;。收尾會執行 sforge close。"</summary>
    public required string Text { get; init; }

    public required string CloseLabel { get; init; }

    public required string ConfirmText { get; init; }

    public required string CancelLabel { get; init; }

    public required string ConfirmLabel { get; init; }

    /// <summary>True while the confirmation shows.</summary>
    [ObservableProperty]
    private bool _isConfirming;

    /// <summary>"無法收尾：…" after a failed close; null otherwise.</summary>
    [ObservableProperty]
    private string? _errorText;

    [RelayCommand]
    private void Close() => throw new NotImplementedException();

    [RelayCommand]
    private void Cancel() => throw new NotImplementedException();

    [RelayCommand]
    private Task ConfirmAsync() => throw new NotImplementedException();
}
