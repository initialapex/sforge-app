using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Hub;

/// <summary>Tells the hub which workspaces in phase pr are merged into the base branch (close-section, merge-source).</summary>
public interface IMergeSource
{
    /// <summary>Opens a repository: checks once when the hub lists a workspace in phase pr, then every 5 minutes while one is.</summary>
    Task OpenAsync(string repository, CancellationToken cancellationToken = default);

    /// <summary>Checks now (window activated); queued behind a check in progress.</summary>
    Task CheckAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs, in the opened repository, <c>git fetch &lt;remote&gt; &lt;base&gt;</c> (GIT_TERMINAL_PROMPT=0, 60 s limit), then for
/// each workspace in phase pr <c>git log --format=%h &lt;branch&gt; --not &lt;base&gt; &lt;remote&gt;/&lt;base&gt;</c>; an empty output
/// marks it merged. Remote and base come from <c>.sforge.json</c> (defaults origin and develop). Checks never
/// overlap; triggers during a check queue one more.
/// </summary>
public sealed class MergeSource : IMergeSource, IDisposable
{
    /// <summary>How often the merges are checked while a workspace is in phase pr.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    /// <summary>The limit of one fetch.</summary>
    public static readonly TimeSpan FetchTimeout = TimeSpan.FromSeconds(60);

    // rev-parse and log read local refs only; the limit only stops a hung git.
    private static readonly TimeSpan LocalTimeout = TimeSpan.FromSeconds(30);

    private static readonly IReadOnlyDictionary<string, string> NoPrompt = new Dictionary<string, string> { ["GIT_TERMINAL_PROMPT"] = "0" };

    private readonly ForgeHub _hub;
    private readonly IProcessRunner _runner;
    private readonly TimeProvider _time;
    private readonly ITimer _timer;
    private readonly object _lock = new();

    // The triggers since the current check started: the next check completes them all.
    private List<TaskCompletionSource> _waiting = [];
    private HashSet<string> _seenPr = new(StringComparer.Ordinal);
    private string? _repository;
    private bool _running;
    private bool _disposed;

    public MergeSource(ForgeHub hub, IProcessRunner runner, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(time);
        _hub = hub;
        _runner = runner;
        _time = time;
        _timer = time.CreateTimer(OnTimer, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        hub.Changed += OnHubChanged;
    }

    // Each check reads the settings itself: nothing is awaited here, so the repository opened last is the one that stays.
    public Task OpenAsync(string repository, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(repository);
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _repository = repository;
            _seenPr = new HashSet<string>(StringComparer.Ordinal);
        }

        _timer.Change(Interval, Interval);
        Observe(_hub.State);
        return Task.CompletedTask;
    }

    public Task CheckAsync(CancellationToken cancellationToken = default) => Trigger().WaitAsync(cancellationToken);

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

        _hub.Changed -= OnHubChanged;
        _timer.Dispose();
        foreach (var waiter in waiting)
        {
            waiter.TrySetResult();
        }
    }

    internal static bool IsPr(WorkspaceInfo workspace) => string.Equals(workspace.Phase, "pr", StringComparison.OrdinalIgnoreCase);

    private static string Message(ProcessResult result, string fallback)
    {
        var text = (result.StdErr.Trim().Length > 0 ? result.StdErr : result.StdOut).Trim();
        return text.Length > 0 ? text : fallback;
    }

    private void OnHubChanged(object? sender, HubChangedEventArgs e) => Observe(e.State);

    // A list that brings a workspace into phase pr (the first list after open included) checks once.
    private void Observe(HubState state)
    {
        bool check;
        lock (_lock)
        {
            if (_disposed || _repository is null || !RepositoryPaths.Same(state.RepositoryPath, _repository))
            {
                return;
            }

            var pr = state.Workspaces.Where(IsPr).Select(w => w.Id).ToHashSet(StringComparer.Ordinal);
            check = pr.Any(id => !_seenPr.Contains(id));
            _seenPr = pr;
        }

        if (check)
        {
            _ = Trigger();
        }
    }

    private void OnTimer(object? state)
    {
        if (_hub.State.Workspaces.Any(IsPr))
        {
            _ = Trigger();
        }
    }

