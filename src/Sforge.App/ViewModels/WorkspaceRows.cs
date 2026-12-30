using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;

namespace Sforge.App.ViewModels;

/// <summary>A state group of the list: its key (waiting, paused, running, idle), title, count, and rows from top to bottom.</summary>
public sealed record WorkspaceGroupViewModel(string Key, string Title, int Count, IReadOnlyList<WorkRowView> Items) : IListRow
{
    public string AutomationId => "WorkspaceGroup-" + Key;

    public string AccessibleName => $"{Title}, {Count}";

    /// <summary>等你: its header has the button to the next one.</summary>
    public bool IsWaiting => Key == "waiting";

    public IReadOnlyList<WorkspaceRowViewModel> Rows => [.. Items.OfType<WorkspaceRowViewModel>()];

    /// <summary>The new tasks, newest first (pending-row).</summary>
    public IReadOnlyList<PendingRowViewModel> PendingRows => [.. Items.OfType<PendingRowViewModel>()];
}

/// <summary>
/// The section of one repository of the open group: its header, and in <see cref="Groups"/> its rows that do not wait.
/// Those that wait stand above all sections (group-list-order decision); <see cref="StateText"/> says how many, or the one
/// line of a repository without work or that cannot be read.
/// </summary>
public sealed record WorkspaceRepositoryViewModel(string Key, string Path, string StateText, IReadOnlyList<WorkspaceGroupViewModel> Groups) : IListRow
{
    public string AutomationId => "WorkspaceRepo-" + Key;

    public string AccessibleName => Key;

    /// <summary>What a screen reader says of the header, which is a button.</summary>
    public string HeaderAccessibleName { get; init; } = Key;

    /// <summary>"目前" on the current repository; null on the others.</summary>
    public string? CurrentText { get; init; }

    /// <summary>"1 停下來了 · 2 執行中 · 4 閒置" of a collapsed section; null while its rows say it.</summary>
    public string? CountsText { get; init; }

    public bool IsCollapsed { get; init; }

    /// <summary>False for a repository that takes one line: there is nothing to collapse.</summary>
    public bool HasRows => Groups.Count > 0;

    /// <summary>True while its workspaces are read for the first time.</summary>
    public bool IsReading { get; init; }

    /// <summary>True when <see cref="StateText"/> says why the repository could not be read.</summary>
    public bool IsUnreadable { get; init; }

    /// <summary>The state with the folder of a repository that cannot be read, which has no room in the line.</summary>
    public string StateToolTip => IsUnreadable ? StateText + Environment.NewLine + Path : StateText;

    /// <summary>"編輯專案組 ›" or "到檢查頁 ›" of one that cannot be read (WorkspaceRepoFix-…); null otherwise.</summary>
    public string? FixText { get; init; }

    /// <summary>Why the last read failed while the rows of the one before still show (WorkspacesError-…); null otherwise.</summary>
    public string? ErrorText { get; init; }

    /// <summary>"再顯示 N 個閒置" (WorkspaceRepoMore-…); null while all show.</summary>
    public string? MoreText { get; init; }
}

/// <summary>The last line of a section with more idle rows than it shows.</summary>
public sealed record MoreRowsViewModel(WorkspaceRepositoryViewModel Section) : IListRow
{
    public string AutomationId => "WorkspaceRepoMoreRow-" + Section.Key;

    public string AccessibleName => Section.MoreText ?? string.Empty;
}

/// <summary>A repository to pick, by its name in the group.</summary>
public sealed record RepositoryChoice(string Key, string Path)
{
    /// <summary>The name with 目前 or 讀不到.</summary>
    public string Label { get; init; } = Key;

    /// <summary>False for one that cannot be read: nothing can start there.</summary>
    public bool CanStart { get; init; } = true;

    /// <summary>The repositories of the group, with how they stand now.</summary>
    internal static List<RepositoryChoice> Of(HubState state, RepositoryGroup group, IFileSystem files, Localizer localizer) =>
        GroupRepository.Of(state, group, files).ConvertAll(p => new RepositoryChoice(p.Key, p.Path)
        {
            Label = p.IsUnreadable ? localizer.Format("home.unreadable", p.Key)
                : p.IsCurrent ? localizer.Format("home.current", p.Key)
                : p.Key,
            CanStart = !p.IsUnreadable,
        });

    // The combo box and UI Automation show it.
    public override string ToString() => Label;
}

