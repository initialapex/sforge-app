using Sforge.App.Core.Checks;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Review;

namespace Sforge.App.Core.Hub;

/// <summary>Keeps the hub's details slice current (detail-refresh decision).</summary>
public interface IWorkspaceDetailSource
{
    /// <summary>
    /// Reads one workspace now (the detail page opened). Completes when the result has been handed to the hub: a hub
    /// without a context holds it already; a hub on the UI context applies it before any continuation posted later
    /// there, so an await on the UI thread sees it.
    /// </summary>
    Task RefreshDetailAsync(string workspaceId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs <c>sforge req show</c> and <c>sforge verify list</c> in a workspace's worktree when the workspace is new, its list
/// row changed, a file of its <c>.sforge</c> folder that <see cref="IRepositoryWatcher"/> reports changed, or a screen asks; re-runs <c>verify list</c> on every
/// list for workspaces in phase verify, integrate, or pr. Every read also reads the review stops and their answers
/// (stop-data-flow decision), the handoff of the manual checks (handoff-state decision) and the project's run command. At most <see cref="MaxProcesses"/> processes run at once,
/// reads of one workspace never overlap, and triggers during a read queue one more.
/// </summary>
public sealed class WorkspaceDetailSource : IWorkspaceDetailSource, IDisposable
{
    public const int MaxProcesses = 4;

    // req show and verify list take well under a second; the limit only stops a hung exe.
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(30);

    // The phases whose verification results change without a list column changing.
    private static readonly HashSet<string> LatePhases = new(["verify", "integrate", "pr"], StringComparer.OrdinalIgnoreCase);

    private readonly ForgeHub _hub;
    private readonly IProcessRunner _runner;
    private readonly IRepositoryWatcher _watcher;
    private readonly TimeProvider _time;
    private readonly IReviewStopStore _stops;
    private readonly ICheckHandoffStore _handoffs;
    private readonly ITimer _debounce;
    private readonly SemaphoreSlim _slots = new(MaxProcesses, MaxProcesses);
    private readonly object _lock = new();

    // The last list of the current repository, by workspace id.
    private readonly Dictionary<string, WorkspaceInfo> _listed = new(StringComparer.Ordinal);

    // Workspaces with a read running or queued; an entry leaves when its read loop ends.
    private readonly Dictionary<string, Reader> _readers = new(StringComparer.Ordinal);

    // File events since the debounce wait started, by workspace id.
    private readonly Dictionary<string, ReadKind> _pending = new(StringComparer.Ordinal);

    private string? _repository;
    private string _exePath = string.Empty;

    // Changes with every new repository: results of reads started before are dropped.
    private int _generation;
    private bool _disposed;

    public WorkspaceDetailSource(
        ForgeHub hub, IProcessRunner runner, IRepositoryWatcher watcher, TimeProvider time, IReviewStopStore? stops = null, ICheckHandoffStore? handoffs = null)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(watcher);
        ArgumentNullException.ThrowIfNull(time);
        _hub = hub;
        _runner = runner;
        _watcher = watcher;
        _time = time;
        _stops = stops ?? new ReviewStopStore(time);
        _handoffs = handoffs ?? new CheckHandoffStore();
        _debounce = time.CreateTimer(OnTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        watcher.Changed += OnFileEvent;
    }

    /// <summary>What a read runs: Verify is <c>verify list</c> only, Full is <c>req show</c> and <c>verify list</c>.</summary>
    private enum ReadKind
    {
        None,
        Verify,
        Full,
    }

    public Task RefreshDetailAsync(string workspaceId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(workspaceId);
        var waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Schedule(workspaceId, ReadKind.Full, waiter);
        return waiter.Task.WaitAsync(cancellationToken);
    }

    public void Dispose()
    {
        List<TaskCompletionSource> waiters;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _pending.Clear();
            waiters = TakeQueuedWaiters();
        }

        _watcher.Changed -= OnFileEvent;
        _debounce.Dispose();
        Complete(waiters);
    }

    /// <summary>The workspace source opened a repository with this exe; reads of another repository end.</summary>
    internal void Open(string repository, string exePath)
    {
        List<TaskCompletionSource> waiters = [];
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _exePath = exePath ?? string.Empty;
            if (RepositoryPaths.Same(_repository, repository))
            {
                return;
            }

            _repository = repository;
            _generation++;
            _listed.Clear();
            _pending.Clear();
            waiters = TakeQueuedWaiters();
        }

        Complete(waiters);
    }

