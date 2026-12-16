using System.Collections.Concurrent;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Hub;

/// <summary>The app's agent sessions as the hub sees them (agent-sessions-service): start, restart, answer prompts.</summary>
public interface IAgentSessions
{
    /// <summary>Creates the session of <paramref name="workspaceId"/>, starts it, and tells the hub it opened.</summary>
    Task StartAsync(string workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resumes an ended session with the same name, folder and exe, and its last known total cost; one of an earlier run
    /// of the app starts as the next message of its workspace would start it.
    /// </summary>
    Task RestartAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>Answers a permission prompt through the broker and resolves it on the hub; false when the broker refused it.</summary>
    bool AnswerPermission(string requestId, PermissionAnswer answer);
}

/// <summary>
/// Owns the app's agent sessions for the hub: applies their opening, their events, the sent messages and their end,
/// and feeds the broker's permission prompts into the hub (<see cref="PermissionRequested"/>,
/// <see cref="PermissionResolved"/>). What a session can continue with comes back out of its transcript.
/// </summary>
public sealed class AgentSessions : IAgentSessions, IConversations
{
    private static readonly TimeSpan StopAllLimit = TimeSpan.FromSeconds(5);

    private readonly ForgeHub _hub;
    private readonly Func<ClaudeSessionSpec, IClaudeSession> _create;
    private readonly IPermissionEvents _permissions;
    private readonly TimeProvider _time;
    private readonly IReadOnlyList<string> _extraArguments;
    private readonly ConcurrentDictionary<Guid, Started> _sessions = new();

    // One launch or message at a time per workspace, so two quick messages never start two claudes in one worktree.
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _turns = new(StringComparer.Ordinal);
    private volatile string _sforgeExe = string.Empty;

    /// <param name="create">Creates a session that is not started yet (<see cref="ClaudeSessionLauncher.Create"/>).</param>
    /// <param name="extraArguments">Added to every session that a conversation starts or resumes (live-claude-args).</param>
    public AgentSessions(ForgeHub hub, Func<ClaudeSessionSpec, IClaudeSession> create, IPermissionEvents permissions, TimeProvider time, IReadOnlyList<string>? extraArguments = null)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        _hub = hub;
        _create = create;
        _permissions = permissions;
        _time = time;
        _extraArguments = extraArguments ?? [];
        permissions.PermissionAsked += (_, asked) => _hub.Apply(new PermissionRequested(asked, _time.GetUtcNow()));
        permissions.PermissionWithdrawn += (_, withdrawn) => _hub.Apply(new PermissionResolved(withdrawn.RequestId, _time.GetUtcNow()));
    }

    public Task StartAsync(string workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        ArgumentNullException.ThrowIfNull(spec);
        return LaunchAsync(workspaceId, spec, cancellationToken);
    }

    public async Task RestartAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        var workspaceId = _sessions.GetValueOrDefault(sessionId)?.WorkspaceId
            ?? _hub.State.Sessions.FirstOrDefault(s => s.SessionId == sessionId)?.WorkspaceId
            ?? throw new InvalidOperationException($"The app did not start the session {sessionId}.");
        var turn = TurnOf(workspaceId);
        await turn.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            // A message may have started it again while this waited.
            if (RunningSession(workspaceId) is null)
            {
                var spec = _sessions.TryGetValue(sessionId, out var started)
                    ? Continue(started.Spec)
                    : NextSpec(workspaceId) ?? throw new InvalidOperationException($"The workspace {workspaceId} is not in the list.");
                await LaunchAsync(workspaceId, spec, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            turn.Release();
        }
    }

    public void Use(string sforgeExe) => _sforgeExe = sforgeExe;

