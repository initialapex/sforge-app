using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>A new task whose agent handed the work on with open_task needs nothing any more (dispatched-rule).</summary>
public sealed class DispatchedTaskTests : IDisposable
{
    private const string A = @"C:\work\app";
    private const string B = @"C:\work\cli";
    private static readonly DateTimeOffset T0 = InboxFixture.Now;

    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly List<SessionHistory> _open = [];

    public void Dispose()
    {
        foreach (var history in _open)
        {
            history.Dispose();

            // It still writes what it heard; the folder can only go after that.
            history.FlushAsync().GetAwaiter().GetResult();
        }

        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    private (ForgeHub Hub, AgentSessions Sessions, FakeSessionLauncher Launcher, SessionHistory History) StartApp()
    {
        var hub = new ForgeHub(null);
        var time = new FakeTimeProvider(T0);
        var history = new SessionHistory(hub, _data, time);
        _open.Add(history);
        var launcher = new FakeSessionLauncher();
        var sessions = new AgentSessions(hub, launcher.Create, new FakePermissionEvents(), time);
        hub.Apply(new GroupOpened([A, B], T0));
        hub.Apply(new RepositoryOpened(A, T0));
        sessions.Use(@"C:\tools\sforge.exe", A);
        hub.Apply(new WorkspacesListed([], T0));
        return (hub, sessions, launcher, history);
    }

    private static AgentSessionInfo SessionOf(ForgeHub hub, Guid id) => Assert.Single(hub.State.Sessions, s => s.SessionId == id);

    // What says that the agent still works is the turn; its end is where the row may go.
    private static void EndTurn(FakeClaudeSession claude)
    {
        claude.Raise(new SessionInitialized(claude.SessionId, claude.SessionId.ToString(), "haiku"));
        claude.Raise(new AssistantText(claude.SessionId, "ok"));
        claude.Raise(new TurnCompleted(claude.SessionId, "success", false, "ok", 0.1m, 0.1m));
    }

    [Fact]
    [Trait("AC", "new-task.dispatched")]
    public async Task EveryTaskOpened_TheRowGoesWhenTheTurnEnds_AndStaysAwayAfterARestart()
    {
        var (hub, sessions, launcher, writing) = StartApp();
        var id = Assert.NotNull(await sessions.StartNewTaskAsync("Change both repositories"));
        var claude = launcher.Created[^1];
        Assert.Null((await sessions.OpenTaskAsync(id, "The part of app", "app")).Error);
        Assert.Null((await sessions.OpenTaskAsync(id, "The part of cli", "cli")).Error);
        Assert.False(SessionOf(hub, id).HiddenFromPending);

        EndTurn(claude);

        Assert.Equal((true, false), (SessionOf(hub, id).HiddenFromPending, SessionOf(hub, id).HiddenFromChats));
        await writing.FlushAsync();
        writing.Dispose();

        var next = StartApp();
        await next.History.FlushAsync();

        Assert.Equal((true, true, false), (SessionOf(next.Hub, id).HiddenFromPending, SessionOf(next.Hub, id).IsChat, SessionOf(next.Hub, id).HiddenFromChats));
    }

    [Fact]
    [Trait("AC", "new-task.dispatched")]
    public async Task ARefusedTask_KeepsTheRow_UntilALaterTurnOpensIt()
    {
        var (hub, sessions, launcher, _) = StartApp();
        var id = Assert.NotNull(await sessions.StartNewTaskAsync("Change both repositories"));
        var claude = launcher.Created[^1];
        Assert.Null((await sessions.OpenTaskAsync(id, "The part of app", "app")).Error);
        Assert.NotNull((await sessions.OpenTaskAsync(id, "The part of docs", "docs")).Error);

        EndTurn(claude);

        Assert.False(SessionOf(hub, id).HiddenFromPending);
        var refused = hub.State;

        await sessions.SendToSessionAsync(id, "Use cli instead");
        Assert.Null((await sessions.OpenTaskAsync(id, "The part of cli", "cli")).Error);
        EndTurn(claude);

        Assert.True(SessionOf(hub, id).HiddenFromPending);
        var row = Assert.Single(WorkRows.Of(refused), r => r.SessionId == id);
        Assert.Equal((WorkRowKind.NewTask, false), (row.Kind, row.IsWaiting));
        Assert.NotNull(row.Pause);
        Assert.DoesNotContain(WorkRows.Of(hub.State), r => r.SessionId == id);
    }
}
