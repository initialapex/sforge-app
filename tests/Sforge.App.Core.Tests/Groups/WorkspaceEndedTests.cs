using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Groups;

/// <summary>
/// A close or an abandon takes the workspace out of the hub at once, in its own repository only, and a list that fails or
/// began before it does not bring it back (ended-event decision). Both repositories have a workspace of the same id.
/// </summary>
public sealed class WorkspaceEndedTests : IDisposable
{
    private const string A = @"C:\work\a";
    private const string B = @"C:\work\b";
    private const string Exe = @"C:\t\sforge.exe";
    private const string Id = "20261222-x";
    private const string Ok = """{"exitCode":0,"message":"done","data":null}""";
    private static readonly DateTimeOffset T0 = InboxFixture.Now;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(3);

    private readonly ForgeHub _hub = new(null);
    private readonly Runner _runner = new();
    private readonly WorkspaceSource _source;
    private readonly RepositoryFeed _feed;

    // The developer is in A; B is followed in the background.
    public WorkspaceEndedTests()
    {
        _hub.Apply(new GroupOpened([A, B], T0));
        _source = new WorkspaceSource(_hub, _runner, new Watcher(), TimeProvider.System);
        _feed = new RepositoryFeed(_hub, B, _ => Task.FromResult<string?>(Exe), _runner, new Watcher(), TimeProvider.System);
    }

    public void Dispose()
    {
        _feed.Dispose();
        _source.Dispose();
    }

    private async Task OpenAsync()
    {
        await _source.OpenAsync(A, Exe);
        await _feed.OpenAsync();
        await UntilAsync(() => Has(A) && Has(B));
    }

    private bool Has(string repository) => _hub.State.In(repository)!.Workspaces.Any(w => w.Id == Id);

    private static async Task UntilAsync(Func<bool> met)
    {
        var deadline = DateTime.UtcNow + Limit;
        while (!met())
        {
            Assert.True(DateTime.UtcNow < deadline, "It did not happen in time.");
            await Task.Delay(10);
        }
    }

    private Task<string?> EndAsync(string action, string repository)
    {
        if (action == "close")
        {
            var closer = new WorkspaceCloser(_runner, _source, _hub, TimeProvider.System);
            closer.Use(repository, Exe);
            return closer.CloseAsync(repository, Id);
        }

        var abandoner = new WorkspaceAbandoner(_runner, _source, _hub, TimeProvider.System);
        abandoner.Use(repository, Exe);
        return abandoner.AbandonAsync(repository, Id, null);
    }

    [Theory]
    [InlineData("close", A, B)]
    [InlineData("close", B, A)]
    [InlineData("abandon", A, B)]
    [InlineData("abandon", B, A)]
    [Trait("AC", "delete-sync.ended-event")]
    public async Task Ended_LeavesItsRepositoryOnly_ReadsThatOneAgain_AndAFailedListDoesNotBringItBack(string action, string home, string other)
    {
        await OpenAsync();
        var before = _runner.ListsOf(home);
        _runner.FailLists = true;

        Assert.Null(await EndAsync(action, home));

        await UntilAsync(() => _hub.State.In(home)!.Error is not null);
        Assert.True(_runner.ListsOf(home) > before);
        Assert.Equal((false, true), (Has(home), Has(other)));
    }

    // A list that read the folder before the delete answers after it.
    [Theory]
    [InlineData(A)]
    [InlineData(B)]
    [Trait("AC", "delete-sync.ended-event")]
    public async Task AListThatBeganBeforeTheEnd_DoesNotBringItBack(string home)
    {
        await OpenAsync();
        var before = _runner.ListsOf(home);
        var late = _runner.HoldNextList();
        _ = home == A ? _source.RefreshAsync() : _feed.RefreshAsync();
        await UntilAsync(() => _runner.ListsOf(home) == before + 1);
        _runner.FailLists = true;
        var returned = false;
        _hub.Changed += (_, e) => returned |= e.Input is WorkspacesListed or RepositoryRead && Has(home);

        _hub.Apply(new WorkspaceEnded(home, Id, T0));
        Assert.False(Has(home));
        late.SetResult();

        await UntilAsync(() => _hub.State.In(home)!.Error is not null);
        Assert.Equal((false, false), (returned, Has(home)));
    }

    // One that is refused ends nothing; the one after it does.
    [Theory]
    [InlineData("close")]
    [InlineData("abandon")]
    [Trait("AC", "delete-sync.ended-event")]
    public async Task ARefusedEnd_RemovesNothing(string action)
    {
        await OpenAsync();
        _runner.FailLists = true;
        _runner.EndAnswer = FakeProcessRunner.Exited(1, """{"exitCode":1,"message":"refused","data":null}""");

        Assert.Equal("refused", await EndAsync(action, A));
        Assert.True(Has(A));

        _runner.EndAnswer = FakeProcessRunner.Exited(0, Ok);
        Assert.Null(await EndAsync(action, A));
        Assert.False(Has(A));
    }

    // Lists one workspace in every repository, or fails; it may hold one list back that has read already.
    private sealed class Runner : IProcessRunner
    {
        private readonly object _lock = new();
        private readonly List<string> _lists = [];
        private TaskCompletionSource? _held;

        public volatile bool FailLists;

        public ProcessResult EndAnswer { get; set; } = FakeProcessRunner.Exited(0, Ok);

        public int ListsOf(string repository)
        {
            lock (_lock)
            {
                return _lists.Count(r => r == repository);
            }
        }

        public TaskCompletionSource HoldNextList() => _held = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<ProcessResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken = default)
        {
            if (request.FileName != Exe)
            {
                return ProcessResult.NotStarted;
            }

            if (request.Arguments[0] is "close" or "abandon")
            {
                return EndAnswer;
            }

            if (request.Arguments[0] != "list")
            {
                return FakeProcessRunner.Exited(1, string.Empty, "not asked here");
            }

            var answer = FailLists ? FakeProcessRunner.Exited(1, string.Empty, "locked") : FakeProcessRunner.Exited(0, List(request.WorkingDirectory!));
            var held = Interlocked.Exchange(ref _held, null);
            lock (_lock)
            {
                _lists.Add(request.WorkingDirectory!);
            }

            if (held is not null)
            {
                await held.Task;
            }

            return answer;
        }

        private static string List(string repository) =>
            """{"exitCode":0,"message":"","data":{"workshops":[{"id":"ID","title":"T","type":"feat","phase":"spec","branch":"feat/x","path":"PATH","state":"idle"}]}}"""
                .Replace("ID", Id, StringComparison.Ordinal)
                .Replace("PATH", (repository + @"\.claude\worktrees\" + Id).Replace(@"\", @"\\", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    private sealed class Watcher : IRepositoryWatcher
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
}
