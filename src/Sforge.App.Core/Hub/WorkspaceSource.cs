using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Hub;

/// <summary>Keeps the hub's workspace slice current from <c>sforge list --json</c> (refresh-trigger decision).</summary>
public interface IWorkspaceSource
{
    /// <summary>
    /// Opens a repository with the exe its environment check used; the same repository again only refreshes. An empty exe
    /// is not known yet: the repository is open, and nothing is read until it is opened again with one.
    /// </summary>
    Task OpenAsync(string repository, string exePath, CancellationToken cancellationToken = default);

    /// <summary>Runs the list again (window activated, refresh button); queued behind a run in progress.</summary>
    Task RefreshAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs <c>sforge list</c> on open, 300 ms after the last file event of a burst, every 60 s, after the app ended a
/// workspace, and on request; runs never overlap, and triggers during a run queue one more run. While a terminal's agent
/// works or waits it also lists quietly 10 s after the last run (relist-interval): an interrupt or a kill writes no
/// file. While the app is not in front and no agent waits it does so after 30 s, and at once when the app comes to the
/// front (background-interval). The hub and the details hear of a quiet run only when it brings something new.
/// </summary>
public sealed class WorkspaceSource : IWorkspaceSource, IDisposable
{
    public static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(300);
    public static readonly TimeSpan SafetyInterval = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan ActiveInterval = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan BackgroundInterval = TimeSpan.FromSeconds(30);

    // sforge list takes about 0.7 s; the limit only stops a hung exe.
    private static readonly TimeSpan ListTimeout = TimeSpan.FromSeconds(30);

    private readonly ForgeHub _hub;
    private readonly IProcessRunner _runner;
    private readonly IRepositoryWatcher _watcher;
    private readonly TimeProvider _time;
    private readonly ITimer _debounce;
    private readonly ITimer _safety;
    private readonly ITimer _active;
    private readonly WorkspaceDetailSource? _details;
    private readonly IAppForeground? _foreground;
    private readonly object _lock = new();

    // The triggers since the current run started: the next run completes them all.
    private List<TaskCompletionSource> _waiting = [];
    private string? _repository;
    private string _exePath = string.Empty;
    private bool _running;
    private bool _disposed;

    // What the terminals' agents do in the last list that succeeded: Waiting when any waits. The run loop writes it.
    private volatile AgentActivity _terminals = AgentActivity.Idle;