/// <summary>The row of a workspace.</summary>
public sealed record WorkspaceRowViewModel(string Id, string Type, bool ShowTerminal, string TerminalText, string PhaseText) : WorkRowView
{
    /// <summary>The row of the new task that created the workspace, which this one took the place of; null without one.</summary>
    public string? FormerAutomationId => NewTask is { } task ? "PendingRow-" + Key[..^Id.Length] + task.ToString("D") : null;

    /// <summary>The session of that new task.</summary>
    public Guid? NewTask { get; init; }

    /// <summary>True when the workspace's app session ended on its own.</summary>
    public bool IsFailed => StateKey == "failed";

    public override string AutomationId => "WorkspaceRow-" + Key;

    public override string TitleAutomationId => "WorkspaceTitle-" + Key;

    public override string? OpenAutomationId => "WorkspaceOpen-" + Key;

    protected override string? Name => Id;

    protected override string? About => string.Join(" · ", new[] { Type, PhaseText, TimeText, ShowTerminal ? TerminalText : null }.Where(t => !string.IsNullOrEmpty(t)));
}

/// <summary>
/// A new task whose chat has not linked to a workspace yet (pending-row): its state is running (正在建立工作區…), failed (claude
/// did not start), waiting (a prompt), paused (the agent answered without a workspace) or idle (that was dismissed, or the
/// turn was stopped). The title is the first line of the request, <see cref="Request"/> all of it.
/// </summary>
public sealed record PendingRowViewModel(Guid SessionId, string Request) : WorkRowView
{
    /// <summary>True when the row can be removed (all but a running one).</summary>
    public bool CanRemove => StateKey != "running";

    public override string AutomationId => "PendingRow-" + Key;

    public override string TitleAutomationId => "PendingTitle-" + Key;

    public override string ReasonAutomationId => "PendingStatus-" + Key;

    public override string StateAutomationId => "PendingState-" + Key;

    public override string ChatAutomationId => "PendingChat-" + Key;

    protected override string? Name => Request == Title ? null : Request;
}

/// <summary>A chat without a workspace that waits (group-list-order, single-repo-chats decisions).</summary>
public sealed record WaitingChatRowViewModel(Guid SessionId) : WorkRowView
{
    public override string AutomationId => "WorkspaceChatRow-" + Key;

    public override string TitleAutomationId => "WorkspaceTitle-" + Key;
}

/// <summary>A closing-day group of 已結束: key today, yesterday, week, or yyyy-MM; its title, count and rows.</summary>
public sealed record FinishedGroupViewModel(string Key, string Title, int Count, IReadOnlyList<FinishedRowViewModel> Rows) : IListRow
{
    public string AutomationId => $"WorkspaceGroup-{Key}";

    public string AccessibleName => $"{Title}, {Count}";
}

/// <summary>
/// One finished workshop of 已結束. <see cref="ResultKey"/> is merged, released or abandoned; <see cref="ReasonText"/>
/// "原因：…" only for an abandoned one with a reason; <see cref="PrText"/> "#n", "!n" or "PR/MR" and <see cref="PrUrl"/> only with a link;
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
    string? DurationText) : IOpenableRow
{
    /// <inheritdoc/>
    public RightSideKind Shows { get; init; }

    /// <summary>What the AutomationIds of the row end in: the id, and in a group "&lt;repo&gt;-&lt;id&gt;".</summary>
    public string Key { get; init; } = Id;

    /// <summary>"sforge · ✓ 已合併 · 05:58".</summary>
    public string StateLine => string.Join(" · ", new[] { RepositoryText, $"{ResultGlyph} {ResultText}", ClosedText }.OfType<string>());

    /// <summary>The rest of the row, and all of what the narrow list cuts.</summary>
    public string ToolTipText => string.Join(Environment.NewLine, new[] { Title, Id, ReasonText, string.Join(" · ", new[] { Type, PrText, DurationText }.OfType<string>()) }.OfType<string>());

    /// <summary>The name of the row's repository; null without a group.</summary>
    public string? RepositoryText { get; init; }

    /// <summary>The folder of the row's repository in a group; null without one.</summary>
    public string? Repository { get; init; }

    /// <summary>✓ for merged and released, ✕ for abandoned: the result never rests on color alone.</summary>
    public string ResultGlyph => ResultKey == "abandoned" ? "✕" : "✓";

    /// <summary>True for merged and released (ok green); false for abandoned (muted gray).</summary>
    public bool IsSuccess => ResultKey != "abandoned";

    public string AutomationId => $"FinishedRow-{Key}";

    public string AccessibleName => $"{Title}, {StateLine}";
}
