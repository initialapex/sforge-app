using Sforge.App.Core.Hub;

namespace Sforge.App.ViewModels;

/// <summary>
/// The repository that an action, an item or a page belongs to. Ctrl+1 to 9 may make another one of the group the
/// current one while an action awaits, so the action takes its home when it starts (<see cref="Of"/>), names it to
/// every service and hub input, and changes a page afterwards only while <see cref="IsCurrent"/>.
/// </summary>
/// <param name="Repository">Null only while no repository is open: the current one then.</param>
internal sealed record RepositoryHome(ForgeHub Hub, string? Repository)
{
    /// <summary>The repository that is the current one now.</summary>
    public static RepositoryHome Of(ForgeHub hub) => new(hub, hub.State.RepositoryPath);

    /// <summary>True while it is the current repository.</summary>
    public bool IsCurrent => IsCurrentIn(Hub.State);

    /// <summary>The snapshot as this repository sees it; null when the hub does not hold it any more.</summary>
    public HubState? State => In(Hub.State);

    public HubState? In(HubState state) => Repository is null ? state : state.In(Repository);

    public bool IsCurrentIn(HubState state) => Repository is null || RepositoryPaths.Same(Repository, state.RepositoryPath);

    /// <summary>send-beside-terminal: whose agent works or waits in the workspace beside the one a message would start.</summary>
    public OtherAgent OtherAgentActiveIn(string workspaceId) =>
        State is { } state ? WorkspaceSessions.OtherAgentActiveIn(state, workspaceId) : OtherAgent.None;
}
