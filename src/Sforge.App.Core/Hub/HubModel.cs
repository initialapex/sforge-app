namespace Sforge.App.Core.Hub;

/// <summary>What the agents of a workspace are doing, as <c>sforge list</c> reports it (any other value reads as idle).</summary>
public enum AgentActivity
{
    Idle,
    Running,
    Waiting,
}

/// <summary>
/// One unfinished workspace of the opened repository. <see cref="ActivityUpdatedAt"/> is null when no session has
/// written its state yet.
/// </summary>
public sealed record WorkspaceInfo(
    string Id,
    string Title,
    string Type,
    string Phase,
    string Branch,
    string Path,
    AgentActivity Activity,
    DateTimeOffset? ActivityUpdatedAt);

/// <summary>
/// The app's shared state (hub-shape decision): one immutable snapshot that every screen reads. This task holds the
/// workspace slice only; later slices add their own fields.
/// </summary>
/// <param name="RepositoryPath">The opened repository, or null before one is opened.</param>
/// <param name="Workspaces">The workspaces in the order the CLI lists them.</param>
/// <param name="Loaded">True once a list of the opened repository has arrived.</param>
/// <param name="Refreshing">True from a list start until it is listed or fails.</param>
/// <param name="RefreshedAt">The time of the last list that succeeded.</param>
/// <param name="Error">The message of the last list when it failed; null after a list succeeds.</param>
public sealed record HubState(
    string? RepositoryPath,
    IReadOnlyList<WorkspaceInfo> Workspaces,
    bool Loaded,
    bool Refreshing,
    DateTimeOffset? RefreshedAt,
    string? Error)
{
    public static HubState Empty { get; } = new(null, [], false, false, null, null);
}

/// <summary>What one input changed, for subscribers that animate or update in place.</summary>
public abstract record HubChange;

public sealed record RepositoryChanged(string? Path) : HubChange;

public sealed record WorkspaceAdded(WorkspaceInfo Workspace) : HubChange;

public sealed record WorkspaceChanged(WorkspaceInfo Before, WorkspaceInfo After) : HubChange;

public sealed record WorkspaceRemoved(WorkspaceInfo Workspace) : HubChange;

/// <summary>Something a source tells the hub; each carries the time it happened (APP-24 records these later).</summary>
public abstract record HubInput(DateTimeOffset At);

public sealed record RepositoryOpened(string Path, DateTimeOffset At) : HubInput(At);

public sealed record ListStarted(DateTimeOffset At) : HubInput(At);

public sealed record WorkspacesListed(IReadOnlyList<WorkspaceInfo> Workspaces, DateTimeOffset At) : HubInput(At);

public sealed record ListFailed(string Message, DateTimeOffset At) : HubInput(At);

/// <summary>The new snapshot and what the input changed in it.</summary>
public sealed class HubChangedEventArgs(HubState state, IReadOnlyList<HubChange> changes) : EventArgs
{
    public HubState State { get; } = state;

    public IReadOnlyList<HubChange> Changes { get; } = changes;
}
