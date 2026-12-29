using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>How often the app lists by itself while its window is not in front (background-interval decision).</summary>
public sealed class BackgroundListTests : IDisposable
{
    private const string Repo = @"C:\work\repo";
    private const string Exe = @"C:\t\sforge.exe";

    private readonly ArmingTimeProvider _time = new(new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.FromHours(8)));
    private readonly ForgeHub _hub = new(null);
    private readonly AppForeground _foreground = new();
    private readonly StateRunner _runner = new();
    private readonly WorkspaceSource _source;

    public BackgroundListTests()
    {
        _source = new WorkspaceSource(_hub, _runner, new NoWatcher(), _time, foreground: _foreground);
    }

    public void Dispose() => _source.Dispose();

    // The open's run has ended and armed the next one here.
    private async Task OpenAsync(params string[] states)
    {
        _runner.States = states;
        await _source.OpenAsync(Repo, Exe);
        _runner.Runs = 0;
    }

    private async Task AssertNextListAsync(int seconds)
    {
        _time.Advance(TimeSpan.FromSeconds(seconds - 1));
        await NothingStarted();
        Assert.Equal(0, _runner.Runs);

        _time.Advance(TimeSpan.FromSeconds(1));
        await UntilRunsAsync(1);
        _runner.Runs = 0;
    }

    private async Task UntilRunsAsync(int runs)
    {
        for (var i = 0; i < 300 && _runner.Runs < runs; i++)
        {
            await Task.Delay(10);
        }

        Assert.Equal(runs, _runner.Runs);
    }

    // A wrongly started run is on a pool thread and nothing can be awaited for it: the wait can only let one pass unseen.
    private static Task NothingStarted() => Task.Delay(150);

    [Fact]
    [Trait("AC", "lists.background-interval")]
    public async Task InTheBackground_AWorkingAgentIsListedAfter30Seconds()
    {
        await OpenAsync("running");

        await AssertNextListAsync(30);
    }

    [Fact]
    [Trait("AC", "lists.background-interval")]
    public async Task InTheBackground_AnAgentThatWaits_KeepsThe10Seconds()
    {
        await OpenAsync("running");
        _runner.States = ["running", "waiting"];
        var armed = _time.NextArmed(TimeSpan.FromSeconds(10));
        await AssertNextListAsync(30);
        await armed;

        await AssertNextListAsync(10);
    }

    [Fact]
    [Trait("AC", "lists.background-interval")]
    public async Task InFront_AWorkingAgentIsListedAfter10Seconds()
    {
        _foreground.Set(true);
        await OpenAsync("running");

        await AssertNextListAsync(10);
    }

    [Fact]
    [Trait("AC", "lists.foreground-return")]
    public async Task ComingToTheFront_ListsAtOnceAndQuietly_ThenEvery10Seconds()
    {
        await OpenAsync("running");
        var refreshing = 0;
        _hub.Changed += (_, e) => refreshing += e.State.Refreshing ? 1 : 0;
        var armed = _time.NextArmed(TimeSpan.FromSeconds(10));

        _foreground.Set(true);
        _time.Advance(TimeSpan.Zero);

        await UntilRunsAsync(1);
        await armed;
        Assert.Equal(0, refreshing);
        _runner.Runs = 0;
        await AssertNextListAsync(10);
    }

    [Fact]
    [Trait("AC", "lists.foreground-return")]
    public async Task ComingToTheFront_WithoutATerminalsAgentAtWork_ListsNothing()
    {
        await OpenAsync("idle");

        _foreground.Set(true);
        _time.Advance(TimeSpan.Zero);
        await NothingStarted();

        Assert.Equal(0, _runner.Runs);
    }

    [Fact]
    [Trait("AC", "lists.foreground-return")]
    public async Task ComingToTheFront_ListsTheOtherRepositoriesOfTheGroup()
    {
        _runner.States = ["running"];
        _hub.Apply(new GroupOpened([@"C:\work\a", Repo], _time.GetUtcNow()));
        _hub.Apply(new RepositoryOpened(@"C:\work\a", _time.GetUtcNow()));
        using var feed = new RepositoryFeed(_hub, Repo, _ => Task.FromResult<string?>(Exe), _runner, new NoWatcher(), _time, _foreground);
        await feed.OpenAsync();
        _runner.Runs = 0;

        _foreground.Set(true);
        _time.Advance(TimeSpan.Zero);

        await UntilRunsAsync(1);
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

    /// <summary>Answers <c>list</c> with one workspace per state, each with a terminal's agent, and counts the lists.</summary>
    private sealed class StateRunner : IProcessRunner
    {
        private int _runs;

        public string[] States { get; set; } = [];

        public int Runs
        {
            get => Volatile.Read(ref _runs);
            set => Volatile.Write(ref _runs, value);
        }

        public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
        {
            if (request.FileName != Exe || request.Arguments[0] != "list")
            {
                return Task.FromResult(FakeProcessRunner.Exited(1, string.Empty));
            }

            Interlocked.Increment(ref _runs);
            var workshops = States.Select((state, i) => $$"""
                { "id": "w{{i}}", "title": "T", "type": "feat", "phase": "spec", "branch": "feat/w{{i}}", "path": "C:\\work\\repo\\w{{i}}", "state": "{{state}}",
                  "sessions": [{ "id": "9ea63db2-0000-0000-0000-00000000000{{i}}", "role": "lead", "state": "{{state}}", "updatedAt": "2026-12-29T12:00:00+08:00" }] }
                """);
            return Task.FromResult(FakeProcessRunner.Exited(0, $$"""{ "exitCode": 0, "message": "", "data": { "workshops": [{{string.Join(',', workshops)}}] } }"""));
        }
    }
}
