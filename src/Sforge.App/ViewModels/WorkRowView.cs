namespace Sforge.App.ViewModels;

/// <summary>A row of the list, which is derived again on every change; <see cref="AutomationId"/> tells it apart across them.</summary>
public interface IListRow
{
    string AutomationId { get; }

    /// <summary>What a screen reader says of the row.</summary>
    string AccessibleName { get; }
}

/// <summary>A row that opens something beside the list, with a click or Enter.</summary>
public interface IOpenableRow : IListRow
{
    /// <summary>What stands beside the list when it is the row's: then the row is the selected one.</summary>
    RightSideKind Shows { get; }
}

/// <summary>
/// A row of 進行中: a workspace, a new task without one yet, or a chat without a workspace that waits. It has at most three
/// lines: the title, why it waits, and its state with the time (screen-design decision). Everything else is in its tooltip.
/// </summary>
public abstract record WorkRowView : IOpenableRow
{
    /// <summary>What the AutomationIds of the row end in: the id, and in a group "&lt;repo&gt;-&lt;id&gt;".</summary>
    public required string Key { get; init; }

    public required string Title { get; init; }

    /// <summary>The folder of the row's repository.</summary>
    public string? Repository { get; init; }

    /// <summary>The name of the repository, on the rows that stand apart from it; null without a group.</summary>
    public string? RepositoryName { get; init; }

    /// <summary>What a click opens: what waits, where it is handled (row-target).</summary>
    public required OpenTarget Target { get; init; }

    /// <summary>What 對話 opens.</summary>
    public required OpenTarget ChatTarget { get; init; }

    /// <summary>waiting, failed, close, paused, running, or idle: the color of the row, its mark and its dot.</summary>
    public string StateKey { get; init; } = "idle";

    public string StateText { get; init; } = string.Empty;

    /// <summary>True when the row waits for the developer: it is tinted and says why.</summary>
    public bool IsWaiting { get; init; }

    /// <summary>The most urgent matter, or that the agent stopped; null when neither is.</summary>
    public string? ReasonText { get; init; }

    /// <summary>The reason is an answer that did not reach the agent.</summary>
    public bool HasSendError { get; init; }

    /// <summary>有草稿: something was typed or picked for the row and not sent; null otherwise.</summary>
    public string? DraftText { get; init; }

    /// <summary>"另有 …", and answers that the agent did not take; null without either.</summary>
    public string? OtherText { get; init; }

    /// <summary>The last line of what the agent said when it stopped, or its usage limit; null otherwise (paused-in-lists decision).</summary>
    public string? LastText { get; init; }

    /// <summary>"已等 …" while the row waits, else when its agent did something last; null when nobody knows.</summary>
    public string? TimeText { get; init; }

    /// <summary>The time as short as the narrow list needs it: "12 分", "剛剛".</summary>
    public string? ShortTimeText { get; init; }

    /// <summary>The countdown of an answer picked in the row's workspace, with 復原; null when none runs (undo-on-leave).</summary>
    public CountdownViewModel? Countdown { get; init; }

    /// <inheritdoc/>
    public RightSideKind Shows { get; init; }

    /// <summary>What the hub holds of the row.</summary>
    internal (Core.Hub.WorkRow Row, Core.Hub.HubState State) Origin { get; init; }

    /// <summary>The second line: what the agent said when it stopped, for the third one says that it did.</summary>
    public string? ReasonLine => StateKey == "paused" && LastText is not null ? LastText : ReasonText;

    /// <summary>The third line: "12 分 · repo" of a row that waits, else "執行中 · 剛剛".</summary>
    public string StateLine => string.Join(" · ", new[]
    {
        IsWaiting && StateKey != "close" && Countdown is null && (ShortTimeText ?? RepositoryName) is not null ? null : StateText,
        StateKey == "close" || Countdown is not null ? null : ShortTimeText,
        IsWaiting ? RepositoryName : null,
    }.Where(t => !string.IsNullOrEmpty(t)));

    /// <summary>The rest of the row, and all of what the narrow list cuts.</summary>
    public string ToolTipText => string.Join(Environment.NewLine, new[] { Title, Name, RepositoryName, ReasonText, OtherText, LastText, About }.Where(t => !string.IsNullOrEmpty(t)));

    public string AccessibleName => string.Join(", ", new[] { Title, ReasonLine, StateLine }.Where(t => !string.IsNullOrEmpty(t)));

    public abstract string AutomationId { get; }

    public abstract string TitleAutomationId { get; }

    public virtual string ReasonAutomationId => "WorkspaceReason-" + Key;

    public virtual string StateAutomationId => "WorkspaceState-" + Key;

    public string DraftAutomationId => "WorkspaceDraft-" + Key;

    public string UndoAutomationId => "WorkspaceUndo-" + Key;

    /// <summary>開啟, only of a workspace: a chat has no content besides itself.</summary>
    public virtual string? OpenAutomationId => null;

    public virtual string ChatAutomationId => "WorkspaceChat-" + Key;

    /// <summary>The workspace's id; null of what has none.</summary>
    protected virtual string? Name => null;

    /// <summary>"feat · 驗證 4/6 · 已等 12 分鐘".</summary>
    protected virtual string? About => TimeText;
}
