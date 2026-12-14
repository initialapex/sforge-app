using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>A failed agent stays failed over an app restart until the developer has dealt with it (failure-handled).</summary>
public sealed class RestoredFailureTests : IDisposable
{
    private const string SforgeExe = @"C:\tools\sforge.exe";
    private static readonly DateTimeOffset FailedAt = Now.AddMinutes(1);

    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly List<SessionHistory> _open = [];

    public void Dispose()
    {
        _open.ForEach(h => h.Dispose());
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    // One run of the app on the same data folder: what the inputs leave on disk is there for the next run.
    private async Task<ForgeHub> RunAsync(params HubInput[] inputs)
    {
        var hub = new ForgeHub(null);
        var history = new SessionHistory(hub, _data, new FakeTimeProvider(Now));
        _open.Add(history);
        hub.Apply(new RepositoryOpened(Repo, Now));
        hub.Apply(new WorkspacesListed([Ws("a")], Now));
        await history.FlushAsync();
        foreach (var input in inputs)
        {
            hub.Apply(input);
        }

        await history.FlushAsync();
        history.Dispose();
        return hub;
    }

    private static HubInput Opened(DateTimeOffset at) => new AgentSessionOpened(S1, "a", "a-lead", at);

    private static HubInput Failure => new AgentSessionEnded(S1, false, 1, "boom", FailedAt);

    private static HubInput Answer => new ChatEventReceived(new TurnCompleted(S1, "success", false, "ok", 0.75m, 0.75m), Now);

    private static IReadOnlyList<FailedSessionItem> Cards(ForgeHub hub) =>
        [.. InboxBuilder.Build(hub.State).Sections.SelectMany(s => s.Items).OfType<FailedSessionItem>()];

    [Fact]
    [Trait("AC", "agent-state.failure-restored")]
    public async Task Failure_IsTheSameAfterARestart()
    {
        await RunAsync(Opened(Now), new MessageSent(S1, "go", Now), Failure);

        var hub = await RunAsync();

        Assert.Equal(new AgentSessionInfo(S1, "a", "a-lead", AgentSessionState.Failed, 1, "boom", FailedAt), Assert.Single(hub.State.Sessions));
        Assert.Equal(SessionActivity.Failed, WorkspaceSessions.ActivityOf(hub.State, "a"));
        Assert.Equal((1, "boom"), hub.State.Transcripts[S1].Entries[^1] is SessionFailedEntry f ? (f.ExitCode, f.StdErrTail) : default);
    }

    [Fact]
    [Trait("AC", "agent-state.failure-restored")]
    public async Task Failure_IsStillThereAfterASecondRestart()
    {
        await RunAsync(Opened(Now), Failure);
        await RunAsync();

        var hub = await RunAsync();

        Assert.Equal(AgentSessionState.Failed, Assert.Single(hub.State.Sessions).State);
    }

    // Only the last end counts: each pair of runs differs in what came after the failure.
    [Fact]
    [Trait("AC", "agent-state.failure-restored")]
    public async Task OnlyTheLastEndCounts()
    {
        await RunAsync(Opened(Now), Failure, Opened(Now.AddMinutes(2)));
        Assert.Equal(AgentSessionState.Stopped, Assert.Single((await RunAsync()).State.Sessions).State);

        await RunAsync(Opened(Now.AddMinutes(3)), new AgentSessionEnded(S1, false, 2, "again", Now.AddMinutes(4)));
        var failed = Assert.Single((await RunAsync()).State.Sessions);
        Assert.Equal((AgentSessionState.Failed, (int?)2, "again"), (failed.State, failed.ExitCode, failed.StdErrTail));

        await RunAsync(Opened(Now.AddMinutes(5)), new AgentSessionEnded(S1, true, 0, null, Now.AddMinutes(6)));
        Assert.Equal(AgentSessionState.Stopped, Assert.Single((await RunAsync()).State.Sessions).State);
    }

    [Fact]
    [Trait("AC", "inbox.failure-restored")]
    public async Task Card_IsInTheInboxAfterARestart()
    {
        await RunAsync(Opened(Now), Failure);

        var hub = await RunAsync();

        var card = Assert.Single(Cards(hub));
        Assert.Equal(("a", (int?)1), (card.WorkspaceId, card.Session.ExitCode));
        Assert.True(InboxBuilder.Build(hub.State).ByWorkspace["a"].Failed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("AC", "inbox.failure-restored")]
    public async Task Restart_OfAnEarlierRunsSession_StartsItAgain_AndTheCardGoes(bool answeredBefore)
    {
        await RunAsync([Opened(Now), .. answeredBefore ? new[] { Answer } : [], Failure]);
        var hub = await RunAsync();
        var launcher = new FakeSessionLauncher();
        var sessions = new AgentSessions(hub, launcher.Create, new FakePermissionEvents(), new FakeTimeProvider(Now.AddHours(1)));
        sessions.Use(SforgeExe);

        await sessions.RestartAsync(S1);

        var spec = Assert.Single(launcher.Created).Spec;
        Assert.True(launcher.Created[0].Started);
        Assert.Equal((S1, "a-lead", Ws("a").Path, SforgeExe), (spec.SessionId, spec.Name, spec.WorkingDirectory, spec.SforgeExe));
        Assert.Equal((answeredBefore, answeredBefore ? 0.75m : null), (spec.Resume, spec.LastTotalCostUsd));
        Assert.Empty(Cards(hub));
    }

    [Fact]
    [Trait("AC", "inbox.failure-dismissed")]
    public async Task Dismissed_IsIdle_WithItsConversation_AlsoAfterARestart()
    {
        var first = await RunAsync(Opened(Now), Failure, new AgentFailureDismissed(S1, Now.AddMinutes(2)));
        var second = await RunAsync();

        foreach (var hub in new[] { first, second })
        {
            Assert.Empty(Cards(hub));
            Assert.Equal(SessionActivity.Idle, WorkspaceSessions.ActivityOf(hub.State, "a"));
            Assert.IsType<SessionFailedEntry>(hub.State.Transcripts[S1].Entries[^1]);
        }
    }

    [Fact]
    [Trait("AC", "inbox.failure-dismissed")]
    public async Task ANewFailureAfterADismissedOne_IsShownAgain()
    {
        await RunAsync(Opened(Now), Failure, new AgentFailureDismissed(S1, Now.AddMinutes(2)));

        var hub = await RunAsync(Opened(Now.AddMinutes(3)), new AgentSessionEnded(S1, false, 3, "new", Now.AddMinutes(4)));

        Assert.Equal(3, Assert.Single(Cards(hub)).Session.ExitCode);
    }

    [Fact]
    [Trait("AC", "inbox.failure-dismissed")]
    public async Task DismissingARunningSession_ChangesNothing()
    {
        var hub = await RunAsync(Opened(Now), new AgentFailureDismissed(S1, Now.AddMinutes(2)));

        Assert.Equal(AgentSessionState.Running, Assert.Single(hub.State.Sessions).State);
    }
}