    /// <summary>A list of <paramref name="repository"/> succeeded: read what is new or changed, re-verify late phases.</summary>
    internal void Listed(string repository, IReadOnlyList<WorkspaceInfo> workspaces)
    {
        ArgumentNullException.ThrowIfNull(workspaces);
        var reads = new List<(string Id, ReadKind Kind)>();
        List<TaskCompletionSource> waiters = [];
        lock (_lock)
        {
            if (_disposed || !RepositoryPaths.Same(_repository, repository))
            {
                return;
            }

            var next = new Dictionary<string, WorkspaceInfo>(StringComparer.Ordinal);
            foreach (var workspace in workspaces)
            {
                if (!next.TryAdd(workspace.Id, workspace))
                {
                    continue;
                }

                if (!_listed.TryGetValue(workspace.Id, out var before) || before != workspace)
                {
                    reads.Add((workspace.Id, ReadKind.Full));
                }
                else if (LatePhases.Contains(workspace.Phase))
                {
                    reads.Add((workspace.Id, ReadKind.Verify));
                }
            }

            // Forget the workspaces that are gone: their queued reads and file events end here.
            foreach (var id in _listed.Keys.Where(id => !next.ContainsKey(id)).ToList())
            {
                _pending.Remove(id);
                if (_readers.TryGetValue(id, out var reader))
                {
                    waiters.AddRange(reader.TakeQueued());
                }
            }

            _listed.Clear();
            foreach (var (id, workspace) in next)
            {
                _listed.Add(id, workspace);
            }
        }

        Complete(waiters);
        foreach (var (id, kind) in reads)
        {
            Schedule(id, kind, null);
        }
    }

    private static void Complete(List<TaskCompletionSource> waiters)
    {
        foreach (var waiter in waiters)
        {
            waiter.TrySetResult();
        }
    }

    // Under _lock: the queued reads of every workspace end without running.
    private List<TaskCompletionSource> TakeQueuedWaiters() => [.. _readers.Values.SelectMany(r => r.TakeQueued())];

    // Queues a read of a listed workspace and starts its read loop unless one runs; the waiter, if any, completes when
    // the queued read has ended (at once when there is nothing to read).
    private void Schedule(string id, ReadKind kind, TaskCompletionSource? waiter)
    {
        lock (_lock)
        {
            if (!_disposed && _listed.TryGetValue(id, out var workspace) && workspace.Path.Length > 0)
            {
                if (!_readers.TryGetValue(id, out var reader))
                {
                    reader = new Reader();
                    _readers.Add(id, reader);
                }

                reader.Queue(kind, waiter);
                if (!reader.Running)
                {
                    reader.Running = true;
                    _ = Task.Run(() => ReadLoopAsync(id, reader));
                }

                return;
            }
        }

        waiter?.TrySetResult();
    }

    private async Task ReadLoopAsync(string id, Reader reader)
    {
        while (true)
        {
            ReadKind kind;
            List<TaskCompletionSource> waiters;
            string path;
            string exePath;
            string? repository;
            int generation;
            lock (_lock)
            {
                kind = reader.Kind;
                waiters = reader.TakeQueued();
                if (_disposed || kind == ReadKind.None || !_listed.TryGetValue(id, out var workspace))
                {
                    _readers.Remove(id);
                    reader.Running = false;
                    kind = ReadKind.None;
                    path = exePath = string.Empty;
                    repository = null;
                    generation = 0;
                }
                else
                {
                    path = workspace.Path;
                    exePath = _exePath;
                    repository = _repository;
                    generation = _generation;
                }
            }

            if (kind == ReadKind.None)
            {
                Complete(waiters);
                return;
            }

            var result = await ReadAsync(id, path, repository, exePath, kind).ConfigureAwait(false);
            if (IsCurrent(generation))
            {
                _hub.Apply(result with { Repository = repository });
            }

            Complete(waiters);
        }
    }

