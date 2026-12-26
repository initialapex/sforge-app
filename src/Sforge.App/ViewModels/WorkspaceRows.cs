using Sforge.App.Core.Hub;

namespace Sforge.App.ViewModels;

/// <summary>A state group of the list: its key (waiting, paused, running, idle), title, count, and rows.</summary>
public sealed record WorkspaceGroupViewModel(string Key, string Title, int Count, IReadOnlyList<WorkspaceRowViewModel> Rows) : IListRow
{
    /// <summary>The name of the section's repository, which has the same groups as the others; null without a group.</summary>
    public string? Repository { get; init; }

    public string AutomationId => Repository is null ? $"WorkspaceGroup-{Key}" : $"WorkspaceGroup-{Repository}-{Key}";

    public string AccessibleName => Title;

    /// <summary>The new tasks shown above <see cref="Rows"/>, newest first (pending-row); <see cref="Count"/> counts them.</summary>
    public IReadOnlyList<PendingRowViewModel> PendingRows { get; init; } = [];
}

/// <summary>
/// The section of one repository of the open group: <see cref="StateText"/> "1 等你 · 2 執行中" also while it is
/// collapsed, <see cref="MessageText"/> the one line of a repository without work or that cannot be read, and
/// <see cref="Groups"/> its rows, the waiting ones first.
/// </summary>
public sealed record WorkspaceRepositoryViewModel(string Key, string Path, string StateText, string? MessageText, IReadOnlyList<WorkspaceGroupViewModel> Groups) : IListRow
{
    public string AutomationId => "WorkspaceRepo-" + Key;

    public string AccessibleName => Key;

    /// <summary>What a screen reader says of the header, which is a button.</summary>
    public string HeaderAccessibleName { get; init; } = Key;

    /// <summary>"目前" on the current repository; null on the others.</summary>
    public string? CurrentText { get; init; }

    /// <summary>"1 等你", in the color of what waits; null when nothing does.</summary>
    public string? WaitingText { get; init; }

    /// <summary>"1 停下來了 · 2 執行中 · 4 閒置"; null when there is none of them.</summary>
    public string? OtherCountsText { get; init; }

    public bool IsCollapsed { get; init; }

    /// <summary>False for a repository that takes one line: there is nothing to collapse.</summary>
    public bool HasRows => Groups.Count > 0;

    public bool IsExpanded => HasRows && !IsCollapsed;

    /// <summary>True while its workspaces are read for the first time.</summary>
    public bool IsReading { get; init; }

    /// <summary>True when <see cref="MessageText"/> says why the repository could not be read.</summary>
    public bool IsUnreadable { get; init; }

    /// <summary>"編輯專案組 ›" or "到檢查頁 ›" of one that cannot be read (WorkspaceRepoFix-…); null otherwise.</summary>
    public string? FixText { get; init; }

    /// <summary>Why the last read failed while the rows of the one before still show (WorkspacesError-…); null otherwise.</summary>
    public string? ErrorText { get; init; }

    /// <summary>"再顯示 N 個閒置" (WorkspaceRepoMore-…); null while all show.</summary>
    public string? MoreText { get; init; }
}

/// <summary>A repository to start a new task in, by its name in the group.</summary>
public sealed record RepositoryChoice(string Key, string Path)
{
    /// <summary>The name with 目前 or 讀不到.</summary>
    public string Label { get; init; } = Key;

    /// <summary>False for one that cannot be read: no task can start there.</summary>
    public bool CanStart { get; init; } = true;

    // The combo box and UI Automation show it.
    public override string ToString() => Label;
}

