using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

public sealed class WorkspaceSourceTests : IDisposable
{
    private const string Exe = @"C:\t\sforge.exe";
    private const string Repo = @"C:\work\repo";
    private const string PathA = @"C:\work\repo\.claude\worktrees\20261210-a";
    private const string PathB = @"C:\work\repo\.claude\worktrees\20261210-b";

    private const string ListJson = """
        {
          "exitCode": 0,
          "message": "...",
          "data": { "workshops": [
            { "id": "20261210-a", "title": "A", "type": "feat", "phase": "implement", "branch": "feat/a", "path": "C:\\work\\repo\\.claude\\worktrees\\20261210-a", "state": "running", "stateUpdatedAt": "2026-12-10T10:00:00+08:00" },
            { "id": "20261210-b", "title": "B", "type": "fix", "phase": "spec", "branch": "fix/b", "path": "C:\\work\\repo\\.claude\\worktrees\\20261210-b", "state": "idle", "stateUpdatedAt": null }
          ] }
        }
        """;

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.FromHours(8)));
    private readonly ForgeHub _hub = new(null);
    private readonly FakeRepositoryWatcher _watcher = new();
    private readonly GatedProcessRunner _runner = new(ListJson);
    private readonly WorkspaceSource _source;
    private readonly List<HubState> _states = [];
    private readonly List<HubChange> _changes = [];

    public WorkspaceSourceTests()
    {
        _source = new WorkspaceSource(_hub, _runner, _watcher, _time);
        _hub.Changed += (_, e) =>
        {
            _states.Add(e.State);
            _changes.AddRange(e.Changes);
        };
    }

    public void Dispose() => _source.Dispose();

    [Fact]
    [Trait("AC", "workspaces.refresh-triggers")]
    public async Task Open_ListsOnceInTheRepository_AndWatchesTheWorkspaces()
    {
        await _source.OpenAsync(Repo, Exe);

        var run = Assert.Single(_runner.Requests);
        Assert.Equal(Exe, run.FileName);
        Assert.Equal(["list", "--json"], run.Arguments);
        Assert.Equal(Repo, run.WorkingDirectory);

        Assert.Equal(
            [(Repo, false, false), (Repo, false, true), (Repo, true, false)],
            _states.Select(s => (s.RepositoryPath, s.Loaded, s.Refreshing)));
        var a = _hub.State.Workspaces[0];
        Assert.Equal(new WorkspaceInfo("20261210-a", "A", "feat", "implement", "feat/a", PathA, AgentActivity.Running,
            new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.FromHours(8))), a);
        Assert.Equal(AgentActivity.Idle, _hub.State.Workspaces[1].Activity);
        Assert.Null(_hub.State.Workspaces[1].ActivityUpdatedAt);

        var (repository, paths) = _watcher.Watched[^1];
        Assert.Equal(Repo, repository);
        Assert.Equal([PathA, PathB], paths);
    }

    // The environment check that finds the exe still runs.
    [Fact]
    public async Task Open_WithoutAnExe_ReadsNothing_UntilItIsOpenedWithOne()
    {
        await _source.OpenAsync(Repo, string.Empty);
        await _source.RefreshAsync();

        Assert.Empty(_runner.Requests);
        Assert.Equal((Repo, false, null), (_hub.State.RepositoryPath, _hub.State.Refreshing, _hub.State.Error));

        await _source.OpenAsync(Repo, Exe);

        Assert.Equal(Exe, Assert.Single(_runner.Requests).FileName);
        Assert.True(_hub.State.Loaded);
    }

    [Fact]
    [Trait("AC", "workspaces.refresh-triggers")]
    public async Task FileEventBurst_RunsOnce_300msAfterTheLastEvent()
    {
        await _source.OpenAsync(Repo, Exe);
        _runner.Requests.Clear();

        for (var i = 0; i < 5; i++)
        {
            _watcher.Raise();
            _time.Advance(TimeSpan.FromMilliseconds(20));
        }

        // The last event came 20 ms ago: nothing until 300 ms after it.
        _time.Advance(TimeSpan.FromMilliseconds(279));
        Assert.Empty(_runner.Requests);
        _time.Advance(TimeSpan.FromMilliseconds(2));
        await WaitUntil(() => _runner.Requests.Count == 1 && !_hub.State.Refreshing);

        _time.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Single(_runner.Requests);
    }

    [Fact]
    [Trait("AC", "workspaces.refresh-triggers")]
    public async Task Every60Seconds_RunsOnce()
    {
        await _source.OpenAsync(Repo, Exe);
        _runner.Requests.Clear();

        _time.Advance(TimeSpan.FromSeconds(59));
        Assert.Empty(_runner.Requests);
        _time.Advance(TimeSpan.FromSeconds(1));

        await WaitUntil(() => _runner.Requests.Count == 1);
    }

    [Fact]
    [Trait("AC", "workspaces.refresh-triggers")]
    public async Task Refresh_RunsOnce()
    {
        await _source.OpenAsync(Repo, Exe);
        _runner.Requests.Clear();

        await _source.RefreshAsync();

        Assert.Single(_runner.Requests);
    }

    [Fact]
    [Trait("AC", "workspaces.refresh-triggers")]
    public async Task TriggersDuringARun_QueueOneMoreRun_NeverTwoAtOnce()
    {
        await _source.OpenAsync(Repo, Exe);
        _runner.Requests.Clear();
        _runner.Hold();

        var first = _source.RefreshAsync();
        await WaitUntil(() => _runner.Running == 1);
        var second = _source.RefreshAsync();
        _watcher.Raise();
        _time.Advance(TimeSpan.FromMilliseconds(400));
        var third = _source.RefreshAsync();
        _runner.Release();
        await Task.WhenAll(first, second, third);

        Assert.Equal(2, _runner.Requests.Count);
        Assert.Equal(1, _runner.MaxRunning);
    }

    [Fact]
    [Trait("AC", "workspaces.refresh-triggers")]
    public async Task CliError_TellsTheHubListFailed()
    {
        await _source.OpenAsync(Repo, Exe);
        _runner.Answer = FakeProcessRunner.Exited(1, """{ "exitCode": 1, "message": "boom", "data": null }""");

        await _source.RefreshAsync();

        Assert.Equal("boom", _hub.State.Error);
        Assert.Equal(2, _hub.State.Workspaces.Count);
        Assert.False(_hub.State.Refreshing);
    }

    [Fact]
    [Trait("AC", "workspaces.refresh-triggers")]
    public async Task ExeThatDoesNotStart_TellsTheHubListFailed()
    {
        _runner.Answer = ProcessResult.NotStarted;

        await _source.OpenAsync(Repo, Exe);

        Assert.NotNull(_hub.State.Error);
        Assert.Contains(Exe, _hub.State.Error, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "workspaces.refresh-triggers")]
    public async Task OpeningTheSameRepositoryAgain_OnlyRefreshes()
    {
        await _source.OpenAsync(Repo, Exe);
        _runner.Requests.Clear();
        _states.Clear();

        await _source.OpenAsync(Repo, Exe);

        Assert.Single(_runner.Requests);
        Assert.Single(_changes.OfType<RepositoryChanged>());
        Assert.All(_states, s => Assert.Equal(2, s.Workspaces.Count));
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    /// <summary>Records watch requests; a test raises file events.</summary>
    private sealed class FakeRepositoryWatcher : IRepositoryWatcher
    {
        public event EventHandler? Changed;

        public List<(string Repository, IReadOnlyList<string> Paths)> Watched { get; } = [];

        public void Watch(string repository, IReadOnlyList<string> workspacePaths) => Watched.Add((repository, [.. workspacePaths]));

        public void Raise() => Changed?.Invoke(this, EventArgs.Empty);

        public void Dispose()
        {
        }
    }

    /// <summary>Answers every run with <see cref="Answer"/>; <see cref="Hold"/> keeps runs open until <see cref="Release"/>.</summary>
    private sealed class GatedProcessRunner(string listJson) : IProcessRunner
    {
        private readonly object _lock = new();
        private TaskCompletionSource _gate = Open();
        private int _running;

        public List<ProcessRequest> Requests { get; } = [];

        public ProcessResult Answer { get; set; } = FakeProcessRunner.Exited(0, listJson);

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
                return Answer;
            }
            finally
            {
                lock (_lock)
                {
                    _running--;
                }
            }
        }

        private static TaskCompletionSource Open()
        {
            var open = new TaskCompletionSource();
            open.SetResult();
            return open;
        }
    }
}