    // One read: req show (Full only), then verify list, each in a process slot. Never throws.
    private async Task<SourceInput> ReadAsync(string id, string path, string? repository, string exePath, ReadKind kind)
    {
        try
        {
            var cli = new SforgeCli(exePath, _runner, ReadTimeout);
            ReqView? req = null;
            if (kind == ReadKind.Full)
            {
                var show = await InSlotAsync(() => cli.ReqShowAsync(path)).ConfigureAwait(false);
                if (show.Status != CliStatus.Ok)
                {
                    return new DetailsFailed(id, show.Message, _time.GetUtcNow());
                }

                req = show.Value;
            }

            var verify = await InSlotAsync(() => cli.VerifyListAsync(path)).ConfigureAwait(false);
            return verify.Status == CliStatus.Ok
                ? new DetailsRead(id, req, verify.Value, _time.GetUtcNow())
                {
                    Stops = _stops.ReadStops(path),
                    StopAnswers = _stops.ReadAnswers(path),
                    Handoff = _handoffs.Read(path),
                    RunCommand = RunCommand.Read(path, repository),
                }
                : new DetailsFailed(id, verify.Message, _time.GetUtcNow());
        }
        catch (Exception ex)
        {
            // A failed read is shown on the workspace; it must not end the read loop.
            return new DetailsFailed(id, ex.Message, _time.GetUtcNow());
        }
    }

    private async Task<T> InSlotAsync<T>(Func<Task<T>> run)
    {
        await _slots.WaitAsync().ConfigureAwait(false);
        try
        {
            return await run().ConfigureAwait(false);
        }
        finally
        {
            _slots.Release();
        }
    }

    private bool IsCurrent(int generation)
    {
        lock (_lock)
        {
            return !_disposed && generation == _generation;
        }
    }

    private void OnFileEvent(object? sender, EventArgs e)
    {
        if (e is not WorkspaceFileEventArgs { File: not WorkspaceFile.Session } changed)
        {
            return;
        }

        var kind = changed.File == WorkspaceFile.Req ? ReadKind.Full : ReadKind.Verify;
        var path = Path.TrimEndingDirectorySeparator(changed.WorkspacePath);
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            var id = _listed.Values
                .FirstOrDefault(w => string.Equals(Path.TrimEndingDirectorySeparator(w.Path), path, StringComparison.OrdinalIgnoreCase))?.Id;
            if (id is null)
            {
                return;
            }

            _pending[id] = _pending.TryGetValue(id, out var before) && before > kind ? before : kind;
        }

        try
        {
            // Every event restarts the wait, so a burst ends in one read per workspace 300 ms after its last event.
            _debounce.Change(WorkspaceSource.Debounce, Timeout.InfiniteTimeSpan);
        }
        catch (ObjectDisposedException)
        {
            // An event that raced Dispose: nothing to read any more.
        }
    }

    private void OnTimer(object? state)
    {
        List<KeyValuePair<string, ReadKind>> reads;
        lock (_lock)
        {
            reads = [.. _pending];
            _pending.Clear();
        }

        foreach (var (id, kind) in reads)
        {
            Schedule(id, kind, null);
        }
    }

    /// <summary>The read state of one workspace; guarded by the source's lock.</summary>
    private sealed class Reader
    {
        private List<TaskCompletionSource> _waiters = [];

        /// <summary>True while a read loop runs for the workspace.</summary>
        public bool Running { get; set; }

        /// <summary>The queued read: the strongest kind asked for since the last read started; None when nothing is queued.</summary>
        public ReadKind Kind { get; private set; }

        public void Queue(ReadKind kind, TaskCompletionSource? waiter)
        {
            Kind = kind > Kind ? kind : Kind;
            if (waiter is not null)
            {
                _waiters.Add(waiter);
            }
        }

        /// <summary>Takes the queued read: its waiters complete when the caller has run it (or dropped it).</summary>
        public List<TaskCompletionSource> TakeQueued()
        {
            var waiters = _waiters;
            _waiters = [];
            Kind = ReadKind.None;
            return waiters;
        }
    }
}