    // A check starts unless one is running; then the trigger waits for the check after it. Never throws.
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

        _ = Task.Run(RunLoopAsync);
        return waiter.Task;
    }

    private async Task RunLoopAsync()
    {
        while (true)
        {
            List<TaskCompletionSource> waiters;
            string path;
            lock (_lock)
            {
                if (_disposed || _waiting.Count == 0 || _repository is null)
                {
                    _running = false;
                    return;
                }

                waiters = _waiting;
                _waiting = [];
                path = _repository;
            }

            await CheckOnceAsync(path).ConfigureAwait(false);
            foreach (var waiter in waiters)
            {
                waiter.TrySetResult();
            }
        }
    }

    // The merged list goes in first, then a failed fetch's message (MergesChecked clears the last one). Without a
    // workspace in phase pr nothing is fetched and the merged list is emptied.
    private async Task CheckOnceAsync(string path)
    {
        var state = _hub.State;
        if (!RepositoryPaths.Same(state.RepositoryPath, path))
        {
            return;
        }

        List<string> merged = [];
        string? error = null;
        try
        {
            var pr = state.Workspaces.Where(IsPr).Where(w => w.Branch.Length > 0).ToList();
            if (pr.Count > 0)
            {
                var (remote, baseBranch) = await RepositoryConfig.ReadAsync(path, CancellationToken.None).ConfigureAwait(false);
                var repository = new Repository(path, remote, baseBranch);
                error = await FetchAsync(repository).ConfigureAwait(false);
                merged = await MergedAsync(repository, pr).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            // A check that breaks is reported on the hub; it must not end the check loop.
            error = ex.Message;
        }

        if (!IsCurrent(path))
        {
            return;
        }

        _hub.Apply(new MergesChecked(merged, _time.GetUtcNow()) { Repository = path });
        if (error is not null)
        {
            _hub.Apply(new MergeCheckFailed(error, _time.GetUtcNow()) { Repository = path });
        }
    }

    // null when the fetch worked, otherwise git's message.
    private async Task<string?> FetchAsync(Repository repository)
    {
        var request = new ProcessRequest("git", ["fetch", repository.Remote, repository.BaseBranch], repository.Path, FetchTimeout, NoPrompt);
        var result = await _runner.RunAsync(request).ConfigureAwait(false);
        var command = $"git fetch {repository.Remote} {repository.BaseBranch}";
        return !result.Started ? "git could not be started."
            : result.TimedOut ? $"{command} timed out after {FetchTimeout.TotalSeconds:0} s."
            : result.ExitCode != 0 ? Message(result, $"{command} exited with code {result.ExitCode}.")
            : null;
    }

    // The rule of sforge close: a branch with no commit outside the base refs that exist is merged.
    private async Task<List<string>> MergedAsync(Repository repository, List<WorkspaceInfo> pr)
    {
        List<string> bases = [];
        foreach (var candidate in new[] { "refs/heads/" + repository.BaseBranch, $"refs/remotes/{repository.Remote}/{repository.BaseBranch}" })
        {
            var exists = await GitAsync(repository.Path, ["rev-parse", "--verify", "--quiet", candidate]).ConfigureAwait(false);
            if (exists is { Started: true, TimedOut: false, ExitCode: 0 })
            {
                bases.Add(candidate);
            }
        }

        List<string> merged = [];
        if (bases.Count == 0)
        {
            return merged;
        }

        foreach (var workspace in pr)
        {
            var log = await GitAsync(repository.Path, ["log", "--format=%h", workspace.Branch, "--not", .. bases, "--"]).ConfigureAwait(false);
            if (log is { Started: true, TimedOut: false, ExitCode: 0 } && log.StdOut.Trim().Length == 0)
            {
                merged.Add(workspace.Id);
            }
        }

        return merged;
    }

    private Task<ProcessResult> GitAsync(string repository, IReadOnlyList<string> arguments) =>
        _runner.RunAsync(new ProcessRequest("git", arguments, repository, LocalTimeout, NoPrompt));

    private bool IsCurrent(string path)
    {
        lock (_lock)
        {
            return !_disposed && RepositoryPaths.Same(_repository, path);
        }
    }

    private sealed record Repository(string Path, string Remote, string BaseBranch);
}
