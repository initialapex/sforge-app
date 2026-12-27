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
    public AgentActions(ForgeHub hub, IAgentTasks tasks, IRoleStopper roles, IConversations conversations, Localizer localizer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(conversations);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(time);
    }

    /// <summary>請 lead 處理: sends the lead a message about the agent. Returns why it was not sent; null when it was.</summary>
    public Task<string?> AskLeadAsync(string workspaceId, StageAgent agent, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    /// <summary>
    /// 停止: stops the agent, and tells the app's lead when it was a role of the meeting room, because claude does not
    /// (role-stop-lead decision). Returns why it still runs; null when it stopped.
    /// </summary>
    public Task<string?> StopAsync(string workspaceId, StageAgent agent, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