/// <summary>
/// One row of the list. <see cref="TimeText"/> is "已等 …" while the row waits, null when nobody knows since when; else
/// "最後更新 …" with the last activity of the agent whose state the row shows, null when none ever ran. <see cref="ShowTerminal"/> marks a row whose agent is a terminal's.
/// </summary>
public sealed record WorkspaceRowViewModel(
    string Id,
    string Title,
    string Type,
    bool ShowTerminal,
    string TerminalText,
    string PhaseText,
    IReadOnlyList<PhaseSegment> Segments,
    string? TimeText) : WorkRowView, IListRow
{
    /// <summary>What the AutomationIds of the row end in: the id, and in a group "&lt;repo&gt;-&lt;id&gt;".</summary>
    public string Key { get; init; } = Id;

    /// <summary>The folder of the row's repository, which every action passes on.</summary>
    public string? Repository { get; init; }

    /// <summary>What 開啟 and a click open: a row that waits opens where its most urgent matter is handled (row-target).</summary>
    public OverviewTarget? Target { get; init; }

    /// <summary>What is begun on the row is kept by it: two repositories may have the same id.</summary>
    public string ActionKey => $"{Repository}\n{Id}";

    /// <summary>True when the workspace's app session ended on its own.</summary>
    public bool IsFailed => StateKey == "failed";

    public string AutomationId => $"WorkspaceRow-{Key}";

    /// <summary>The button below the texts of the row, on a page whose rows expand.</summary>
    public string ToggleAutomationId => $"WorkspaceToggle-{Key}";

    /// <summary>What the hub holds of the row.</summary>
    internal (WorkRow Row, HubState State) Origin { get; init; }

    public string AccessibleName => LastText is null ? Title : string.Join(", ", Title, ReasonText, LastText);

    protected override string Page => "Workspace";

    protected override string Suffix => Key;
}

/// <summary>
/// A new task started from the workspaces page whose chat has not linked to a workspace yet (pending-row):
/// <see cref="StateKey"/> is running (正在建立工作區…), failed (claude did not start; 再試一次), waiting (a prompt), paused (the agent
/// answered without a workspace) or idle (that was dismissed, or the turn was stopped). <see cref="Title"/> is the first line of the request, <see cref="Request"/> all of it.
/// </summary>
public sealed record PendingRowViewModel(
    Guid SessionId,
    string Title,
    string Request,
    string StatusText,
    string StateKey,
    string StateText,
    string TimeText) : IListRow
{
    /// <summary>The folder of the repository where it was started.</summary>
    public string? Repository { get; init; }

    /// <summary>The last line of what the agent said when it stopped, or its usage limit; null otherwise (paused-in-lists decision).</summary>
    public string? LastText { get; init; }

    /// <summary>What the row shows of its expansion; null on a page whose rows only open.</summary>
    public RowInPlace? InPlace { get; init; }

    internal bool IsRunning => StateKey == "running";

    /// <summary>What the hub holds of the row.</summary>
    internal (WorkRow Row, HubState State) Origin { get; init; }

    public string ToggleAutomationId => $"WorkspaceToggle-{SessionId}";

    public string CardAutomationId => $"WorkspaceCard-{SessionId}";

    public string DraftAutomationId => $"WorkspaceDraft-{SessionId}";

    public string HandledAutomationId => $"WorkspaceHandled-{SessionId}";

    public string HandledNextAutomationId => $"WorkspaceHandledNext-{SessionId}";

    /// <summary>True when the row waits for the developer: it is tinted.</summary>
    public bool IsWaiting => StateKey is "waiting" or "failed";

    /// <summary>True when claude did not start: 再試一次 shows.</summary>
    public bool CanRetry => StateKey == "failed";

    /// <summary>True when the row can be removed (all but a running one).</summary>
    public bool CanRemove => StateKey != "running";

    public string AutomationId => $"PendingRow-{SessionId}";

    public string LastTextAutomationId => $"WorkspaceLastText-{SessionId}";

    public string AccessibleName => LastText is null ? Title : string.Join(", ", Title, StatusText, LastText);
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
    string? DurationText) : IListRow
{
    /// <summary>What the AutomationIds of the row end in: the id, and in a group "&lt;repo&gt;-&lt;id&gt;".</summary>
    public string Key { get; init; } = Id;

    /// <summary>The name of the row's repository (FinishedRepo-…); null without a group.</summary>
    public string? RepositoryText { get; init; }

    /// <summary>The folder of the row's repository in a group; null without one.</summary>
    public string? Repository { get; init; }

    /// <summary>✓ for merged and released, ✕ for abandoned: the result never rests on color alone.</summary>
    public string ResultGlyph => ResultKey == "abandoned" ? "✕" : "✓";

    /// <summary>True for merged and released (ok green); false for abandoned (muted gray).</summary>
    public bool IsSuccess => ResultKey != "abandoned";

    public string AutomationId => $"FinishedRow-{Key}";

    public string AccessibleName => Title;
}
