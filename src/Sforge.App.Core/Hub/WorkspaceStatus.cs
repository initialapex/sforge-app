namespace Sforge.App.Core.Hub;

/// <summary>
/// What the agent of a workspace is doing, for every screen that shows a workspace's state (one-status decision).
/// <see cref="IsTerminal"/> is true when it is an agent the app did not start; <see cref="At"/> is when it was last
/// active, null when no agent ever was.
/// </summary>
public sealed record WorkspaceStatus(SessionActivity Activity, bool IsTerminal, DateTimeOffset? At)
{
    public static WorkspaceStatus Of(HubState state, WorkspaceInfo workspace) => throw new NotImplementedException();
}