    // ConfigureAwait(true): on the hub's thread its snapshot already has what was applied before each await.
    public async Task<bool> SendAsync(string workspaceId, string text, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var turn = TurnOf(workspaceId);
        try
        {
            await turn.WaitAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        try
        {
            var session = RunningSession(workspaceId);
            if (session is null)
            {
                if (NextSpec(workspaceId) is not { } spec)
                {
                    return false;
                }

                session = await LaunchAsync(workspaceId, spec, cancellationToken).ConfigureAwait(true);
            }

            await session.SendAsync(text, cancellationToken).ConfigureAwait(true);
            _hub.Apply(new MessageSent(session.SessionId, text, _time.GetUtcNow()));
            return true;
        }
        catch (Exception)
        {
            // A start that failed is on the hub already, and so is the end of a claude that went away meanwhile.
            return false;
        }
        finally
        {
            turn.Release();
        }
    }

    public Task StopTurnAsync(string workspaceId, CancellationToken cancellationToken = default) =>
        RunningSession(workspaceId) is { } session && IsTurnRunning(_hub.State, session.SessionId)
            ? session.InterruptAsync(cancellationToken)
            : Task.CompletedTask;

    public async Task StopAllTurnsAsync(CancellationToken cancellationToken = default)
    {
        var running = _sessions.Values.Where(s => IsTurnRunning(_hub.State, s.Session.SessionId)).Select(s => s.Session).ToList();
        if (running.Count == 0)
        {
            return;
        }

        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Check(HubState state)
        {
            if (!running.Any(s => IsTurnRunning(state, s.SessionId)))
            {
                ended.TrySetResult();
            }
        }

        void OnChanged(object? sender, HubChangedEventArgs e) => Check(e.State);
        _hub.Changed += OnChanged;
        try
        {
            var interrupts = Task.WhenAll(running.Select(s => s.InterruptAsync(cancellationToken)));
            Check(_hub.State);
            await Task.WhenAll(interrupts, ended.Task).WaitAsync(StopAllLimit, _time, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // A claude that does not answer its interrupt does not hold the app open.
        }
        finally
        {
            _hub.Changed -= OnChanged;
        }
    }

    public Task<Guid?> StartChatAsync(string text, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task<bool> SendToSessionAsync(Guid sessionId, string text, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task StopSessionTurnAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task DeleteChatAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public bool AnswerPermission(string requestId, PermissionAnswer answer)
    {
        var answered = _permissions.Answer(requestId, answer);

        // A refused answer means the request is gone already (answered or withdrawn): the item goes either way, but
        // the conversation must not say that the developer decided it.
        _hub.Apply(new PermissionResolved(requestId, _time.GetUtcNow()) { Answer = answered ? answer : null });
        return answered;
    }

    private static bool IsTurnRunning(HubState state, Guid sessionId) =>
        state.Transcripts.GetValueOrDefault(sessionId)?.TurnRunning == true;

    private SemaphoreSlim TurnOf(string workspaceId) => _turns.GetOrAdd(workspaceId, _ => new SemaphoreSlim(1, 1));

    private IClaudeSession? RunningSession(string workspaceId) =>
        WorkspaceSessions.Find(_hub.State, workspaceId) is { State: AgentSessionState.Running } session
            ? _sessions.GetValueOrDefault(session.SessionId)?.Session
            : null;

    // What the next message of a workspace without a running claude starts; null when the list does not have it.
    private ClaudeSessionSpec? NextSpec(string workspaceId)
    {
        var state = _hub.State;
        if (state.Workspaces.FirstOrDefault(w => string.Equals(w.Id, workspaceId, StringComparison.Ordinal)) is not { } workspace)
        {
            return null;
        }

        return WorkspaceSessions.Find(state, workspaceId) is { } session
            ? Continue(ClaudeSessionSpec.New(session.SessionId, session.Name, workspace.Path, _sforgeExe, _extraArguments))
            : ClaudeSessionSpec.New(Guid.NewGuid(), workspaceId + "-lead", workspace.Path, _sforgeExe, _extraArguments);
    }

    // retry-without-resume: claude keeps nothing to resume before it has answered once. It resumes the id claude
    // reported last, the conversation after a /clear (current-id decision).
    private ClaudeSessionSpec Continue(ClaudeSessionSpec spec) =>
        _hub.State.Transcripts.GetValueOrDefault(spec.SessionId) is { HasConversation: true } transcript
            ? ClaudeSessionSpec.ResumeOf(spec.SessionId, spec.Name, spec.WorkingDirectory, spec.SforgeExe, transcript.LastTotalCostUsd, spec.ExtraArguments, transcript.CurrentId)
            : ClaudeSessionSpec.New(spec.SessionId, spec.Name, spec.WorkingDirectory, spec.SforgeExe, spec.ExtraArguments);

    // The hub sees the session open before it starts, so an end that follows at once is never lost; a start that
    // throws ends it as failed with the error as its tail.
    private async Task<IClaudeSession> LaunchAsync(string workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken)
    {
        var session = _create(spec);
        _sessions[spec.SessionId] = new Started(workspaceId, spec, session);
        session.EventReceived += OnEvent;
        _hub.Apply(new AgentSessionOpened(spec.SessionId, workspaceId, spec.Name, _time.GetUtcNow()));
        try
        {
            await session.StartAsync(cancellationToken).ConfigureAwait(false);
            return session;
        }
        catch (Exception ex)
        {
            session.EventReceived -= OnEvent;
            _hub.Apply(new AgentSessionEnded(spec.SessionId, false, -1, ex.Message, _time.GetUtcNow()));
            throw;
        }

        void OnEvent(object? sender, ChatEvent e)
        {
            if (e is SessionEnded ended)
            {
                session.EventReceived -= OnEvent;
                _hub.Apply(new AgentSessionEnded(ended.SessionId, ended.Stopped, ended.ExitCode, ended.StdErrTail, _time.GetUtcNow()));
            }
            else
            {
                _hub.Apply(new ChatEventReceived(e, _time.GetUtcNow()));
            }
        }
    }

    // A session as it was last started: its claude, and the spec a restart continues with.
    private sealed record Started(string WorkspaceId, ClaudeSessionSpec Spec, IClaudeSession Session);
}
