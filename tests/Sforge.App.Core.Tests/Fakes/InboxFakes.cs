using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Tests.Fakes;

/// <summary>A claude session that does nothing: it records that it was started and lets a test raise its events.</summary>
public sealed class FakeClaudeSession(ClaudeSessionSpec spec) : IClaudeSession
{
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ClaudeSessionSpec Spec { get; } = spec;

    public Guid SessionId => Spec.SessionId;

    public bool Started { get; private set; }

    public event EventHandler<ChatEvent>? EventReceived;

    public Task Completion => _completion.Task;

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        Started = true;
        return StartError is null ? Task.CompletedTask : Task.FromException(StartError);
    }

    /// <summary>The messages sent, in order.</summary>
    public List<string> Sent { get; } = [];

    public int Interrupts { get; private set; }

    /// <summary>When set, <see cref="StartAsync"/> throws it.</summary>
    public Exception? StartError { get; init; }

    public Task SendAsync(string text, CancellationToken cancellationToken = default)
    {
        Sent.Add(text);
        return Task.CompletedTask;
    }

    public Task InterruptAsync(CancellationToken cancellationToken = default)
    {
        Interrupts++;
        return Task.CompletedTask;
    }

    /// <summary>The tasks that were stopped, by claude's task id.</summary>
    public List<string> StoppedTasks { get; } = [];

    /// <summary>When set, a stop of a task fails with it.</summary>
    public string? StopTaskError { get; set; }

    public Task StopTaskAsync(string taskId, CancellationToken cancellationToken = default)
    {
        StoppedTasks.Add(taskId);
        return StopTaskError is { } reason ? Task.FromException(new StopTaskException(reason)) : Task.CompletedTask;
    }

    /// <summary>How many times the session was stopped (its process ended).</summary>
    public int Stops { get; private set; }

    public Task StopAsync()
    {
        Stops++;
        return Task.CompletedTask;
    }

    /// <summary>The permission modes set on this session, in order.</summary>
    public List<PermissionMode> ModeSets { get; } = [];

    /// <summary>When set, each mode set fails with this reason; otherwise it succeeds and raises <see cref="PermissionModeChanged"/>.</summary>
    public string? ModeSetError { get; set; }

    public Task SetPermissionModeAsync(PermissionMode mode, CancellationToken cancellationToken = default)
    {
        ModeSets.Add(mode);
        if (ModeSetError is { } reason)
        {
            return Task.FromException(new PermissionModeException(reason));
        }

        Raise(new PermissionModeChanged(SessionId, mode));
        return Task.CompletedTask;
    }

    /// <summary>Raises an event as claude's reader would; a <see cref="SessionEnded"/> also completes the session.</summary>
    public void Raise(ChatEvent e)
    {
        EventReceived?.Invoke(this, e);
        if (e is SessionEnded)
        {
            _completion.TrySetResult();
        }
    }
}

/// <summary>Creates <see cref="FakeClaudeSession"/>s and keeps them in creation order.</summary>
public sealed class FakeSessionLauncher
{
    public List<FakeClaudeSession> Created { get; } = [];

    /// <summary>When set, the sessions created from now on fail to start with it.</summary>
    public Exception? StartError { get; set; }

    public IClaudeSession Create(ClaudeSessionSpec spec)
    {
        var session = new FakeClaudeSession(spec) { StartError = StartError };
        Created.Add(session);
        return session;
    }
}

/// <summary>Stands for the permission broker: a test raises its events; answers are recorded and accepted.</summary>
public sealed class FakePermissionEvents : IPermissionEvents
{
    public event EventHandler<PermissionAsked>? PermissionAsked;

    public event EventHandler<PermissionWithdrawn>? PermissionWithdrawn;

    public List<(string RequestId, PermissionAnswer Answer)> Answers { get; } = [];

    public bool Answer(string requestId, PermissionAnswer answer)
    {
        Answers.Add((requestId, answer));
        return true;
    }

    public void Ask(PermissionAsked asked) => PermissionAsked?.Invoke(this, asked);

    public void Withdraw(PermissionWithdrawn withdrawn) => PermissionWithdrawn?.Invoke(this, withdrawn);
}

/// <summary>Records what is asked of the workspace source.</summary>
public sealed class FakeWorkspaceSource : IWorkspaceSource
{
    public List<(string Repository, string ExePath)> Opened { get; } = [];

    public int Refreshes { get; private set; }

    public Task OpenAsync(string repository, string exePath, CancellationToken cancellationToken = default)
    {
        Opened.Add((repository, exePath));
        return Task.CompletedTask;
    }

    public Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        Refreshes++;
        return Task.CompletedTask;
    }
}

/// <summary>
/// Answers every git run with exit code 0 and no output (every branch merged); <see cref="Hold"/> keeps runs open until
/// <see cref="Release"/>, so a test can trigger during a run.
/// </summary>
public sealed class GatedGitRunner : IProcessRunner
{
    private readonly object _lock = new();
    private TaskCompletionSource _gate = Opened();
    private int _running;

    public List<ProcessRequest> Requests { get; } = [];

    /// <summary>The fetch runs so far: one per merge check.</summary>
    public int Fetches
    {
        get
        {
            lock (_lock)
            {
                return Requests.Count(r => r.Arguments.FirstOrDefault() == "fetch");
            }
        }
    }

    /// <summary>The log runs so far: the last git call of a check, one per pr workspace.</summary>
    public int Logs
    {
        get
        {
            lock (_lock)
            {
                return Requests.Count(r => r.Arguments.FirstOrDefault() == "log");
            }
        }
    }

    public int Running => Volatile.Read(ref _running);

    public int MaxRunning { get; private set; }

    public void Hold() => _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Release() => _gate.TrySetResult();

    public async Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            Requests.Add(request);
            _running++;
            MaxRunning = Math.Max(MaxRunning, _running);
        }

        try
        {
            await _gate.Task.ConfigureAwait(false);
            return new ProcessResult(true, 0, string.Empty, string.Empty, false);
        }
        finally
        {
            lock (_lock)
            {
                _running--;
            }
        }
    }

    private static TaskCompletionSource Opened()
    {
        var open = new TaskCompletionSource();
        open.SetResult();
        return open;
    }
}

/// <summary>Passes runs to another runner and records them.</summary>
public sealed class RecordingProcessRunner(IProcessRunner inner) : IProcessRunner
{
    private readonly List<ProcessRequest> _requests = [];

    public IReadOnlyList<ProcessRequest> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
    {
        lock (_requests)
        {
            _requests.Add(request);
        }

        return inner.RunAsync(request, cancellationToken);
    }
}
