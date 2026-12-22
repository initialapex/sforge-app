namespace Sforge.App.Core.Hub;

/// <summary>What a row of the work list stands for.</summary>
public enum WorkRowKind
{
    Workspace,

    /// <summary>A chat without a workspace that waits for the developer.</summary>
    Chat,

    /// <summary>A new task whose chat has not opened its workspace yet.</summary>
    NewTask,
}

/// <summary>
/// One row of the work list. <see cref="WorkspaceId"/> is set for a workspace, <see cref="SessionId"/> for the other
/// kinds. <see cref="Section"/> says how urgent the row is; null when nothing waits.
/// </summary>
public sealed record WorkRow(WorkRowKind Kind, string? WorkspaceId, Guid? SessionId, InboxSectionKey? Section, SessionActivity Activity)
{
    /// <summary>The most urgent thing that waits; null when nothing does, and for a new task that only answered.</summary>
    public InboxItem? Item { get; init; }

    /// <summary>What else waits in the same row, most urgent first.</summary>
    public IReadOnlyList<InboxItem> Others { get; init; } = [];

    public bool IsWaiting => Section is not null;
}

/// <summary>A row and the repository it belongs to.</summary>
public sealed record GroupWorkRow(string Repository, WorkRow Row);

/// <summary>
/// The one rule of what waits (one-waiting-rule): the rows of 總覽 and the workspaces page, the numbers of the rail and
/// the repository cards all come from here. A number is the count of the rows that wait.
/// </summary>
public static class WorkRows
{
    /// <summary>
    /// The rows of the current repository: the agent stopped, to decide, to check, ready to close, then working, then
    /// idle.
    /// </summary>
    public static IReadOnlyList<WorkRow> Of(HubState state) => throw new NotImplementedException();

    /// <summary>The same over a group; within one urgency the repositories are in <paramref name="order"/>.</summary>
    public static IReadOnlyList<GroupWorkRow> Of(HubState state, IReadOnlyList<string> order) => throw new NotImplementedException();
}