    /// <param name="details">The detail source this source hands the exe and every list to; null reads no details.</param>
    /// <param name="foreground">Whether the app is in front; null counts as always in front.</param>
    public WorkspaceSource(
        ForgeHub hub,
        IProcessRunner runner,
        IRepositoryWatcher watcher,
        TimeProvider time,
        WorkspaceDetailSource? details = null,
        IAppForeground? foreground = null)
    {
        ArgumentNullException.ThrowIfNull(watcher);
        ArgumentNullException.ThrowIfNull(time);
        _hub = hub;
        _runner = runner;
        _watcher = watcher;
        _time = time;
        _details = details;
        _foreground = foreground;
        _debounce = time.CreateTimer(OnTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _safety = time.CreateTimer(OnTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _active = time.CreateTimer(OnActiveTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        watcher.Changed += OnFileEvent;
        hub.Changed += OnHubChanged;
        if (foreground is not null)
        {
            foreground.Changed += OnForegroundChanged;
        }
    }

    public Task OpenAsync(string repository, string exePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(repository);
        bool opened;
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            opened = !RepositoryPaths.Same(_repository, repository);
            _repository = repository;
            _exePath = exePath ?? string.Empty;
        }

        _details?.Open(repository, exePath ?? string.Empty);
        if (opened)
        {
            _hub.Apply(new RepositoryOpened(repository, _time.GetUtcNow()));
        }

        _safety.Change(SafetyInterval, SafetyInterval);
        return Trigger().WaitAsync(cancellationToken);
    }

    public Task RefreshAsync(CancellationToken cancellationToken = default) => Trigger().WaitAsync(cancellationToken);

    public void Dispose()
    {
        List<TaskCompletionSource> waiting;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            waiting = _waiting;
            _waiting = [];
        }

        if (_foreground is not null)
        {
            _foreground.Changed -= OnForegroundChanged;
        }

        _hub.Changed -= OnHubChanged;
        _watcher.Changed -= OnFileEvent;
        _debounce.Dispose();
        _safety.Dispose();
        _active.Dispose();
        _watcher.Dispose();
        foreach (var waiter in waiting)
        {
            waiter.TrySetResult();
        }
    }

    private static WorkspaceInfo ToWorkspace(WorkshopSummary workshop) => new(
        workshop.Id ?? string.Empty,
        workshop.Title ?? string.Empty,
        workshop.Type ?? string.Empty,
        workshop.Phase ?? string.Empty,
        workshop.Branch ?? string.Empty,
        workshop.Path ?? string.Empty,
        ToActivity(workshop.State),
        workshop.StateUpdatedAt)
    {
        Sessions = workshop.Sessions is { } sessions
            ? new(sessions.Where(s => s is not null).Select(s => new ListedSession(s.Id, ToActivity(s.State), s.UpdatedAt) { Role = s.Role }))
            : null,
    };

    private static AgentActivity ToActivity(string? state) =>
        string.Equals(state, "running", StringComparison.OrdinalIgnoreCase) ? AgentActivity.Running
        : string.Equals(state, "waiting", StringComparison.OrdinalIgnoreCase) ? AgentActivity.Waiting
        : AgentActivity.Idle;

    // A run starts unless one is running; then the trigger waits for the run after it. Never throws.
    private Task Trigger()
    {
        var waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lock)
        {
            if (_disposed || _repository is null)
            {
                return Task.CompletedTask;
            }

            _waiting.Add(waiter);
            if (_running)
            {
                return waiter.Task;
            }

            _running = true;
        }

        _ = Task.Run(() => RunLoopAsync(quiet: false));
        return waiter.Task;
    }

    // A quiet first run completes no trigger: one that came during it gets the run after it. The triggers of a run
    // complete once the loop has decided what follows it, so a refresh that completed has armed the quiet timer.
    private async Task RunLoopAsync(bool quiet)
    {
        List<TaskCompletionSource> done = [];
        while (true)
        {
            List<TaskCompletionSource> waiters = [];
            string? repository = null;
            var exePath = string.Empty;
            lock (_lock)
            {
                if (_disposed || (!quiet && _waiting.Count == 0) || _repository is null)
                {
                    _running = false;

                    // The wait starts when the last run has ended: a tick during the runs found _running set and was
                    // dropped. Armed under the lock, so a later loop's end cannot be overtaken by this one's.
                    if (!_disposed)
                    {
                        _active.Change(QuietInterval(), Timeout.InfiniteTimeSpan);
                    }
                }
                else
                {
                    waiters = quiet ? [] : _waiting;
                    _waiting = quiet ? _waiting : [];
                    repository = _repository;
                    exePath = _exePath;
                }
            }

            foreach (var waiter in done)
            {
                waiter.TrySetResult();
            }

            if (repository is null)
            {
                return;
            }

            await RunOnceAsync(repository, exePath, quiet).ConfigureAwait(false);
            quiet = false;
            done = waiters;
        }
    }

