using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The sessions of <c>sforge list</c>, and the lists the app runs by itself while a terminal's agent is active (relist-interval).</summary>
public sealed class RelistTests : IDisposable
{
    private const string Repo = @"C:\work\repo";
    private const string Terminal = "9ea63db2-0000-0000-0000-000000000000";
    private static readonly Guid Own = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Start = new(2026, 12, 15, 12, 0, 0, TimeSpan.FromHours(8));

    private readonly FakeTimeProvider _time = new(Start);
    private readonly ForgeHub _hub = new(null);
    private readonly QuietWatcher _watcher = new();
    private readonly ListRunner _runner = new();
    private readonly WorkspaceDetailSource _details;
    private readonly WorkspaceSource _source;

    public RelistTests()
    {
        _details = new WorkspaceDetailSource(_hub, _runner, _watcher, _time);
        _source = new WorkspaceSource(_hub, _runner, _watcher, _time, _details);
    }

    private WorkspaceInfo Listed => _hub.State.Workspaces[0];

    public void Dispose()
    {
        _source.Dispose();
        _details.Dispose();
    }

    private static object Session(string? id, string state, int minute = 0) =>
        new { id, role = "lead", state, updatedAt = Start.AddMinutes(minute).ToString("o") };

    // The open's list has started a detail read of "a"; one more read queues behind it, so both have ended here.
    private async Task OpenAsync()
    {
        await _source.OpenAsync(Repo, @"C:\t\sforge.exe");
        await _details.RefreshDetailAsync("a");
        _runner.Clear();
    }

    private async Task AdvanceAsync(int seconds)
    {
        _time.Advance(TimeSpan.FromSeconds(seconds));
        await Settle();
    }

    // Lets what a timer or a trigger started reach its end.
    private static Task Settle() => Task.Delay(150);

