using System.Collections.Concurrent;
using Sforge.App.Core.Hub;

namespace Sforge.App.Core.Tests.Hub;

public sealed class ForgeHubTests
{
    private const string Repo = @"C:\work\repo";
    private static readonly DateTimeOffset T0 = new(2026, 12, 10, 12, 0, 0, TimeSpan.FromHours(8));

    private readonly ForgeHub _hub = new(null);
    private readonly List<HubChangedEventArgs> _events = [];

    public ForgeHubTests() => _hub.Changed += (_, e) => _events.Add(e);

    private static WorkspaceInfo Ws(string id, string phase = "spec", AgentActivity activity = AgentActivity.Idle) =>
        new(id, "Title " + id, "feat", phase, "feat/" + id, Repo + @"\.claude\worktrees\" + id, activity, null);

    [Fact]
    [Trait("AC", "hub.snapshot-changes")]
    public void RepositoryOpened_SetsThePath_NotLoaded()
    {
        _hub.Apply(new RepositoryOpened(Repo, T0));

        var e = Assert.Single(_events);
        Assert.Equal(Repo, e.State.RepositoryPath);
        Assert.False(e.State.Loaded);
        Assert.Empty(e.State.Workspaces);
        Assert.Equal<HubChange>([new RepositoryChanged(Repo)], e.Changes);
        Assert.Same(e.State, _hub.State);
    }

    [Fact]
    [Trait("AC", "hub.snapshot-changes")]
    public void FirstList_AddsEveryWorkspace_InOrder()
    {
        var a = Ws("a");
        var b = Ws("b", "target", AgentActivity.Waiting);
        _hub.Apply(new RepositoryOpened(Repo, T0));

        _hub.Apply(new WorkspacesListed([a, b], T0.AddSeconds(1)));

        var e = _events[^1];
        Assert.True(e.State.Loaded);
        Assert.Equal(T0.AddSeconds(1), e.State.RefreshedAt);
        Assert.Equal<WorkspaceInfo>([a, b], e.State.Workspaces);
        Assert.Equal<HubChange>([new WorkspaceAdded(a), new WorkspaceAdded(b)], e.Changes);
    }

    [Fact]
    [Trait("AC", "hub.snapshot-changes")]
    public void NextList_ReportsChangedRemovedAdded()
    {
        var a = Ws("a");
        var b = Ws("b", "target", AgentActivity.Waiting);
        var a2 = Ws("a", "implement");
        var c = Ws("c");
        _hub.Apply(new RepositoryOpened(Repo, T0));
        _hub.Apply(new WorkspacesListed([a, b], T0));

        _hub.Apply(new WorkspacesListed([a2, c], T0.AddSeconds(5)));

        var e = _events[^1];
        Assert.Equal<WorkspaceInfo>([a2, c], e.State.Workspaces);
        Assert.Equal<HubChange>([new WorkspaceChanged(a, a2), new WorkspaceRemoved(b), new WorkspaceAdded(c)], e.Changes);
    }

    [Fact]
    [Trait("AC", "hub.snapshot-changes")]
    public void SameList_RaisesChangedWithTheNewTime_AndNoWorkspaceChange()
    {
        var a = Ws("a");
        _hub.Apply(new RepositoryOpened(Repo, T0));
        _hub.Apply(new WorkspacesListed([a], T0));
        var before = _events.Count;

        _hub.Apply(new WorkspacesListed([a], T0.AddMinutes(1)));

        Assert.Equal(before + 1, _events.Count);
        var e = _events[^1];
        Assert.Empty(e.Changes);
        Assert.Equal(T0.AddMinutes(1), e.State.RefreshedAt);
        Assert.Equal<WorkspaceInfo>([a], e.State.Workspaces);
    }

    [Fact]
    [Trait("AC", "hub.snapshot-changes")]
    public void OtherRepository_RemovesEveryWorkspace()
    {
        var a = Ws("a");
        var c = Ws("c");
        _hub.Apply(new RepositoryOpened(Repo, T0));
        _hub.Apply(new WorkspacesListed([a, c], T0));

        _hub.Apply(new RepositoryOpened(@"C:\work\other", T0.AddMinutes(1)));

        var e = _events[^1];
        Assert.Equal(@"C:\work\other", e.State.RepositoryPath);
        Assert.False(e.State.Loaded);
        Assert.Empty(e.State.Workspaces);
        Assert.Equal<HubChange>([new RepositoryChanged(@"C:\work\other"), new WorkspaceRemoved(a), new WorkspaceRemoved(c)], e.Changes);
    }

    [Fact]
    [Trait("AC", "hub.list-failure")]
    public void ListFailed_KeepsTheWorkspaces_AndSetsTheError()
    {
        var a = Ws("a");
        var b = Ws("b");
        _hub.Apply(new RepositoryOpened(Repo, T0));
        _hub.Apply(new WorkspacesListed([a, b], T0));

        _hub.Apply(new ListStarted(T0.AddMinutes(1)));
        Assert.True(_hub.State.Refreshing);
        _hub.Apply(new ListFailed("boom", T0.AddMinutes(1)));

        var e = _events[^1];
        Assert.Equal("boom", e.State.Error);
        Assert.Equal<WorkspaceInfo>([a, b], e.State.Workspaces);
        Assert.True(e.State.Loaded);
        Assert.False(e.State.Refreshing);
        Assert.Equal(T0, e.State.RefreshedAt);
        Assert.Empty(e.Changes);
    }

    [Fact]
    [Trait("AC", "hub.list-failure")]
    public void ListAfterFailure_ClearsTheError()
    {
        var a = Ws("a");
        _hub.Apply(new RepositoryOpened(Repo, T0));
        _hub.Apply(new WorkspacesListed([a], T0));
        _hub.Apply(new ListFailed("boom", T0.AddMinutes(1)));

        _hub.Apply(new ListStarted(T0.AddMinutes(2)));
        _hub.Apply(new WorkspacesListed([a], T0.AddMinutes(2)));

        Assert.Null(_hub.State.Error);
        Assert.False(_hub.State.Refreshing);
    }

    [Fact]
    [Trait("AC", "hub.dispatch")]
    public async Task InputsFromAnotherThread_ReachHandlersOnTheHubsContext_InOrder()
    {
        using var context = new SingleThreadContext();
        var hub = await context.RunAsync(() => new ForgeHub(SynchronizationContext.Current));
        var seen = new ConcurrentQueue<(int Thread, string? Repo)>();
        hub.Changed += (_, e) => seen.Enqueue((Environment.CurrentManagedThreadId, e.State.RepositoryPath));

        await Task.Run(() =>
        {
            for (var i = 0; i < 20; i++)
            {
                hub.Apply(new RepositoryOpened("r" + i, T0));
            }
        });

        for (var i = 0; i < 200 && seen.Count < 20; i++)
        {
            await Task.Delay(10);
        }

        Assert.Equal(20, seen.Count);
        Assert.All(seen, s => Assert.Equal(context.ThreadId, s.Thread));
        Assert.Equal(Enumerable.Range(0, 20).Select(i => "r" + i), seen.Select(s => s.Repo));
    }

    /// <summary>A SynchronizationContext with one thread of its own, like the WPF dispatcher.</summary>
    private sealed class SingleThreadContext : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];
        private readonly Thread _thread;

        public SingleThreadContext()
        {
            _thread = new Thread(() =>
            {
                SetSynchronizationContext(this);
                foreach (var (callback, state) in _queue.GetConsumingEnumerable())
                {
                    callback(state);
                }
            })
            { IsBackground = true };
            _thread.Start();
        }

        public int ThreadId => _thread.ManagedThreadId;

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();

        public Task<T> RunAsync<T>(Func<T> func)
        {
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            Post(_ => done.SetResult(func()), null);
            return done.Task;
        }

        public void Dispose() => _queue.CompleteAdding();
    }
}
