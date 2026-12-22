using Sforge.App.Core.Hub;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The quiet list beside the other triggers, and when it fails (relist-interval).</summary>
public sealed class QuietListTests : IDisposable
{
    private readonly ArmingTimeProvider _time = new(new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.FromHours(8)));
    private readonly ForgeHub _hub = new(null);
    private readonly GatedRunner _runner = new();
    private readonly WorkspaceSource _source;
    // The hub has no context: a run raises Changed on its own thread, so a quiet run may add while a test reads.
    private EventLog<HubInput?> _inputs = new();

    public QuietListTests()
    {
        _source = new WorkspaceSource(_hub, _runner, new NoWatcher(), _time);
        _hub.Changed += (_, e) => _inputs.Add(e.Input);
    }

    public void Dispose() => _source.Dispose();

    [Fact]
    public async Task AQuietRunThatFails_TellsTheHubNothing_AndIsTriedAgain()
    {
        await OpenAsync();
        _runner.Answer = FakeProcessRunner.Exited(1, """{ "exitCode": 1, "message": "boom", "data": null }""");
        var rearmed = _time.NextArmed(WorkspaceSource.ActiveInterval);

        _time.Advance(WorkspaceSource.ActiveInterval);
        await WaitUntil(() => _runner.Runs == 1);

        // The wait starts when the failed run has ended.
        await rearmed;
        _time.Advance(WorkspaceSource.ActiveInterval);

        await WaitUntil(() => _runner.Runs == 2);
        Assert.Empty(_inputs.Events);
    }

    // Time that passes while a run is still going does not count: the wait starts when the run has ended.
    [Fact]
    [Trait("AC", "workspaces.quiet-after-run")]
    public async Task TheQuietList_Waits10sFromTheEndOfTheLastRun()
    {
        await OpenAsync();
        _hub.Changed += (_, e) =>
        {
            if (e.Input is WorkspacesListed)
            {
                _time.Advance(WorkspaceSource.ActiveInterval);
            }
        };
        await _source.RefreshAsync();
        _runner.Runs = 0;

        _time.Advance(WorkspaceSource.ActiveInterval);

        await WaitUntil(() => _runner.Runs == 1);
    }

    [Fact]
    public async Task ARefreshDuringAQuietRun_GetsItsOwnRunAfterIt()
    {
        await OpenAsync();
        _runner.Hold();
        _time.Advance(WorkspaceSource.ActiveInterval);
        await WaitUntil(() => _runner.Runs == 1);

        var refresh = _source.RefreshAsync();
        Assert.Empty(_inputs.Events);
        _runner.Release();
        await refresh;

        Assert.Equal(2, _runner.Runs);
        Assert.Equal(1, _runner.MaxRunning);
        Assert.Collection(_inputs.Events, i => Assert.IsType<ListStarted>(i), i => Assert.IsType<WorkspacesListed>(i));
    }

    // A failed list says nothing about the terminal's agent, so the app goes on asking; the first answer clears the error.
    [Fact]
    public async Task AFailedRefresh_KeepsTheQuietList_WhichClearsTheError()
    {
        await OpenAsync();
        var answer = _runner.Answer;
        _runner.Answer = FakeProcessRunner.Exited(1, """{ "exitCode": 1, "message": "boom", "data": null }""");
        await _source.RefreshAsync();
        Assert.Equal("boom", _hub.State.Error);
        _runner.Answer = answer;

        _time.Advance(WorkspaceSource.ActiveInterval);
        await WaitUntil(() => _runner.Runs == 2 && _hub.State.Error is null);
    }

    // An agent of the app that went on in another workspace's worktree: no state of that workspace shows it otherwise. It
    // is not a terminal's (visiting-agent-label).
    [Fact]
    public async Task AnAppAgentOfAnotherWorkspace_IsShownWhereItWorks()
    {
        await OpenAsync();
        var agent = Guid.Parse("9ea63db2-0000-0000-0000-000000000000");
        _hub.Apply(new AgentSessionOpened(agent, "b", "b-lead", _time.GetUtcNow()));
        _hub.Apply(new MessageSent(agent, "go", _time.GetUtcNow()));

        var status = WorkspaceStatus.Of(_hub.State, _hub.State.Workspaces[0]);
        Assert.Equal((SessionActivity.Working, false), (status.Activity, status.IsTerminal));
        Assert.Equal(OtherAgent.AppChat, WorkspaceSessions.OtherAgentActiveIn(_hub.State, "a"));
    }

    // A terminal's agent works, so the quiet list is armed.
    private async Task OpenAsync()
    {
        await _source.OpenAsync(@"C:\work\repo", @"C:\t\sforge.exe");
        _runner.Runs = 0;

        // A new log, not a cleared one: the open's run has ended, and the handler adds to whichever log the field holds.
        _inputs = new();
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }

    private sealed class NoWatcher : IRepositoryWatcher
    {
        public event EventHandler? Changed
        {
            add { }
            remove { }
        }

        public void Watch(string repository, IReadOnlyList<string> workspacePaths)
        {
        }

        public void Dispose()
        {
        }
    }

    /// <summary>Answers every run with <see cref="Answer"/>; <see cref="Hold"/> keeps runs open until <see cref="Release"/>.</summary>
    private sealed class GatedRunner : IProcessRunner
    {
        private TaskCompletionSource? _gate;
        private int _running;
        private int _runs;

        public ProcessResult Answer { get; set; } = FakeProcessRunner.Exited(0, """
            { "exitCode": 0, "message": "", "data": { "workshops": [
              { "id": "a", "title": "A", "type": "feat", "phase": "spec", "branch": "feat/a", "path": "C:\\work\\repo\\a", "state": "running", "stateUpdatedAt": "2026-12-15T12:00:00+08:00",
                "sessions": [{ "id": "9ea63db2-0000-0000-0000-000000000000", "role": "lead", "state": "running", "updatedAt": "2026-12-15T12:00:00+08:00" }] }
            ] } }
            """);

        public int Runs
        {
            get => Volatile.Read(ref _runs);
            set => Volatile.Write(ref _runs, value);
        }

        public int MaxRunning { get; private set; }

        public void Hold() => _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _gate?.TrySetResult();

        public async Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
        {
            MaxRunning = Math.Max(MaxRunning, Interlocked.Increment(ref _running));
            Interlocked.Increment(ref _runs);
            await (_gate?.Task ?? Task.CompletedTask).ConfigureAwait(false);
            Interlocked.Decrement(ref _running);
            return Answer;
        }
    }
}
