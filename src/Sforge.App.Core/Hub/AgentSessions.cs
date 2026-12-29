using System.Collections.Concurrent;
using System.Globalization;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Messages;
using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Hub;

/// <summary>The app's agent sessions as the hub sees them (agent-sessions-service): start, restart, answer prompts.</summary>
public interface IAgentSessions
{
    /// <summary>Creates the session of <paramref name="workspaceId"/>, starts it, and tells the hub it opened.</summary>
    Task StartAsync(string workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resumes an ended session with the same name and folder, the sforge.exe the app knows now, and its last known total
    /// cost; one of an earlier run of the app starts as the next message of its workspace would start it. A chat whose
    /// claude never answered gets its first message again.
    /// </summary>
    Task RestartAsync(Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>Answers a permission prompt through the broker and resolves it on the hub; false when the broker refused it.</summary>
    bool AnswerPermission(string requestId, PermissionAnswer answer);

    /// <summary>
    /// Stops the running claude of <paramref name="workspaceId"/>, so its process no longer holds the worktree
    /// (abandon-running-agent); nothing when the workspace has no running session.
    /// </summary>
    Task EndWorkspaceSessionAsync(string workspaceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The same for the workspace of <paramref name="repository"/> (null: the current one): another one of the group may
    /// have a workspace of the same id. One that knows a single repository ignores it.
    /// </summary>
    Task EndWorkspaceSessionAsync(string? repository, string workspaceId, CancellationToken cancellationToken = default) =>
        EndWorkspaceSessionAsync(workspaceId, cancellationToken);
}

/// <summary>
/// Owns the app's agent sessions for the hub: applies their opening, their events, the sent messages and their end,
/// and feeds the broker's permission prompts into the hub (<see cref="PermissionRequested"/>,
/// <see cref="PermissionResolved"/>). What a session can continue with comes back out of its transcript. An agent of one
/// of them opens new tasks with <see cref="OpenTaskAsync"/>.
/// </summary>
public sealed class AgentSessions : IAgentSessions, IConversations, ITaskOpener, IAgentTasks
{
    private static readonly TimeSpan StopAllLimit = TimeSpan.FromSeconds(5);

    private readonly ForgeHub _hub;
    private readonly Func<ClaudeSessionSpec, IClaudeSession> _create;
    private readonly IPermissionEvents _permissions;
    private readonly TimeProvider _time;
    private readonly IReadOnlyList<string> _extraArguments;
    private readonly IPermissionModeStore? _modes;
    private readonly ISforgeFinder? _sforge;
    private readonly IReferenceSource? _references;
    private readonly AgentModelSetting? _model;
    private readonly AttachmentStore? _attachments;
    private readonly ConcurrentDictionary<Guid, Started> _sessions = new();

    // The mode each started claude runs in: its spec's, then the last one it switched to (PermissionModeChanged).
    // It stays while the session is asleep: the next claude starts in it (keep-session-settings decision).
    private readonly ConcurrentDictionary<Guid, PermissionMode> _runningModes = new();

    // What the developer allowed for the rest of each session: claude keeps it in its process only, so one that goes on
    // after an idle stop gets it again (keep-session-settings decision).
    private readonly ConcurrentDictionary<Guid, IReadOnlyList<SessionRule>> _rules = new();
    private volatile PermissionMode _defaultMode;

    // One launch or message at a time per workspace of a repository, or per chat without one, so two quick messages never
    // start two claudes for one conversation; chats without a workspace never wait for each other (parallel-chats). An idle
    // stop holds it until claude has ended (one-turn-lock decision).
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _turns = new(StringComparer.OrdinalIgnoreCase);
    private volatile string _sforgeExe = string.Empty;

    // The exe of each repository the app opened; a start in one that was left meanwhile still runs its own guard.
    private readonly RepositoryExes _exes = new();

    /// <param name="create">Creates a session that is not started yet (<see cref="ClaudeSessionLauncher.Create"/>).</param>
    /// <param name="extraArguments">Added to every session that a conversation starts or resumes (live-claude-args).</param>
    /// <param name="modes">Where the default permission mode of new sessions is kept; null: always auto, nothing saved.</param>
    /// <param name="sforge">Checks the sforge.exe before each start; null: the known one is taken as it is.</param>
    /// <param name="references">Gives the copies that the started claude may read (reference-copy); null: none.</param>
    /// <param name="model">The model of the agents started from now on (agent-scope); null: claude's own default.</param>
    /// <param name="attachments">Keeps the pasted pictures of a message with its session; null: messages go as they are.</param>
    public AgentSessions(
        ForgeHub hub,
        Func<ClaudeSessionSpec, IClaudeSession> create,
        IPermissionEvents permissions,
        TimeProvider time,
        IReadOnlyList<string>? extraArguments = null,
        IPermissionModeStore? modes = null,
        ISforgeFinder? sforge = null,
        IReferenceSource? references = null,
        AgentModelSetting? model = null,
        AttachmentStore? attachments = null)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        _hub = hub;
        _create = create;
        _permissions = permissions;
        _time = time;
        _extraArguments = extraArguments ?? [];
        _modes = modes;
        _sforge = sforge;
        _references = references;
        _model = model;
        _attachments = attachments;
        _defaultMode = modes?.LoadPermissionMode() ?? PermissionMode.Auto;
        permissions.PermissionAsked += (_, asked) => _hub.Apply(new PermissionRequested(asked, _time.GetUtcNow()));
        permissions.PermissionWithdrawn += (_, withdrawn) => _hub.Apply(new PermissionResolved(withdrawn.RequestId, _time.GetUtcNow()));
    }

    public Task StartAsync(string workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        ArgumentNullException.ThrowIfNull(spec);
        return LaunchAsync(_hub.State.RepositoryPath, workspaceId, spec, cancellationToken);
    }

    public async Task RestartAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        var known = SessionOf(sessionId);
        var workspaceId = _sessions.GetValueOrDefault(sessionId)?.WorkspaceId ?? known?.WorkspaceId;
        if (workspaceId is null && known is null)
        {
            throw new InvalidOperationException($"The app did not start the session {sessionId}.");
        }

        var repository = known?.Repository ?? _hub.State.RepositoryPath;
        var turn = TurnOf(repository, workspaceId ?? sessionId.ToString());
        await turn.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            IClaudeSession? launched = null;
            var resend = UnansweredFirstMessage(known);

            // A message may have started it again while this waited.
            if (workspaceId is null)
            {
                if (RunningSessionOf(sessionId) is null)
                {
                    var spec = ContinueSpec(known!) ?? throw new InvalidOperationException($"The chat {sessionId} has no folder.");
                    launched = await LaunchAsync(repository, null, spec, cancellationToken).ConfigureAwait(false);
                }
            }
            else if (RunningSession(repository, workspaceId) is null)
            {
                var spec = _sessions.TryGetValue(sessionId, out var started)
                    ? Continue(started.Spec)
                    : NextSpec(repository, workspaceId) ?? throw new InvalidOperationException($"The workspace {workspaceId} is not in the list.");
                launched = await LaunchAsync(repository, workspaceId, spec, cancellationToken).ConfigureAwait(false);
            }

            if (launched is not null && resend is not null)
            {
                await ResendAsync(launched, resend, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            turn.Release();
        }
    }

    // retry-resend, chat-retry-resends: the claude of a chat (a new task's too) that did not start or ended before it
    // answered never worked on the first message, so the restarted claude gets it again; the transcript already holds
    // it once.
    private string? UnansweredFirstMessage(AgentSessionInfo? session) =>
        session is { IsChat: true } && _hub.State.Transcripts.GetValueOrDefault(session.SessionId) is { HasConversation: false } transcript
            ? transcript.Entries.OfType<DeveloperMessage>().FirstOrDefault()?.Text
            : null;

    private static async Task ResendAsync(IClaudeSession session, string text, CancellationToken cancellationToken)
    {
        try
        {
            await session.SendAsync(text, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The end of a claude that went away meanwhile is on the hub already.
        }
    }

    public void Use(string sforgeExe) => _sforgeExe = sforgeExe;

    public void Use(string sforgeExe, string repository)
    {
        _sforgeExe = sforgeExe;
        if (sforgeExe.Length > 0)
        {
            _exes.Use(repository, sforgeExe);
        }
    }

    private string ExeOf(string? repository) =>
        repository is not null && _exes.Of(repository) is { } own ? own.ExePath : _sforgeExe;

    public Task<bool> SendAsync(string workspaceId, string text, CancellationToken cancellationToken = default) =>
        SendAsync(null, workspaceId, text, cancellationToken);

    public Task<bool> SendAsync(string? repository, string workspaceId, string text, CancellationToken cancellationToken = default)
    {
        repository ??= _hub.State.RepositoryPath;
        return SendAsync(
            repository,
            workspaceId,
            text,
            () => RunningSession(repository, workspaceId),
            () => NextSpec(repository, workspaceId),
            workspaceId,
            cancellationToken);
    }

    public Task StopTurnAsync(string workspaceId, CancellationToken cancellationToken = default) =>
        RunningSession(_hub.State.RepositoryPath, workspaceId) is { } session && IsTurnRunning(_hub.State, session.SessionId)
            ? session.InterruptAsync(cancellationToken)
            : Task.CompletedTask;

    public Task StopAllTurnsAsync(CancellationToken cancellationToken = default) =>
        StopTurnsAsync([.. _sessions.Values.Where(s => IsTurnRunning(_hub.State, s.Session.SessionId)).Select(s => s.Session)], cancellationToken);

    public Task<Guid?> StartChatAsync(string text, CancellationToken cancellationToken = default) =>
        StartChatAsync(null, text, newTask: false, cancellationToken);

    public Task<Guid?> StartNewTaskAsync(string request, CancellationToken cancellationToken = default) =>
        StartNewTaskAsync(null, request, cancellationToken);

    public Task<Guid?> StartNewTaskAsync(string? repository, string request, CancellationToken cancellationToken = default) =>
        string.IsNullOrWhiteSpace(request)
            ? Task.FromResult<Guid?>(null)
            : StartChatAsync(repository, NewTaskPrompt.Compose(request), newTask: true, cancellationToken);

    public Task<Guid?> StartIssueTaskAsync(int number, string title, CancellationToken cancellationToken = default) =>
        StartIssueTaskAsync(null, number, title, cancellationToken);

    public Task<Guid?> StartIssueTaskAsync(string? repository, int number, string title, CancellationToken cancellationToken = default) =>
        StartChatAsync(repository, NewTaskPrompt.ComposeForIssue(number, title), newTask: true, cancellationToken);

    // Called from the broker's thread. One snapshot decides, and what follows only posts to the hub and never reads back
    // what it posted. No screen follows a session that opens here: only the screen that sent a request shows its answer
    // (open-task-quiet). The reasons are read by claude, so they are English.
    public async Task<OpenTaskResult> OpenTaskAsync(Guid caller, string request, string? repository, CancellationToken cancellationToken = default)
    {
        var result = await OpenTaskCoreAsync(caller, request, repository, cancellationToken).ConfigureAwait(false);

        // Before the caller hears it, so before its turn can end (dispatched-rule). A session the hub does not know changes nothing.
        _hub.Apply(new TaskDispatched(caller, result.Error is null, _time.GetUtcNow()));
        return result;
    }

    private async Task<OpenTaskResult> OpenTaskCoreAsync(Guid caller, string request, string? repository, CancellationToken cancellationToken)
    {
        var state = _hub.State;
        if (state.Sessions.FirstOrDefault(s => s.SessionId == caller) is not { } session)
        {
            return Refused("This session was not started by this sforge-app.");
        }

        if (string.IsNullOrWhiteSpace(request))
        {
            return Refused("The request is empty: give the full request of the task.");
        }

        if ((session.Repository ?? state.RepositoryPath) is not { } own)
        {
            return Refused("No repository is open in sforge-app.");
        }

        var target = own;
        if (repository is not null)
        {
            var allowed = RepositoriesFor(state, own);
            var named = allowed.Where(r => IsNamed(r, repository)).ToList();
            if (named.Count != 1)
            {
                return Refused(named.Count == 0
                    ? $"A task cannot be opened in '{repository}'. Allowed repositories: {string.Join(", ", allowed)}."
                    : $"'{repository}' names more than one repository; give the path of one: {string.Join(", ", named)}.");
            }

            target = named[0];
        }

        var (opened, error) = await OpenChatAsync(target, NewTaskPrompt.Compose(request), newTask: true, cancellationToken).ConfigureAwait(false);
        return opened is null ? Refused(error) : new OpenTaskResult(opened, target, null);

        static OpenTaskResult Refused(string? reason) => new(null, null, reason);
    }

    // spawn-repositories: the caller's own repository, and those of the open group when it is one of them.
    private static IReadOnlyList<string> RepositoriesFor(HubState state, string own)
    {
        string[] group = state is { InGroup: true, RepositoryPath: { } current } ? [current, .. state.Others.Keys] : [.. state.Others.Keys];
        return group.Contains(own, RepositoryPaths.Comparer) ? group : [own];
    }

    // By its full path, or by its folder's name. A relative path is no path here: it would depend on the app's own folder.
    private static bool IsNamed(string repository, string name) =>
        Path.IsPathFullyQualified(name)
            ? string.Equals(RepositoryPaths.FullPathOf(repository), RepositoryPaths.FullPathOf(name), StringComparison.OrdinalIgnoreCase)
            : string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(repository)), name.Trim(), StringComparison.OrdinalIgnoreCase);

    private async Task<Guid?> StartChatAsync(string? home, string text, bool newTask, CancellationToken cancellationToken) =>
        (await OpenChatAsync(home, text, newTask, cancellationToken).ConfigureAwait(true)).SessionId;

    // A chat in the root of the repository (null: the current one); a new task's chat is marked so the workspaces page shows it until it links.
    // Either its session or why it did not start.
    private async Task<(Guid? SessionId, string? Error)> OpenChatAsync(string? home, string text, bool newTask, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text) || (home ?? _hub.State.RepositoryPath) is not { } repository)
        {
            return (null, "There is no text to send, or no repository is open.");
        }

