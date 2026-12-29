using Sforge.App.Core.Chat;
using Sforge.App.Core.Localization;

namespace Sforge.App.Core.Hub;

/// <summary>Stops one subagent or background command of a session of the app.</summary>
public interface IAgentTasks
{
    /// <summary>Throws <see cref="StopTaskException"/> when claude refuses, does not answer within 10 s, or does not run.</summary>
    Task StopTaskAsync(Guid sessionId, string taskId, CancellationToken cancellationToken = default);
}

/// <summary>What the developer can do about an agent that has been quiet for long (quiet-agent decision).</summary>
public sealed class AgentActions
{
    private readonly ForgeHub _hub;
    private readonly IAgentTasks _tasks;
    private readonly IRoleStopper _roles;
    private readonly IConversations _conversations;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;

    public AgentActions(ForgeHub hub, IAgentTasks tasks, IRoleStopper roles, IConversations conversations, Localizer localizer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(conversations);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(time);
        _hub = hub;
        _tasks = tasks;
        _roles = roles;
        _conversations = conversations;
        _localizer = localizer;
        _time = time;
    }

    /// <summary>
    /// True when the workspace's lead is the app's, so that a message reaches it: the app has one, and no lead works in a
    /// terminal while the app's claude does not run (one that is asleep counts as running). Without one nobody may be started only to hear a message.
    /// </summary>
    public static bool HasLead(HubState state, WorkspaceInfo workspace)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(workspace);
        return WorkspaceSessions.Find(state, workspace.Id) is { } session
            && (session.IsRunningOrAsleep
                || workspace.Sessions?.Any(s => s.Role is null or "lead"
                    && WorkspaceSessions.IsTerminals(state, workspace.Id, s)
                    && WorkspaceSessions.ActivityOf(state, s) != AgentActivity.Idle) != true);
    }

    /// <summary>請 lead 處理: sends the lead a message about the agent. Returns why it was not sent; null when it was.</summary>
    public Task<string?> AskLeadAsync(string workspaceId, StageAgent agent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agent);
        var quiet = _time.GetUtcNow() - (agent.LastActionAt ?? agent.StartedAt ?? _time.GetUtcNow());
        return TellLeadAsync(workspaceId, _localizer.Format("agentAct.ask", Named(agent), (int)quiet.TotalMinutes), cancellationToken);
    }

    /// <summary>
    /// 停止: stops the agent, and tells the app's lead when it was a role of the meeting room, because claude does not
    /// (role-stop-lead decision). Returns why it still runs, or that the lead does not know of the stop; null when all of
    /// it was done.
    /// </summary>
    public async Task<string?> StopAsync(string workspaceId, StageAgent agent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agent);
        try
        {
            if (agent.Kind == StageAgentKind.Role)
            {
                await _roles.StopAsync(agent.Id, cancellationToken).ConfigureAwait(true);
            }
            else
            {
                return await StopTaskAsync(workspaceId, agent, cancellationToken).ConfigureAwait(true);
            }
        }
        catch (StopTaskException e)
        {
            return _localizer.Format("agentAct.notStopped", e.Reason);
        }

        _hub.Apply(new ListedSessionStopped(agent.Id, _time.GetUtcNow()));
        return HasLead(workspaceId) && await TellLeadAsync(workspaceId, _localizer.Format("agentAct.roleStopped", Named(agent)), cancellationToken).ConfigureAwait(true) is not null
            ? _localizer.Get("agentAct.leadNotTold")
            : null;
    }

    private async Task<string?> StopTaskAsync(string workspaceId, StageAgent agent, CancellationToken cancellationToken)
    {
        // A lead, and what runs in a terminal, is stopped elsewhere.
        if (agent is not { Kind: StageAgentKind.Subagent or StageAgentKind.Command, ListedSessionId: null, TaskId: { } taskId }
            || WorkspaceSessions.Find(_hub.State, workspaceId) is not { } session)
        {
            return _localizer.Get("agentAct.cannotStop");
        }

        await _tasks.StopTaskAsync(session.SessionId, taskId, cancellationToken).ConfigureAwait(true);
        _hub.Apply(new AgentStoppedByDeveloper(session.SessionId, agent.Id, _time.GetUtcNow()));
        return null;
    }

    private async Task<string?> TellLeadAsync(string workspaceId, string text, CancellationToken cancellationToken) =>
        !HasLead(workspaceId) ? _localizer.Get("agentAct.noLead")
        : await _conversations.SendAsync(workspaceId, text, cancellationToken).ConfigureAwait(true) ? null
        : _localizer.Get("agentAct.notSent");

    private bool HasLead(string workspaceId) =>
        _hub.State is var state && state.Workspaces.FirstOrDefault(w => string.Equals(w.Id, workspaceId, StringComparison.Ordinal)) is { } workspace && HasLead(state, workspace);

    private string Named(StageAgent agent) => agent.Task.Length == 0 ? agent.Name : _localizer.Format("agentAct.agent", agent.Name, agent.Task);
}
