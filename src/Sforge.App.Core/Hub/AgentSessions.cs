using Sforge.App.Core.Chat;
using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Hub;

/// <summary>The app's agent sessions as the hub sees them (agent-sessions-service): start, restart, answer prompts.</summary>
public interface IAgentSessions
{
    /// <summary>Creates the session of <paramref name="workspaceId"/>, starts it, and tells the hub it opened.</summary>
    Task StartAsync(string workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken = default);

    /// <summary>Resumes an ended session with the same name, folder and exe, and its last known total cost.</summary>
    Task RestartAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>Answers a permission prompt through the broker and resolves it on the hub; false when the broker refused it.</summary>
    bool AnswerPermission(string requestId, PermissionAnswer answer);
}

/// <summary>
/// Owns the app's agent sessions for the hub: applies <see cref="AgentSessionOpened"/> and
/// <see cref="AgentSessionEnded"/>, keeps each session's last total cost for a restart, and feeds the broker's
/// permission prompts into the hub (<see cref="PermissionRequested"/>, <see cref="PermissionResolved"/>).
/// </summary>
public sealed class AgentSessions : IAgentSessions
{
    private readonly ForgeHub _hub;
    private readonly Func<ClaudeSessionSpec, IClaudeSession> _create;
    private readonly IPermissionEvents _permissions;
    private readonly TimeProvider _time;

    /// <param name="create">Creates a session that is not started yet (<see cref="ClaudeSessionLauncher.Create"/>).</param>
    public AgentSessions(ForgeHub hub, Func<ClaudeSessionSpec, IClaudeSession> create, IPermissionEvents permissions, TimeProvider time)
    {
        _hub = hub;
        _create = create;
        _permissions = permissions;
        _time = time;
    }

    public Task StartAsync(string workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task RestartAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public bool AnswerPermission(string requestId, PermissionAnswer answer) =>
        throw new NotImplementedException();
}
