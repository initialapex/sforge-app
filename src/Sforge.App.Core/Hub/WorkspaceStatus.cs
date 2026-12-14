namespace Sforge.App.Core.Hub;

/// <summary>
/// What the agent of a workspace is doing, for every screen that shows a workspace's state (one-status decision).
/// <see cref="IsTerminal"/> is true when it is an agent the app did not start; <see cref="At"/> is when it was last
/// active, null when no agent ever was.
/// </summary>
public sealed record WorkspaceStatus(SessionActivity Activity, bool IsTerminal, DateTimeOffset? At)
{
    /// <summary>The app's agent while it works, waits or has failed; otherwise the terminal's (both-agents decision).</summary>
    public static WorkspaceStatus Of(HubState state, WorkspaceInfo workspace)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(workspace);
        var session = WorkspaceSessions.Find(state, workspace.Id);
        DateTimeOffset? last = session is null ? null : WorkspaceSessions.LastActivityAt(state, session);
        var activity = WorkspaceSessions.ActivityOf(state, workspace.Id);
        if (activity is SessionActivity.Working or SessionActivity.Waiting or SessionActivity.Failed)
        {
            return new(activity, false, last);
        }

        switch (WorkspaceSessions.TerminalActivity(state, workspace))
        {
            case AgentActivity.Running:
                return new(SessionActivity.Working, true, workspace.ActivityUpdatedAt);
            case AgentActivity.Waiting:
                return new(SessionActivity.Waiting, true, workspace.ActivityUpdatedAt);
        }

        // Nobody is at work: the state is the last one's. A claude of the app writes idle when it starts, before any
        // activity the app sees, so while one runs an idle list never is a terminal's.
        var isTerminal = workspace.ActivityUpdatedAt is not null
            && session is not { State: AgentSessionState.Running }
            && WorkspaceSessions.IsListOfTerminal(state, workspace);
        return new(SessionActivity.Idle, isTerminal, isTerminal ? workspace.ActivityUpdatedAt : last);
    }
}