    private async Task RunOnceAsync(string repository, string exePath, bool quiet)
    {
        if (exePath.Length == 0)
        {
            return;
        }

        if (!quiet)
        {
            _hub.Apply(new ListStarted(_time.GetUtcNow()) { Repository = repository });
        }

        // Null while the hub does not hold the repository yet: nothing of it can end before the hub does.
        var ends = _hub.State.In(repository)?.Ends;
        SourceInput result;
        IReadOnlyList<string>? paths = null;
        try
        {
            var list = await new SforgeCli(exePath, _runner, ListTimeout).ListAsync(repository).ConfigureAwait(false);
            if (list.Status == CliStatus.Ok && list.Value is { } workshops)
            {
                var workspaces = workshops.Select(ToWorkspace).ToArray();
                paths = [.. workspaces.Select(w => w.Path).Where(p => p.Length > 0)];
                result = new WorkspacesListed(workspaces, _time.GetUtcNow());
            }
            else
            {
                result = new ListFailed(list.Message, _time.GetUtcNow());
            }
        }
        catch (Exception ex)
        {
            // A failed run is reported on the page; it must not end the run loop.
            result = new ListFailed(ex.Message, _time.GetUtcNow());
        }

        // Another repository was opened, or the app ended a workspace, during the run: drop this result, the run queued by
        // that follows. The hub drops one that an end overtakes from here on.
        if (!IsCurrent(repository) || (ends is not null && _hub.State.In(repository)?.Ends != ends))
        {
            return;
        }

        // A run that failed says nothing about the agents: what the last list said still holds. The end of the loop arms
        // the quiet timer by it.
        var listed = result as WorkspacesListed;
        _terminals = listed is null ? _terminals : TerminalsOf(listed.Workspaces);

        // The 60 s list reports a failure that lasts.
        if (quiet && (listed is null || (_hub.State.Error is null && listed.Workspaces.SequenceEqual(_hub.State.Workspaces))))
        {
            return;
        }

        _hub.Apply(result with { Repository = repository, Ends = ends });
        if (listed is not null)
        {
            _details?.Listed(repository, listed.Workspaces);
        }

        if (paths is not null)
        {
            try
            {
                _watcher.Watch(repository, paths);
            }
            catch (Exception ex)
            {
                // A watch that cannot start leaves the 60 s refresh; report it and go on.
                _hub.Apply(new ListFailed(ex.Message, _time.GetUtcNow()) { Repository = repository });
            }
        }
    }

    // Only a list that names its sessions is worth asking again: without them an interrupt does not show in it.
    private AgentActivity TerminalsOf(IReadOnlyList<WorkspaceInfo> workspaces)
    {
        var state = _hub.State;
        var activities = workspaces.Where(w => w.Sessions is not null).Select(w => WorkspaceSessions.TerminalAgentOf(state, w)?.Activity).ToList();
        return activities.Contains(AgentActivity.Waiting) ? AgentActivity.Waiting
            : activities.Contains(AgentActivity.Running) ? AgentActivity.Running
            : AgentActivity.Idle;
    }

    // No hook tells that a permission was given: only a list does, and until then the agent's next prompt looks like the
    // same one and gets no notice. So an agent that waits keeps the short interval in the background too.
    private TimeSpan QuietInterval() => _terminals switch
    {
        AgentActivity.Idle => Timeout.InfiniteTimeSpan,
        AgentActivity.Running when _foreground is { IsForeground: false } => BackgroundInterval,
        _ => ActiveInterval,
    };

    private bool IsCurrent(string repository)
    {
        lock (_lock)
        {
            return !_disposed && RepositoryPaths.Same(_repository, repository);
        }
    }

    // ended-event: the repository is read again. The hub calls this under its own lock, so nothing here may apply an input
    // while it holds _lock.
    private void OnHubChanged(object? sender, HubChangedEventArgs e)
    {
        if (e.Input is WorkspaceEnded ended && IsCurrent(ended.Repository))
        {
            _ = Trigger();
        }
    }

    private void OnTimer(object? state) => _ = Trigger();

    // The developer looks again: what the longer interval left behind is read now. A run that is on arms the timer itself.
    private void OnForegroundChanged(object? sender, EventArgs e)
    {
        lock (_lock)
        {
            if (!_disposed && !_running && _foreground!.IsForeground && _terminals != AgentActivity.Idle)
            {
                _active.Change(TimeSpan.Zero, Timeout.InfiniteTimeSpan);
            }
        }
    }

    // Dropped while a run is on: the end of its loop arms the timer again.
    private void OnActiveTimer(object? state)
    {
        lock (_lock)
        {
            if (_disposed || _running)
            {
                return;
            }

            _running = true;
        }

        _ = Task.Run(() => RunLoopAsync(quiet: true));
    }

    private void OnFileEvent(object? sender, EventArgs e)
    {
        // A recorded result changes no list column; the detail source reads it.
        if (e is WorkspaceFileEventArgs { File: WorkspaceFile.Verify })
        {
            return;
        }

        try
        {
            // Every event restarts the wait, so a burst ends in one run 300 ms after its last event.
            _debounce.Change(Debounce, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // An event that raced Dispose: nothing to refresh any more.
        }
    }
}
