using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>Idle stops while the hub's thread is behind, stops and starts that fail, and what a restart of the app keeps.</summary>
public sealed class IdleStopEdgeTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(30);

    private readonly FakeTimeProvider _time = new(Now);
    private readonly QueueContext _thread = new();
    private readonly ForgeHub _hub;
    private readonly List<Claude> _claudes = [];
    private readonly AgentSessions _agents;
    private readonly IConversations _chats;
    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private Exception? _startError;

    public IdleStopEdgeTests()
    {
        _hub = new ForgeHub(_thread);
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new WorkspacesListed([Ws("w1"), Ws("w2")], Now));
        _thread.Run();
        _agents = new AgentSessions(_hub, Create, new FakePermissionEvents(), _time, modes: new FakePermissionModeStore());
        _chats = _agents;
        _chats.Use(@"C:\tools\sforge.exe");
    }

    public void Dispose()
    {
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    private Claude Create(ClaudeSessionSpec spec)
    {
        var claude = new Claude(spec, _startError);
        _claudes.Add(claude);
        return claude;
    }

    private AgentSessionInfo Session(Guid id) => _hub.State.Sessions.Single(s => s.SessionId == id);

    // The hub's thread has seen all of it.
    private async Task<Claude> Answered(string workspace)
    {
        Assert.True(await _chats.SendAsync(workspace, "one"));
        var claude = _claudes[^1];
        claude.Raise(new SessionInitialized(claude.SessionId, claude.SessionId.ToString(), "haiku"));
        claude.Raise(new TurnCompleted(claude.SessionId, "success", false, "ok", 0.1m, 0.1m));
        _thread.Run();
        return claude;
    }

    [Fact]
    [Trait("AC", "idle-stop.message-race")]
    public async Task AMessageThatTheHubHasNotSeen_KeepsTheClaude()
    {
        var claude = await Answered("w1");
        _time.Advance(Limit);
        Assert.True(await _chats.SendAsync("w1", "two"));

        await _agents.StopIdleAsync(Limit);

        Assert.Equal(0, claude.Stops);
    }

    [Fact]
    [Trait("AC", "idle-stop.message-race")]
    public async Task AnEndThatTheHubHasNotSeen_DoesNotCloseTheNewClaude()
    {
        var claude = await Answered("w1");
        await _agents.SetPermissionModeAsync(claude.SessionId, PermissionMode.AcceptEdits);
        _thread.Run();
        _time.Advance(Limit);
        await _agents.StopIdleAsync(Limit);
        Assert.Equal(AgentSessionState.Running, Session(claude.SessionId).State);

        var sent = _thread.Call(() => _chats.SendAsync("w1", "two"));
        while (!sent.IsCompleted)
        {
            _thread.Run();
            await Task.Delay(5);
        }

        _thread.Run();
        Assert.True(await sent);
        Assert.Equal(2, _claudes.Count);
        Assert.Equal(PermissionMode.AcceptEdits, _claudes[1].Spec.PermissionMode);
        Assert.Equal((AgentSessionState.Running, false), (Session(claude.SessionId).State, Session(claude.SessionId).IsAsleep));
    }

    [Fact]
    [Trait("AC", "idle-stop.after-limit")]
    public async Task AStopThatFails_DoesNotKeepTheOthers()
    {
        var failing = await Answered("w1");
        failing.StopError = new InvalidOperationException("no");
        var other = await Answered("w2");
        _time.Advance(Limit);

        await _agents.StopIdleAsync(Limit);

        Assert.Equal((1, 1), (failing.Stops, other.Stops));
        Assert.True(await _chats.SendAsync("w1", "two").WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    [Trait("AC", "idle-stop.keeps-settings")]
    public async Task ACrashDuringTheStop_IsAFailure_InTheDefaultMode()
    {
        var claude = await Answered("w1");
        await _agents.SetPermissionModeAsync(claude.SessionId, PermissionMode.AcceptEdits);
        claude.EndsStopped = false;
        _thread.Run();
        _time.Advance(Limit);

        await _agents.StopIdleAsync(Limit);
        _thread.Run();

        Assert.Equal((AgentSessionState.Failed, false), (Session(claude.SessionId).State, Session(claude.SessionId).IsAsleep));
        Assert.Null(_agents.PermissionModeOf(claude.SessionId));
        Assert.True(await _chats.SendAsync("w1", "two"));
        Assert.Equal(PermissionMode.Auto, _claudes[1].Spec.PermissionMode);
    }

    [Fact]
    [Trait("AC", "idle-stop.keeps-settings")]
    public async Task AfterAResumeThatDidNotStart_TheDefaultModeCounts()
    {
        var claude = await Answered("w1");
        await _agents.SetPermissionModeAsync(claude.SessionId, PermissionMode.AcceptEdits);
        _thread.Run();
        _time.Advance(Limit);
        await _agents.StopIdleAsync(Limit);
        _thread.Run();

        _startError = new IOException("no claude");
        Assert.False(await _chats.SendAsync("w1", "two"));
        _thread.Run();
        _startError = null;
        Assert.True(await _chats.SendAsync("w1", "two"));

        Assert.Equal([PermissionMode.Auto, PermissionMode.AcceptEdits, PermissionMode.Auto], _claudes.Select(c => c.Spec.PermissionMode));
    }

    [Fact]
    [Trait("AC", "idle-stop.scheduled-wakeup")]
    public async Task AfterARestart_TheSessionIsNotAsleep_AndKnowsItsCronJobsOnly()
    {
        var before = new ForgeHub(null);
        using (var writing = new SessionHistory(before, _data, _time))
        {
            before.Apply(new RepositoryOpened(Repo, Now));
            before.Apply(new WorkspacesListed([Ws("w1")], Now));
            before.Apply(new AgentSessionOpened(S1, "w1", "w1-lead", Now));
            foreach (var e in new ChatEvent[]
            {
                new WakeupScheduled(S1, null, Now, false),
                new WakeupScheduled(S1, "gone", Now, true),
                new WakeupScheduled(S1, "stays", Now, true),
                new WakeupCancelled(S1, "gone"),
            })
            {
                before.Apply(new ChatEventReceived(e, Now));
            }

            before.Apply(new AgentSessionEnded(S1, true, 0, string.Empty, Now.AddHours(1)) { IsIdle = true });
            await writing.FlushAsync();
        }

        var after = new ForgeHub(null);
        using var reading = new SessionHistory(after, _data, _time);
        after.Apply(new RepositoryOpened(Repo, Now));
        after.Apply(new WorkspacesListed([Ws("w1")], Now));
        await reading.FlushAsync();

        var session = after.State.Sessions.Single(s => s.SessionId == S1);
        Assert.Equal((AgentSessionState.Stopped, false, Now), (session.State, session.IsAsleep, session.At));
        Assert.Equal([new PlannedWakeup("stays", Now, true)], after.State.Transcripts[S1].Wakeups);
    }

    // Like the window's thread, but what is posted to it waits until the test runs it.
    private sealed class QueueContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Work, object? State)> _queue = new();

        public override void Post(SendOrPostCallback d, object? state)
        {
            lock (_queue)
            {
                _queue.Enqueue((d, state));
            }
        }

        public void Run() => Call(() =>
        {
            while (Next() is { } next)
            {
                next.Work(next.State);
            }

            return true;
        });

        public T Call<T>(Func<T> work)
        {
            var before = Current;
            SetSynchronizationContext(this);
            try
            {
                return work();
            }
            finally
            {
                SetSynchronizationContext(before);
            }
        }

        private (SendOrPostCallback Work, object? State)? Next()
        {
            lock (_queue)
            {
                return _queue.TryDequeue(out var next) ? next : null;
            }
        }
    }

    // A claude that ends when it is stopped.
    private sealed class Claude(ClaudeSessionSpec spec, Exception? startError) : IClaudeSession
    {
        private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public event EventHandler<ChatEvent>? EventReceived;

        public ClaudeSessionSpec Spec { get; } = spec;

        public Guid SessionId => Spec.SessionId;

        public Task Completion => _completion.Task;

        public int Stops { get; private set; }

        public Exception? StopError { get; set; }

        public bool EndsStopped { get; set; } = true;

        public Task StartAsync(CancellationToken cancellationToken = default) => startError is null ? Task.CompletedTask : Task.FromException(startError);

        public Task SendAsync(string text, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task InterruptAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task StopTaskAsync(string taskId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task SetPermissionModeAsync(PermissionMode mode, CancellationToken cancellationToken = default)
        {
            Raise(new PermissionModeChanged(SessionId, mode));
            return Task.CompletedTask;
        }

        public Task StopAsync()
        {
            Stops++;
            if (StopError is not null)
            {
                return Task.FromException(StopError);
            }

            Raise(new SessionEnded(SessionId, EndsStopped, 0, string.Empty));
            _completion.TrySetResult();
            return Completion;
        }

        public void Raise(ChatEvent e) => EventReceived?.Invoke(this, e);
    }
}
