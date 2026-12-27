using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Hub;

/// <summary>
/// What the agent of a workspace is doing, for every screen that shows a workspace's state (one-status decision).
/// <see cref="IsTerminal"/> is true when it is an agent the app did not start; <see cref="At"/> is when it was last
/// active, null when no agent ever was.
/// </summary>
public sealed record WorkspaceStatus(SessionActivity Activity, bool IsTerminal, DateTimeOffset? At)
{
    /// <summary>
    /// The background subagents that make the workspace <see cref="SessionActivity.Working"/> while its agent itself is
    /// idle, oldest first; empty otherwise (banner-layout decision).
    /// </summary>
    public IReadOnlyList<RunningSubagent> Subagents { get; init; } = [];

    /// <summary>
    /// The lead's own background commands that make the workspace <see cref="SessionActivity.Working"/> while its agent
    /// itself is idle, oldest first; empty otherwise (endless-command decision).
    /// </summary>
    public IReadOnlyList<BackgroundCommand> Commands { get; init; } = [];

    /// <summary>The app's chat of another workspace whose state this is, while it works here; null otherwise (visiting-agent-label).</summary>
    public Guid? VisitorId { get; init; }

    /// <summary>
    /// The app's agent while it works, waits or has failed, otherwise the terminal's; a terminal's that waits comes before
    /// the app's that works, because only the waiting one needs the developer (both-active decision). After both comes the
    /// app's chat of another workspace that works or waits here (visiting-agent-label). When no agent runs a turn,
    /// background subagents that still run make the workspace work, and the commands of the app's agent: the app's, then
    /// the terminal's (banner-layout, endless-command decisions).
    /// </summary>
    public static WorkspaceStatus Of(HubState state, WorkspaceInfo workspace)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(workspace);
        var session = WorkspaceSessions.Find(state, workspace.Id);
        DateTimeOffset? last = session is null ? null : WorkspaceSessions.LastActivityAt(state, session);
        var activity = session is null ? SessionActivity.None : WorkspaceSessions.TurnActivityOf(state, session);
        var terminal = WorkspaceSessions.TerminalAgentOf(state, workspace);
        if (activity is SessionActivity.Waiting or SessionActivity.Failed
            || (activity is SessionActivity.Working && terminal?.Activity != AgentActivity.Waiting))
        {
            return new(activity, false, last);
        }

        switch (terminal?.Activity)
        {
            case AgentActivity.Running:
                return new(SessionActivity.Working, true, terminal.At);
            case AgentActivity.Waiting:
                return new(SessionActivity.Waiting, true, terminal.At);
        }

        var visitor = WorkspaceSessions.VisitorOf(state, workspace);
        if (visitor is not null && WorkspaceSessions.TurnActivityOf(state, visitor) is var visiting and (SessionActivity.Working or SessionActivity.Waiting))
        {
            return new(visiting, false, WorkspaceSessions.LastActivityAt(state, visitor)) { VisitorId = visitor.SessionId };
        }

        if (session is not null && state.Transcripts.GetValueOrDefault(session.SessionId) is { Subagents: var own, Commands: var commands }
            && own.Count + commands.Count > 0)
        {
            return new(SessionActivity.Working, false, last) { Subagents = own, Commands = commands };
        }

        if (WorkspaceSessions.TerminalSubagentsOf(state, workspace) is { Count: > 0 } terminals)
        {
            return new(SessionActivity.Working, true, terminal?.At) { Subagents = terminals };
        }

        // Nobody is at work: the state is the last one's (idle-mark). A claude of the app also writes idle when the app
        // sees no activity of it, as at its start. The sessions show whose idle is the newest; without them an idle list
        // never is a terminal's while a claude of the app runs.
        var isTerminal = terminal?.At is { } at
            && (workspace.Sessions is { } sessions
                ? (last is null || at > last) && at == sessions.Max(s => s.UpdatedAt)
                : session is not { State: AgentSessionState.Running });
        // Without either, only a chat of another workspace was here: the list has its time.
        return new(SessionActivity.Idle, isTerminal, isTerminal ? terminal!.At : last ?? workspace.Sessions?.Max(s => s.UpdatedAt));
    }
}
