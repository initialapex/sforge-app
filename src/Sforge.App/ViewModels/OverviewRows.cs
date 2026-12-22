using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;

namespace Sforge.App.ViewModels;

/// <summary>What a click on the overview opens, after the app switched to <see cref="Repository"/>.</summary>
public abstract record OverviewTarget(string Repository);

/// <summary>The repository only; the page stays.</summary>
public sealed record RepositoryTarget(string Repository) : OverviewTarget(Repository);

/// <summary>The item in the repository's inbox; <see cref="SessionId"/> names it when it has no workspace.</summary>
public sealed record InboxTarget(string Repository, InboxSectionKey Section, string? WorkspaceId, Guid? SessionId) : OverviewTarget(Repository);

/// <summary>The workspace's detail page.</summary>
public sealed record WorkspaceTarget(string Repository, string WorkspaceId) : OverviewTarget(Repository);

/// <summary>The workspace's detail page at the tab where its most urgent matter is handled (row-target).</summary>
public sealed record DetailTarget(string Repository, string WorkspaceId, DetailTab Tab) : OverviewTarget(Repository);

/// <summary>The finished workshop, read-only.</summary>
public sealed record FinishedTarget(string Repository, string TaskId) : OverviewTarget(Repository);

/// <summary>The 對話 page with the session selected (row-target).</summary>
public sealed record ChatTarget(string Repository, Guid SessionId) : OverviewTarget(Repository);

/// <summary>The workspace's conversation in the chat panel (對話 of a row).</summary>
public sealed record WorkspaceChatTarget(string Repository, string WorkspaceId) : OverviewTarget(Repository);

/// <summary>The issue on the Issues page, selected.</summary>
public sealed record IssueTarget(string Repository, int Number) : OverviewTarget(Repository);

/// <summary>Shows a target on the page that handles it; the window calls it once the target's repository is the current one.</summary>
public interface IOverviewTargets
{
    void Show(OverviewTarget target);
}

/// <summary>What the overview's lists show; <see cref="AutomationId"/> tells a row apart across updates.</summary>
public interface IOverviewRow
{
    string AutomationId { get; }

    /// <summary>What a screen reader says of the row.</summary>
    string AccessibleName { get; }

    IRelayCommand OpenCommand { get; }
}

/// <summary>A repository's card. <see cref="Key"/> is its name, unique in the group, for the AutomationIds.</summary>
public sealed record OverviewRepository(
    string Key, string Path, bool IsCurrent, bool IsUnreadable, bool IsMissing, int WaitingCount, string StateText, string DetailText, IRelayCommand OpenCommand) : IOverviewRow
{
    public string AutomationId => "OverviewRepo-" + Key;

    public bool IsReading { get; init; }

    /// <summary>True when something waits: the state shows in the attention color.</summary>
    public bool IsWaiting { get; init; }

    /// <summary>"到檢查頁 ›" or "編輯專案組 ›" on a card that cannot be read: where a click goes; null otherwise.</summary>
    public string? GoToText { get; init; }

    public string ToolTipText { get; init; } = string.Empty;

    /// <summary>What a screen reader says of the card.</summary>
    public string AccessibleName => DetailText.Length > 0 ? $"{Key}, {StateText}, {DetailText}" : $"{Key}, {StateText}";
}