        var name = "chat-" + _time.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var spec = AsNew(ClaudeSessionSpec.New(Guid.NewGuid(), name, repository, ExeOf(repository), _extraArguments));
        try
        {
            // Before the start: a chat that fails to start keeps its first message, and its pictures.
            text = Kept(spec.SessionId, text);
            var session = await LaunchAsync(repository, null, spec, cancellationToken, chat: true, firstMessage: text, newTask: newTask).ConfigureAwait(true);
            await session.SendAsync(text, cancellationToken).ConfigureAwait(true);
            _hub.Apply(new MessageSent(spec.SessionId, text, _time.GetUtcNow()));
            return (spec.SessionId, null);
        }
        catch (Exception ex)
        {
            // A start that failed is on the hub already, and so is the end of a claude that went away meanwhile.
            return (null, ex.Message);
        }
    }

    public Task<bool> SendToSessionAsync(Guid sessionId, string text, CancellationToken cancellationToken = default)
    {
        if (SessionOf(sessionId) is not { } known)
        {
            return Task.FromResult(false);
        }

        // A linked chat goes through its workspace's turn: a message to the workspace resumes the same session.
        return SendAsync(
            known.Repository ?? _hub.State.RepositoryPath,
            known.WorkspaceId ?? sessionId.ToString(),
            text,
            () => RunningSessionOf(sessionId),
            () => ContinueSpec(known),
            known.WorkspaceId,
            cancellationToken);
    }

    public Task StopSessionTurnAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        RunningSessionOf(sessionId) is { } session && IsTurnRunning(_hub.State, sessionId)
            ? session.InterruptAsync(cancellationToken)
            : Task.CompletedTask;

    public Task StopTaskAsync(Guid sessionId, string taskId, CancellationToken cancellationToken = default) =>
        RunningSessionOf(sessionId) is { } session
            ? session.StopTaskAsync(taskId, cancellationToken)
            : Task.FromException(new StopTaskException("claude is not running"));

    public async Task DeleteChatAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        var running = RunningSessionOf(sessionId);
        if (running is not null && IsTurnRunning(_hub.State, sessionId))
        {
            await StopTurnsAsync([running], cancellationToken).ConfigureAwait(true);
        }

        if (SessionOf(sessionId) is not { IsChat: true } chat)
        {
            return;
        }

        // delete-linked: the workspace keeps the conversation, and its claude.
        if (chat.WorkspaceId is not null)
        {
            _hub.Apply(new ChatHidden(sessionId, _time.GetUtcNow()));
            return;
        }

        if (running is not null)
        {
            await running.StopAsync().ConfigureAwait(true);
        }

        _sessions.TryRemove(sessionId, out _);
        _runningModes.TryRemove(sessionId, out _);
        _rules.TryRemove(sessionId, out _);
        _hub.Apply(new ChatDeleted(sessionId, _time.GetUtcNow()));
    }

    public PermissionMode DefaultPermissionMode => _defaultMode;

    public void SaveDefaultPermissionMode(PermissionMode mode)
    {
        _defaultMode = mode;
        try
        {
            _modes?.SavePermissionMode(mode);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The pick still holds for the sessions this run starts; only the next run of the app falls back.
        }
    }

    public PermissionMode? PermissionModeOf(Guid sessionId) =>
        (IsAsleep(sessionId) || RunningSessionOf(sessionId) is not null) && _runningModes.TryGetValue(sessionId, out var mode) ? mode : null;

    public async Task SetPermissionModeAsync(Guid sessionId, PermissionMode mode, CancellationToken cancellationToken = default)
    {
        // From an idle stop on the mode is the next claude's. In the turn, so a pick during the stop or the start that
        // goes on is not lost: afterwards the session is asleep, or its new claude switches.
        if (_sessions.GetValueOrDefault(sessionId) is { Idle: not IdleStop.None } && SessionOf(sessionId) is { } known)
        {
            var turn = TurnOf(known);
            await turn.WaitAsync(cancellationToken).ConfigureAwait(true);
            try
            {
                if (IsAsleep(sessionId))
                {
                    _runningModes[sessionId] = mode;
                    _hub.Apply(new ChatEventReceived(new PermissionModeChanged(sessionId, mode), _time.GetUtcNow()));
                    return;
                }
            }
            finally
            {
                turn.Release();
            }
        }

        if (RunningSessionOf(sessionId) is not { } session)
        {
            throw new PermissionModeException(PermissionModeFailure.NotRunning, "claude is not running");
        }

        await session.SetPermissionModeAsync(mode, cancellationToken).ConfigureAwait(false);
    }

    public bool AnswerPermission(string requestId, PermissionAnswer answer)
    {
        var asking = _hub.State.Permissions.FirstOrDefault(p => p.Ask.RequestId == requestId)?.Ask.SessionId;
        var answered = _permissions.Answer(requestId, answer);
        if (answered && answer.Rule is { } rule && asking is { } sessionId)
        {
            _rules.AddOrUpdate(sessionId, [rule], (_, rules) => rules.Contains(rule) ? rules : [.. rules, rule]);
        }

        // A refused answer means the request is gone already: answered in the other place, which the hub knows, or
        // withdrawn, and then the card says that the answer was not sent (refused-permission).
        _hub.Apply(new PermissionResolved(requestId, _time.GetUtcNow()) { Answer = answered ? answer : null, Refused = !answered });
        return answered;
    }

    // Inside the workspace's turn, so the stop never meets a launch or a message half done and finds the claude that
    // holds the folder.
    public Task EndWorkspaceSessionAsync(string workspaceId, CancellationToken cancellationToken = default) =>
        EndWorkspaceSessionAsync(null, workspaceId, cancellationToken);

    public async Task EndWorkspaceSessionAsync(string? repository, string workspaceId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        repository ??= _hub.State.RepositoryPath;
        var turn = TurnOf(repository, workspaceId);
        await turn.WaitAsync(cancellationToken).ConfigureAwait(true);
        try
        {
            if (RunningSession(repository, workspaceId) is { } session)
            {
                await session.StopAsync().ConfigureAwait(true);
            }
        }
        finally
        {
            turn.Release();
        }
    }

    /// <summary>
    /// Stops the claude of every session that has been idle for at least <paramref name="limit"/>; the next message resumes
    /// the conversation (idle-time decision). A session that cannot be stopped now is left to the next call.
    /// </summary>
    public Task StopIdleAsync(TimeSpan limit) =>
        Task.WhenAll(_sessions.Where(s => IsIdleFor(s.Key, s.Value, limit)).Select(s => StopIdleAsync(s.Key, limit)));

    private async Task StopIdleAsync(Guid sessionId, TimeSpan limit)
    {
        if (SessionOf(sessionId) is not { } known)
        {
            return;
        }

        // Never waits: a busy turn means that the session is not idle.
        var turn = TurnOf(known);
        if (!turn.Wait(0))
        {
            return;
        }

        try
        {
            // Again inside the turn: a message may have ended just before, or a chat been linked, which moves it to
            // another turn.
            if (SessionOf(sessionId) is { } session
                && ReferenceEquals(TurnOf(session), turn)
                && _sessions.TryGetValue(sessionId, out var started)
                && IsIdleFor(sessionId, started, limit)
                && RunningSessionOf(sessionId) is { } claude)
            {
                started.Idle = IdleStop.Stopping;
                await claude.StopAsync().ConfigureAwait(false);
                await claude.Completion.ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            // The other sessions stop all the same.
        }
        finally
        {
            turn.Release();
        }
    }

    // The hub may not have seen the last message or event yet, so what this app sent and heard counts too.
    private bool IsIdleFor(Guid sessionId, Started started, TimeSpan limit)
    {
        var state = _hub.State;
        var before = _time.GetUtcNow() - limit;
        return started.LastHeardAt <= before
            && state.Sessions.FirstOrDefault(s => s.SessionId == sessionId) is { } session
            && WorkspaceSessions.IdleSince(state, session) <= before;
    }

    private static bool IsTurnRunning(HubState state, Guid sessionId) =>
        state.Transcripts.GetValueOrDefault(sessionId)?.TurnRunning == true;

    // ConfigureAwait(true): on the hub's thread its snapshot already has what was applied before each await.
    // The repository is the one of the call: the developer may switch to another one during an await.
    private async Task<bool> SendAsync(
        string? repository,
        string key,
        string text,
        Func<IClaudeSession?> running,
        Func<ClaudeSessionSpec?> next,
        string? workspaceId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var turn = TurnOf(repository, key);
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
            var session = running();
            if (session is null)
            {
                if (next() is not { } spec)
                {
                    return false;
                }

                session = await LaunchAsync(repository, workspaceId, spec, cancellationToken).ConfigureAwait(true);
            }

            text = Kept(session.SessionId, text);
            await session.SendAsync(text, cancellationToken).ConfigureAwait(true);
            Heard(session.SessionId);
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

    // The message with its pasted pictures in the folder of the session, where they last as long as the conversation.
    private string Kept(Guid sessionId, string text) => _attachments?.Keep(sessionId, text) ?? text;

    // Interrupts the turns and waits until each has ended, at most 5 s.
    private async Task StopTurnsAsync(IReadOnlyList<IClaudeSession> running, CancellationToken cancellationToken)
    {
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

    // The turn that a message to the session takes.
    private SemaphoreSlim TurnOf(AgentSessionInfo session) =>
        TurnOf(session.Repository ?? _hub.State.RepositoryPath, session.WorkspaceId ?? session.SessionId.ToString());

    private SemaphoreSlim TurnOf(string? repository, string key) =>
        _turns.GetOrAdd(Path.TrimEndingDirectorySeparator(repository ?? string.Empty) + "|" + key, _ => new SemaphoreSlim(1, 1));

    // The snapshot in which the repository is the current one, also after the app switched to another one. Of a
    // repository that the hub no longer holds it knows the sessions only.
    private HubState StateOf(string? repository)
    {
        var state = _hub.State;
        return repository is null ? state : state.In(repository) ?? state.SwitchTo(repository, RepositorySlice.Empty);
    }

    private AgentSessionInfo? SessionOf(Guid sessionId) => _hub.State.Sessions.FirstOrDefault(s => s.SessionId == sessionId);

    private IClaudeSession? RunningSession(string? repository, string workspaceId) =>
        Running(WorkspaceSessions.Find(StateOf(repository), workspaceId));

    private IClaudeSession? RunningSessionOf(Guid sessionId) => Running(SessionOf(sessionId));

    // The hub may hear of an end after the process is gone, so the claude itself is asked too.
    private IClaudeSession? Running(AgentSessionInfo? session) =>
        session is { State: AgentSessionState.Running }
        && _sessions.GetValueOrDefault(session.SessionId)?.Session is { Completion.IsCompleted: false } claude
            ? claude
            : null;

    // From this service's own memory: the hub may not know the end yet.
    private bool IsAsleep(Guid sessionId) => _sessions.GetValueOrDefault(sessionId) is { Idle: IdleStop.Asleep };

    private void Heard(Guid sessionId)
    {
        if (_sessions.TryGetValue(sessionId, out var started))
        {
            started.LastHeardAt = _time.GetUtcNow();
        }
    }

    // What the next message of a workspace without a running claude starts; null when the list does not have it. A
    // chat that opened the workspace resumes in its own folder (chat-link).
    private ClaudeSessionSpec? NextSpec(string? repository, string workspaceId)
    {
        var state = StateOf(repository);
        if (state.Workspaces.FirstOrDefault(w => string.Equals(w.Id, workspaceId, StringComparison.Ordinal)) is not { } workspace)
        {
            return null;
        }

        return WorkspaceSessions.Find(state, workspaceId) is { } session
            ? Continue(ClaudeSessionSpec.New(session.SessionId, session.Name, session.WorkingDirectory ?? workspace.Path, ExeOf(repository), _extraArguments))
            : AsNew(ClaudeSessionSpec.New(Guid.NewGuid(), workspaceId + "-lead", workspace.Path, ExeOf(repository), _extraArguments));
    }

    // A session without a conversation yet: the settings as they are at this start (agent-scope).
    private ClaudeSessionSpec AsNew(ClaudeSessionSpec spec) =>
        spec with { PermissionMode = _defaultMode, Model = _model?.Saved.ToCliValue() };

    // What continues an ended session: the same session in its own folder, else its workspace's; null when neither is known.
    private ClaudeSessionSpec? ContinueSpec(AgentSessionInfo session)
    {
        if (_sessions.TryGetValue(session.SessionId, out var started))
        {
            return Continue(started.Spec);
        }

        var folder = session.WorkingDirectory
            ?? StateOf(session.Repository).Workspaces.FirstOrDefault(w => string.Equals(w.Id, session.WorkspaceId, StringComparison.Ordinal))?.Path;
        return folder is null ? null : Continue(ClaudeSessionSpec.New(session.SessionId, session.Name, folder, ExeOf(session.Repository), _extraArguments));
    }

    // retry-without-resume: claude keeps nothing to resume before it has answered once. It resumes the id claude
    // reported last, the conversation after a /clear (current-id decision). It starts in the current default mode,
    // as a new session does (resume-mode), but with its own model: after a /clear claude would fall back to its default
    // (resume-argument). One that is asleep goes on in its own mode and with its rules (keep-session-settings decision).
    private ClaudeSessionSpec Continue(ClaudeSessionSpec spec)
    {
        if (_hub.State.Transcripts.GetValueOrDefault(spec.SessionId) is not { HasConversation: true } transcript)
        {
            return AsNew(ClaudeSessionSpec.New(spec.SessionId, spec.Name, spec.WorkingDirectory, spec.SforgeExe, spec.ExtraArguments));
        }

        var isAsleep = IsAsleep(spec.SessionId);
        return ClaudeSessionSpec.ResumeOf(spec.SessionId, spec.Name, spec.WorkingDirectory, spec.SforgeExe, transcript.LastTotalCostUsd, spec.ExtraArguments, transcript.CurrentId)
            with
            {
                PermissionMode = isAsleep ? _runningModes.GetValueOrDefault(spec.SessionId, _defaultMode) : _defaultMode,
                Model = transcript.Model,
                AllowedRules = isAsleep ? _rules.GetValueOrDefault(spec.SessionId, []) : [],
            };
    }

    // The sforge.exe comes first (guard-find-or-refuse): without one no claude is created. The hub does not see the session
    // open while it is looked for: an open session without its claude in _sessions would let a message start another one.
    // The hub sees the session open before it starts, so an end that follows at once is never lost; a start that
    // throws ends it as failed with the error as its tail. A chat keeps its folder (chat-design); a resumed one is
    // still a chat, and still linked, from what the hub knows of it. A new chat whose claude does not start still gets
    // its first message before the failure, so its row is titled with the prompt instead of the session's name.
    // The copies of other repositories come last: they never keep the claude from starting (reference-never-blocks).
    private async Task<IClaudeSession> LaunchAsync(
        string? repository, string? workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken, bool chat = false, string? firstMessage = null, bool newTask = false)
    {
        if (SessionOf(spec.SessionId) is { State: AgentSessionState.Running })
        {
            // Its last claude is gone, but the end is still on its way to the hub's thread: an opening applied before it
            // would show the new claude as ended.
            await Task.Yield();
        }

        try
        {
            spec = await WithSforgeAsync(spec, repository, cancellationToken).ConfigureAwait(true);
            spec = await WithReferencesAsync(spec, cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            // A failed start is retried as after any failure, in the default mode and without the rules.
            if (_sessions.TryGetValue(spec.SessionId, out var last))
            {
                last.Idle = IdleStop.None;
            }

            Open();
            Fail(ex);
            throw;
        }

        var session = _create(spec);
        var started = new Started(workspaceId, spec, session) { LastHeardAt = _time.GetUtcNow() };
        _sessions[spec.SessionId] = started;
        _runningModes[spec.SessionId] = spec.PermissionMode;
        _rules[spec.SessionId] = spec.AllowedRules;
        session.EventReceived += OnEvent;
        Open();
        try
        {
            await session.StartAsync(cancellationToken).ConfigureAwait(false);
            return session;
        }
        catch (Exception ex)
        {
            session.EventReceived -= OnEvent;
            Fail(ex);
            throw;
        }

        void Open() => _hub.Apply(new AgentSessionOpened(spec.SessionId, workspaceId, spec.Name, _time.GetUtcNow())
        {
            Repository = repository,
            IsChat = chat,
            WorkingDirectory = chat ? spec.WorkingDirectory : null,
            IsNewTask = newTask,
        });

        void Fail(Exception ex)
        {
            if (firstMessage is not null)
            {
                _hub.Apply(new MessageSent(spec.SessionId, firstMessage, _time.GetUtcNow()));
            }

            _hub.Apply(new AgentSessionEnded(spec.SessionId, false, -1, ex.Message, _time.GetUtcNow()));
        }

        void OnEvent(object? sender, ChatEvent e)
        {
            if (e is SessionEnded ended)
            {
                session.EventReceived -= OnEvent;

                // A claude that crashed while it was stopped is a failure like any other.
                started.Idle = started.Idle == IdleStop.Stopping && ended.Stopped ? IdleStop.Asleep : IdleStop.None;
                _hub.Apply(new AgentSessionEnded(ended.SessionId, ended.Stopped, ended.ExitCode, ended.StdErrTail, _time.GetUtcNow())
                {
                    IsIdle = started.Idle == IdleStop.Asleep,
                });
            }
            else
            {
                if (e is PermissionModeChanged changed)
                {
                    _runningModes[changed.SessionId] = changed.Mode;
                }

                started.LastHeardAt = _time.GetUtcNow();
                _hub.Apply(new ChatEventReceived(e, _time.GetUtcNow()));
            }
        }
    }

    // The spec with the sforge.exe whose guard this start runs: the one the app knows now, not the one an earlier start of
    // the session had, or the one found again when that file is gone; throws when there is none.
    private async Task<ClaudeSessionSpec> WithSforgeAsync(ClaudeSessionSpec spec, string? repository, CancellationToken cancellationToken)
    {
        var current = ExeOf(repository);
        var exe = current.Length > 0 ? current : spec.SforgeExe;
        if (_sforge is not null)
        {
            exe = await _sforge.FindAsync(exe, repository ?? spec.WorkingDirectory, cancellationToken).ConfigureAwait(true);

            // Only when no Use gave the app another one while this looked.
            Interlocked.CompareExchange(ref _sforgeExe, exe, current);
            if (exe != current && repository is not null && _exes.Of(repository)?.ExePath == current)
            {
                _exes.Use(repository, exe);
            }
        }

        return exe == spec.SforgeExe ? spec : spec with { SforgeExe = exe };
    }

    // The spec with the copies as they are now, also for a claude that had others when it last started.
    private async Task<ClaudeSessionSpec> WithReferencesAsync(ClaudeSessionSpec spec, CancellationToken cancellationToken)
    {
        if (_references is null)
        {
            return spec;
        }

        try
        {
            return spec with { References = await _references.ForAsync(spec.WorkingDirectory, cancellationToken).ConfigureAwait(true) };
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The copies are a help; the agent works without them.
            return spec with { References = [] };
        }
    }

    // A session as it was last started: its workspace (null for a chat started without one), its claude, and the
    // spec a restart continues with.
    private sealed record Started(string? WorkspaceId, ClaudeSessionSpec Spec, IClaudeSession Session)
    {
        private long _lastHeardTicks;
        private volatile IdleStop _idle;

        /// <summary>Whether the app stopped this claude because it was idle.</summary>
        public IdleStop Idle
        {
            get => _idle;
            set => _idle = value;
        }

        /// <summary>The last message to this claude or event of it.</summary>
        public DateTimeOffset LastHeardAt
        {
            get => new(Volatile.Read(ref _lastHeardTicks), TimeSpan.Zero);
            set => Volatile.Write(ref _lastHeardTicks, value.UtcTicks);
        }
    }

    private enum IdleStop
    {
        None,

        /// <summary>The stop was asked for; claude has not ended yet.</summary>
        Stopping,

        /// <summary>claude ended because of it: the next message goes on with the session's own mode and rules.</summary>
        Asleep,
    }
}
