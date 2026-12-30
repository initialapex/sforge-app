using Sforge.App.Core.Hub;

namespace Sforge.App.ViewModels;

/// <summary>Whose agents the stage shows. A chat has no workspace yet, so it is read as one of its own.</summary>
internal sealed record StageSubject(HubState State, WorkspaceInfo Workspace, bool HasWorkspace)
{
    /// <summary>True for a new task whose workspace is not there yet (only-new-tasks-build decision).</summary>
    public bool IsBuilding { get; private init; }

    /// <summary>Null when there is no such workspace or chat.</summary>
    public static StageSubject? Of(HubState state, string? workspaceId, Guid? sessionId)
    {
        if (workspaceId is not null)
        {
            return state.Workspaces.FirstOrDefault(w => string.Equals(w.Id, workspaceId, StringComparison.Ordinal)) is { } workspace ? new(state, workspace, true) : null;
        }

        if (state.Sessions.FirstOrDefault(s => s.SessionId == sessionId) is not { } session)
        {
            return null;
        }

        var own = new WorkspaceInfo(session.SessionId.ToString("D"), session.Name, string.Empty, string.Empty, string.Empty, string.Empty, AgentActivity.Idle, null);
        return new(state with { Sessions = [session with { WorkspaceId = own.Id }] }, own, false) { IsBuilding = session.IsNewTask };
    }
}