/// <summary>
/// A row of the work list: a workspace, a new task or a chat that waits (<see cref="Kind"/>). <see cref="Phase"/> is
/// "verify · 4/6", empty without a workspace.
/// </summary>
public sealed record OverviewWorkspace(
    string Repository, string Id, string AutomationId, string Title, string Phase, SessionActivity Activity, string StateText, string Ago, IRelayCommand OpenCommand) : IOverviewRow
{
    /// <summary>waiting, failed, close, running, or idle: the color of the row, its mark and its dot.</summary>
    public string StateKey { get; init; } = "idle";

    public IReadOnlyList<PhaseSegment> Segments { get; init; } = [];

    public WorkRowKind Kind { get; init; }

    /// <summary>The session of a chat or a new task; null for a workspace.</summary>
    public Guid? SessionId { get; init; }

    /// <summary>The repository's folder, which every action of the row passes on.</summary>
    public string RepositoryPath { get; init; } = string.Empty;

    /// <summary>對話 · 沒有工作區 or 新工作; null for a workspace.</summary>
    public string? KindText { get; init; }

    /// <summary>正在建立工作區… of a new task at work; null otherwise.</summary>
    public string? StatusText { get; init; }

    /// <summary>True when the row waits for the developer: it is tinted and says why (overview-list).</summary>
    public bool IsWaiting { get; init; }

    /// <summary>The most urgent matter (OverviewWorkspaceReason-…); null when nothing waits.</summary>
    public string? ReasonText { get; init; }

    /// <summary>"另有 …" (OverviewWorkspaceOther-…); null when nothing else waits.</summary>
    public string? OtherText { get; init; }

    public bool CanClose { get; init; }

    public bool CanRestart { get; init; }

    public bool CanDismiss { get; init; }

    /// <summary>The session that <see cref="CanRestart"/> and <see cref="CanDismiss"/> are about; null without a failure.</summary>
    public Guid? FailedSessionId { get; init; }

    public bool IsRestarting { get; init; }

    /// <summary>True between 收尾 and its answer: the row asks for the confirmation.</summary>
    public bool IsConfirmingClose { get; init; }

    /// <summary>True while the close runs: the strip stays and its buttons are off.</summary>
    public bool IsClosing { get; init; }

    /// <summary>確定收尾, or 收尾中… while the close runs.</summary>
    public string CloseConfirmLabel { get; init; } = string.Empty;

    /// <summary>無法收尾：…; null otherwise.</summary>
    public string? CloseError { get; init; }

    /// <summary>無法重新啟動 agent：…; null otherwise.</summary>
    public string? RestartError { get; init; }

    /// <summary>"開啟 PR #n ↗" or "開啟 MR !n ↗" while a PR / MR card waits; null otherwise.</summary>
    public string? OpenPrText { get; init; }

    public IRelayCommand? OpenPrCommand { get; init; }

    /// <summary>True when a button shows beside the text; the confirmation has its own line.</summary>
    public bool HasActions => (CanClose && !IsConfirmingClose) || CanRestart || CanDismiss || OpenPrText is not null;

    public bool CanRestartNow => !IsRestarting;

    public bool CanAnswerClose => !IsClosing;

    /// <summary>The title and the reason, which the row may cut.</summary>
    public string ToolTipText => ReasonText is null ? Title : Title + Environment.NewLine + ReasonText;

    public string ReasonAutomationId => $"Overview{NameOf(Kind)}Reason-{Suffix}";

    public string OtherAutomationId => $"Overview{NameOf(Kind)}Other-{Suffix}";

    public string CloseAutomationId => "OverviewClose-" + Suffix;

    public string CloseConfirmAutomationId => "OverviewCloseConfirm-" + Suffix;

    public string CloseCancelAutomationId => "OverviewCloseCancel-" + Suffix;

    public string CloseErrorAutomationId => "OverviewCloseError-" + Suffix;

    public string RestartAutomationId => "OverviewRestart-" + Suffix;

    public string RestartErrorAutomationId => "OverviewRestartError-" + Suffix;

    public string DismissAutomationId => "OverviewDismiss-" + Suffix;

    public string OpenPrAutomationId => "OverviewOpenPr-" + Suffix;

    /// <summary>What a screen reader says of the button: also whose PR / MR it opens.</summary>
    public string OpenPrAccessibleName => $"{OpenPrText}, {Title}";

    public string AccessibleName =>
        string.Join(", ", new[] { Title, Repository, KindText, Phase, StatusText, StateText, ReasonText, OtherText }.Where(t => !string.IsNullOrEmpty(t)));

    /// <summary>What the AutomationIds of the row and its parts name the kind.</summary>
    internal static string NameOf(WorkRowKind kind) => kind switch
    {
        WorkRowKind.Chat => "Chat",
        WorkRowKind.NewTask => "Pending",
        _ => "Workspace",
    };

    // "<repo>-<id>", also with the "-2" of a row that is listed twice.
    private string Suffix => AutomationId[$"Overview{NameOf(Kind)}-".Length..];
}

/// <summary>A row of Issues.</summary>
public sealed record OverviewIssue(
    string Repository, int Number, string AutomationId, string Title, string Ago, IRelayCommand OpenCommand) : IOverviewRow
{
    public string NumberText => "#" + Number;

    public string AccessibleName => $"{NumberText} {Title}, {Repository}";
}
