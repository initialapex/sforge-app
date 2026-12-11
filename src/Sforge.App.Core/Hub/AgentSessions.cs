using System.Collections.Concurrent;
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
public sealed class AgentSessions : IAgentSessions, IConversations
{
    private readonly ForgeHub _hub;
    private readonly Func<ClaudeSessionSpec, IClaudeSession> _create;
    private readonly IPermissionEvents _permissions;
    private readonly TimeProvider _time;
    private readonly ConcurrentDictionary<Guid, Tracked> _sessions = new();

    /// <param name="create">Creates a session that is not started yet (<see cref="ClaudeSessionLauncher.Create"/>).</param>
    /// <param name="extraArguments">Added to every session that a conversation starts or resumes (live-claude-args).</param>
    public AgentSessions(ForgeHub hub, Func<ClaudeSessionSpec, IClaudeSession> create, IPermissionEvents permissions, TimeProvider time, IReadOnlyList<string>? extraArguments = null)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        _hub = hub;
        _create = create;
        _permissions = permissions;
        _time = time;
        permissions.PermissionAsked += (_, asked) => _hub.Apply(new PermissionRequested(asked, _time.GetUtcNow()));
        permissions.PermissionWithdrawn += (_, withdrawn) => _hub.Apply(new PermissionResolved(withdrawn.RequestId, _time.GetUtcNow()));
    }

    public Task StartAsync(string workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        ArgumentNullException.ThrowIfNull(spec);
        return LaunchAsync(workspaceId, spec, cancellationToken);
    }

    public Task RestartAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        if (!_sessions.TryGetValue(sessionId, out var tracked))
        {
            throw new InvalidOperationException($"The app did not start the session {sessionId}.");
        }

        var spec = tracked.Spec;
        var resume = ClaudeSessionSpec.ResumeOf(spec.SessionId, spec.Name, spec.WorkingDirectory, spec.SforgeExe, tracked.LastTotalCostUsd, spec.ExtraArguments);
        return LaunchAsync(tracked.WorkspaceId, resume, cancellationToken);
    }

    public void Use(string sforgeExe) => throw new NotImplementedException();

    public Task<bool> SendAsync(string workspaceId, string text, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task StopTurnAsync(string workspaceId, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task StopAllTurnsAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public bool AnswerPermission(string requestId, PermissionAnswer answer)
    {
        var answered = _permissions.Answer(requestId, answer);

        // A refused answer means the request is gone already (answered or withdrawn): the item goes either way.
        _hub.Apply(new PermissionResolved(requestId, _time.GetUtcNow()));
        return answered;
    }

    // The hub sees the session open before it starts, so an end that follows at once is never lost; a start that
    // throws ends it as failed with the error as its tail.
    private async Task LaunchAsync(string workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken)
    {
        var session = _create(spec);
        var tracked = _sessions.AddOrUpdate(
            spec.SessionId,
            _ => new Tracked(workspaceId, spec, spec.LastTotalCostUsd),
            (_, before) => new Tracked(workspaceId, spec, spec.LastTotalCostUsd ?? before.LastTotalCostUsd));
        session.EventReceived += OnEvent;
        _hub.Apply(new AgentSessionOpened(spec.SessionId, workspaceId, spec.Name, _time.GetUtcNow()));
        try
        {
            await session.StartAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            session.EventReceived -= OnEvent;
            _hub.Apply(new AgentSessionEnded(spec.SessionId, false, -1, ex.Message, _time.GetUtcNow()));
            throw;
        }

        void OnEvent(object? sender, ChatEvent e)
        {
            switch (e)
            {
                case TurnCompleted turn:
                    tracked.LastTotalCostUsd = turn.TotalCostUsd;
                    break;
                case SessionEnded ended:
                    session.EventReceived -= OnEvent;
                    _hub.Apply(new AgentSessionEnded(ended.SessionId, ended.Stopped, ended.ExitCode, ended.StdErrTail, _time.GetUtcNow()));
                    break;
            }
        }
    }

    // What a restart needs: the workspace, the spec it started with, and the last total cost claude reported.
    private sealed class Tracked(string workspaceId, ClaudeSessionSpec spec, decimal? lastTotalCostUsd)
    {
        private readonly object _lock = new();
        private decimal? _lastTotalCostUsd = lastTotalCostUsd;

        public string WorkspaceId { get; } = workspaceId;

        public ClaudeSessionSpec Spec { get; } = spec;

        // Written on the session's reader thread, read by a restart.
        public decimal? LastTotalCostUsd
        {
            get
            {
                lock (_lock)
                {
                    return _lastTotalCostUsd;
                }
            }

            set
            {
                lock (_lock)
                {
                    _lastTotalCostUsd = value;
                }
            }
        }
    }
}