    [Fact]
    [Trait("AC", "cli.list-sessions")]
    public async Task List_NamesTheSessions_OrSaysThatTheyAreUnknown()
    {
        _runner.List("spec", "waiting", Session(Terminal, "waiting", 2), Session(Own.ToString(), "idle", 1), Session(null, "running"), Session("", "other"));
        await OpenAsync();

        Assert.Equal(
            [
                new ListedSession(Terminal, AgentActivity.Waiting, Start.AddMinutes(2)),
                new ListedSession(Own.ToString(), AgentActivity.Idle, Start.AddMinutes(1)),
                new ListedSession(null, AgentActivity.Running, Start),
                new ListedSession("", AgentActivity.Idle, Start),
            ],
            Listed.Sessions!);

        _runner.List("spec", "idle");
        await _source.RefreshAsync();
        Assert.Empty(Listed.Sessions!);

        _runner.ListWithoutSessions("spec", "running");
        await _source.RefreshAsync();
        Assert.Null(Listed.Sessions);
        Assert.Equal(new WorkspaceStatus(SessionActivity.Working, true, Start), WorkspaceStatus.Of(_hub.State, Listed));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [Trait("AC", "cli.list-sessions")]
    public async Task ASessionWithoutAnId_IsATerminals(string? id)
    {
        _runner.List("spec", "running", Session(id, "running", -5));
        await OpenAsync();
        _hub.Apply(new AgentSessionOpened(Own, "a", "a-lead", Start));

        Assert.Equal(new WorkspaceStatus(SessionActivity.Working, true, Start.AddMinutes(-5)), WorkspaceStatus.Of(_hub.State, Listed));
    }

    [Fact]
    [Trait("AC", "cli.list-sessions")]
    public async Task TheSameListTwice_ChangesNothing_AndReadsNoDetails()
    {
        _runner.List("spec", "idle", Session(Terminal, "idle"), Session(Own.ToString(), "idle"));
        await OpenAsync();
        // The hub has no context: the detail read that a changed row starts raises Changed on its own thread.
        var changes = new EventLog<HubChange>();
        _hub.Changed += (_, e) =>
        {
            foreach (var change in e.Changes)
            {
                changes.Add(change);
            }
        };

        await _source.RefreshAsync();
        await Settle();

        Assert.Equal(2, Listed.Sessions!.Count);
        Assert.Empty(changes.Events);
        Assert.Equal(0, _runner.Details);

        _runner.List("spec", "idle", Session(Terminal, "idle", 1), Session(Own.ToString(), "idle"));
        await _source.RefreshAsync();
        Assert.Single(changes.Events.OfType<WorkspaceChanged>());
    }

    [Theory]
    [InlineData("running")]
    [InlineData("waiting")]
    [Trait("AC", "workspaces.relist-active")]
    public async Task ATerminalsAgentIsActive_ListsAgainEvery10Seconds_UntilItIsIdle(string state)
    {
        _runner.List("spec", state, Session(Terminal, state));
        await OpenAsync();

        await AdvanceAsync(9);
        Assert.Equal(0, _runner.Lists);
        await AdvanceAsync(1);
        Assert.Equal(1, _runner.Lists);

        _runner.List("spec", "idle", Session(Terminal, "idle"));
        await AdvanceAsync(10);
        Assert.Equal(2, _runner.Lists);
        Assert.Equal(AgentActivity.Idle, Listed.Activity);

        // 20 s after the repository was opened; the next one is the 60 s list.
        await AdvanceAsync(39);
        Assert.Equal(2, _runner.Lists);
        await AdvanceAsync(1);
        Assert.Equal(3, _runner.Lists);
    }

    [Fact]
    [Trait("AC", "workspaces.relist-active")]
    public async Task OnlyTheAppsAgent_OrAnOlderCli_ListsNoEarlier()
    {
        _runner.List("spec", "running", Session(Own.ToString(), "running"));
        await OpenAsync();
        _hub.Apply(new AgentSessionOpened(Own, "a", "a-lead", Start));
        _hub.Apply(new MessageSent(Own, "go", Start));
        await _source.RefreshAsync();
        await Settle();
        _runner.Clear();
        await AdvanceAsync(15);
        Assert.Equal(0, _runner.Lists);

        _runner.ListWithoutSessions("spec", "running");
        await _source.RefreshAsync();
        await Settle();
        _runner.Clear();
        await AdvanceAsync(15);
        Assert.Equal(0, _runner.Lists);

        // A terminal's agent beside the app's working one counts.
        _runner.List("spec", "running", Session(Terminal, "running"), Session(Own.ToString(), "running"));
        await _source.RefreshAsync();
        await Settle();
        _runner.Clear();
        await AdvanceAsync(10);
        Assert.Equal(1, _runner.Lists);
    }

    [Fact]
    [Trait("AC", "workspaces.quiet-relist")]
    public async Task TheRepeatedList_ShowsNoRefresh_AndReadsNothingWhenNothingIsNew()
    {
        _runner.List("verify", "running", Session(Terminal, "running"));
        await OpenAsync();
        var refreshing = 0;
        _hub.Changed += (_, e) => refreshing += e.State.Refreshing ? 1 : 0;

        await AdvanceAsync(10);

        Assert.Equal(1, _runner.Lists);
        Assert.Equal(0, refreshing);
        Assert.Equal(0, _runner.Details);
    }

    // An interrupt writes no file and leaves the time as it was.
    [Fact]
    [Trait("AC", "workspaces.quiet-relist")]
    public async Task TheRepeatedList_BringsANewState()
    {
        _runner.List("spec", "running", Session(Terminal, "running"));
        await OpenAsync();
        var refreshing = 0;
        _hub.Changed += (_, e) => refreshing += e.State.Refreshing ? 1 : 0;
        _runner.List("spec", "idle", Session(Terminal, "idle"));

        await AdvanceAsync(10);

        Assert.Equal(new WorkspaceStatus(SessionActivity.Idle, true, Start), WorkspaceStatus.Of(_hub.State, Listed));
        Assert.Equal(0, refreshing);
    }

    private sealed class QuietWatcher : IRepositoryWatcher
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

    /// <summary>Answers <c>list</c> with one workspace "a" and counts the lists and the detail reads.</summary>
    private sealed class ListRunner : IProcessRunner
    {
        private string _json = string.Empty;
        private int _lists;
        private int _details;

        public int Lists => Volatile.Read(ref _lists);

        public int Details => Volatile.Read(ref _details);

        public void Clear()
        {
            Volatile.Write(ref _lists, 0);
            Volatile.Write(ref _details, 0);
        }

        public void List(string phase, string state, params object[] sessions) =>
            Set(new { id = "a", title = "A", type = "feat", phase, branch = "feat/a", path = @"C:\work\repo\a", state, stateUpdatedAt = Start.ToString("o"), sessions });

        public void ListWithoutSessions(string phase, string state) =>
            Set(new { id = "a", title = "A", type = "feat", phase, branch = "feat/a", path = @"C:\work\repo\a", state, stateUpdatedAt = Start.ToString("o") });

        public Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
        {
            if (request.Arguments[0] == "list")
            {
                Interlocked.Increment(ref _lists);
                return Task.FromResult(FakeProcessRunner.Exited(0, Volatile.Read(ref _json)));
            }

            Interlocked.Increment(ref _details);
            var data = request.Arguments[0] == "req" ? """{ "goal": "g" }""" : """{ "head": "h", "cases": [] }""";
            return Task.FromResult(FakeProcessRunner.Exited(0, $$"""{ "exitCode": 0, "message": "", "data": {{data}} }"""));
        }

        private void Set(object workshop) =>
            Volatile.Write(ref _json, JsonSerializer.Serialize(new { exitCode = 0, message = "", data = new { workshops = new[] { workshop } } }));
    }
}
