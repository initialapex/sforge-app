using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>What waits for the developer, and what only stopped, is said as it is, from the inputs of the hub.</summary>
public sealed class WaitingTruthTests : IDisposable
{
    private const string OtherRepo = @"C:\work\other";
    private const string Question = "I compared two ways.\n\nWhich one do you want?";

    private readonly ForgeHub _hub = new(null);
    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    private void List(params WorkspaceInfo[] workspaces)
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new WorkspacesListed(workspaces, Now));
        foreach (var workspace in workspaces)
        {
            Read(workspace.Id, Req());
        }
    }

    private void Read(string id, ReqView req, VerifyList? verify = null, IReadOnlyList<ReviewStop>? stops = null, DateTimeOffset? at = null) =>
        _hub.Apply(new DetailsRead(id, req, verify ?? Verify(), at ?? Now) { Stops = stops ?? [], StopAnswers = [] });

    private void Chat(ChatEvent e, DateTimeOffset? at = null) => _hub.Apply(new ChatEventReceived(e, at ?? Now));

    private void Start(Guid session, string? workspace, bool newTask = false)
    {
        _hub.Apply(new AgentSessionOpened(session, workspace, "lead", Now) { IsChat = newTask, IsNewTask = newTask, WorkingDirectory = newTask ? Repo : null });
        _hub.Apply(new MessageSent(session, "go", Now));
    }

    private void EndTurn(Guid session, string text = Question, bool interrupted = false)
    {
        Chat(new AssistantText(session, text));
        Chat(new TurnCompleted(session, interrupted ? "error_during_execution" : "success", interrupted, text, 0.1m, 0.1m) { Interrupted = interrupted });
    }

    private WorkspaceAttention Attention(string id) =>
        WorkspaceAttention.Of(_hub.State, _hub.State.Workspaces.Single(w => w.Id == id), _hub.State.Details.GetValueOrDefault(id));

    private WorkRow Row(string id) => WorkRows.Of(_hub.State).Single(r => r.WorkspaceId == id);

    [Theory]
    [InlineData(Question)]
    [InlineData("The analysis is done.")]
    [Trait("AC", "waiting-truth.text-question")]
    public void ATurnThatEndsWithText_IsPaused_BelowWhatWaits_AboveWhatRuns_AndIsNotCounted(string text)
    {
        List(Ws("run", "implement", AgentActivity.Running, Now), Ws("paused"), Ws("decide"));
        Read("decide", Req([Open("q")]));
        Start(S1, "paused");
        EndTurn(S1, text);

        Assert.Equal((AttentionRule.Paused, text), (Attention("paused").Rule, Attention("paused").Pause?.Text));
        var rows = WorkRows.Of(_hub.State);
        Assert.Equal(["decide", "paused", "run"], rows.Select(r => r.WorkspaceId));
        Assert.Equal((false, text), (rows[1].IsWaiting, rows[1].Pause?.Text));
        Assert.Equal(1, rows.Count(r => r.IsWaiting));
    }

    [Fact]
    [Trait("AC", "waiting-truth.not-paused")]
    public void SubagentsAtWork_AStop_AQuestion_AnInterruptedTurn_AndAMerge_AreNotPaused()
    {
        List(Ws("plain"), Ws("subagent"), Ws("stop"), Ws("question"), Ws("interrupted"), Ws("merged", "pr"));
        string[] ids = ["plain", "subagent", "stop", "question", "interrupted", "merged"];
        var sessions = ids.ToDictionary(id => id, _ => Guid.NewGuid());
        foreach (var id in ids)
        {
            Start(sessions[id], id);
        }

        Chat(new SubagentsChanged(sessions["subagent"], [new RunningSubagent("t", "Explore", "look", Now)]));
        Read("stop", Req(), stops: [new ReviewStop("s", ReviewStopKind.SpecFinal, null, null, 1, Now)]);
        Read("question", Req([Open("q")]));
        _hub.Apply(new MergesChecked(["merged"], Now));
        foreach (var id in ids)
        {
            EndTurn(sessions[id], interrupted: id == "interrupted");
        }

        Assert.Equal(
            [AttentionRule.Paused, AttentionRule.Working, AttentionRule.SpecStop, AttentionRule.Open, AttentionRule.Idle, AttentionRule.Merged],
            ids.Select(id => Attention(id).Rule));
        Assert.All(ids.Skip(1), id => Assert.Null(Row(id).Pause));
    }

    [Fact]
    [Trait("AC", "waiting-truth.dismiss")]
    public async Task ADismissedStop_IsIdle_AlsoAfterARestart_UntilTheNextTurnEnds()
    {
        using (var history = new SessionHistory(_hub, _data, new FakeTimeProvider(Now)))
        {
            List(Ws("w"));
            await history.FlushAsync();
            Start(S1, "w");
            EndTurn(S1);
            Assert.Equal(AttentionRule.Paused, Attention("w").Rule);

            _hub.Apply(new AgentPauseDismissed(S1, Now));
            Assert.Equal(AttentionRule.Idle, Attention("w").Rule);
            await history.FlushAsync();
        }

        var next = new ForgeHub(null);
        using var restored = new SessionHistory(next, _data, new FakeTimeProvider(Now));
        next.Apply(new RepositoryOpened(Repo, Now));
        next.Apply(new WorkspacesListed([Ws("w")], Now));
        await restored.FlushAsync();
        Assert.Single(next.State.Sessions);
        Assert.Equal(AttentionRule.Idle, WorkspaceAttention.Of(next.State, Ws("w"), null).Rule);

        next.Apply(new MessageSent(S1, "more", Now));
        next.Apply(new ChatEventReceived(new AssistantText(S1, "And now?"), Now));
        next.Apply(new ChatEventReceived(new TurnCompleted(S1, "success", false, "And now?", 0.2m, 0.1m), Now));
        Assert.Equal("And now?", WorkspaceAttention.Of(next.State, Ws("w"), null).Pause?.Text);

        // The folder goes when the test ends; a write that still runs would keep its file open.
        await restored.FlushAsync();
    }

    [Fact]
    [Trait("AC", "waiting-truth.usage-limit")]
    public async Task AUsageLimit_IsKeptWithTheStop_AlsoAfterARestart_WithoutClaudesOwnText()
    {
        var limit = new UsageLimitReached(S1, "five_hour", Now.AddHours(2));
        using (var history = new SessionHistory(_hub, _data, new FakeTimeProvider(Now)))
        {
            List(Ws("w"));
            await history.FlushAsync();
            Start(S1, "w");
            Chat(limit);
            Chat(new AssistantText(S1, "You've hit your 5-hour limit"));
            Chat(new TurnCompleted(S1, "success", true, "You've hit your 5-hour limit", 0.1m, 0.1m));
            Assert.Equal((limit, null), (Attention("w").Pause?.Limit, Attention("w").Pause?.Text));
            Assert.False(Row("w").IsWaiting);
            await history.FlushAsync();
        }

        var next = new ForgeHub(null);
        using var restored = new SessionHistory(next, _data, new FakeTimeProvider(Now));
        next.Apply(new RepositoryOpened(Repo, Now));
        next.Apply(new WorkspacesListed([Ws("w")], Now));
        await restored.FlushAsync();
        Assert.Equal(limit, WorkspaceAttention.Of(next.State, Ws("w"), null).Pause?.Limit);
    }

    [Fact]
    [Trait("AC", "waiting-truth.sent")]
    public void SentAnswers_DoNotWaitWhileTheTurnRuns_AndWaitAgainWhenItEndsWithoutThem()
    {
        List(Ws("w"));
        Read("w", Req([Open("a"), Open("b")]));
        Start(S1, "w");
        _hub.Apply(new DraftSent("w", new Dictionary<string, CardAnswer> { ["a"] = new(0, null), ["b"] = new(1, null) }, Now));

        Assert.Equal((AttentionRule.Working, 0, 2), (Attention("w").Rule, Attention("w").UnlockedOpen, Attention("w").AnswersInFlight));
        Assert.False(Row("w").IsWaiting);

        EndTurn(S1);
        Assert.Equal((AttentionRule.Open, 2, 0), (Attention("w").Rule, Attention("w").UnlockedOpen, Attention("w").AnswersInFlight));
        Assert.Equal(["a", "b"], Attention("w").NotTaken);
        Assert.True(Row("w").IsWaiting);

        Read("w", Req());
        Assert.Empty(Attention("w").NotTaken);
        Assert.False(Row("w").IsWaiting);
    }

    [Fact]
    public void SentAnswersThatWereNotTaken_WaitAgain_WhileTheLeadsCommandRuns_ButNotWhileASubagentWaits()
    {
        List(Ws("w"));
        Read("w", Req([Open("a")]));
        Start(S1, "w");
        _hub.Apply(new DraftSent("w", new Dictionary<string, CardAnswer> { ["a"] = new(0, null) }, Now));
        Chat(new BackgroundCommandsChanged(S1, [new BackgroundCommand("b", "Development server", Now)]));

        EndTurn(S1);
        Assert.Equal((AttentionRule.Open, 1), (Attention("w").Rule, Attention("w").UnlockedOpen));
        Assert.Equal(["a"], Attention("w").NotTaken);

        Chat(new SubagentsChanged(S1, [new RunningSubagent("t", "Explore", "look", Now) { WaitsFor = "Run the tests" }]));
        Assert.Equal(AttentionRule.Working, Attention("w").Rule);
        Assert.Empty(Attention("w").NotTaken);
    }

    [Fact]
    [Trait("AC", "waiting-truth.partial-sent")]
    public void AQuestionThatWasNotSent_StillWaits_WhileTheOtherAnswerIsOnItsWay()
    {
        List(Ws("w"));
        Read("w", Req([Open("a"), Open("b")]));
        Start(S1, "w");
        _hub.Apply(new DraftSent("w", new Dictionary<string, CardAnswer> { ["a"] = new(0, null) }, Now));

        Assert.Equal((AttentionRule.Open, 1, 1), (Attention("w").Rule, Attention("w").UnlockedOpen, Attention("w").AnswersInFlight));
        Assert.Equal(["b"], Assert.IsType<DecisionGroupItem>(Row("w").Item).Cards.Select(c => c.Name));
    }

    [Fact]
    [Trait("AC", "waiting-truth.new-task")]
    public void ANewTaskThatAnsweredWithText_IsPaused_OneThatFailedOrAsks_Waits()
    {
        List();
        var failed = Guid.NewGuid();
        var asks = Guid.NewGuid();
        foreach (var session in (Guid[])[S1, failed, asks])
        {
            Start(session, null, newTask: true);
        }

        EndTurn(S1);
        _hub.Apply(new AgentSessionEnded(failed, false, 1, "boom", Now));
        _hub.Apply(new PermissionRequested(Ask(asks, "p", "dotnet test", PermissionRisk.Normal), Now));

        var rows = WorkRows.Of(_hub.State).ToDictionary(r => r.SessionId!.Value);
        Assert.Equal((false, Question), (rows[S1].IsWaiting, rows[S1].Pause?.Text));
        Assert.True(rows[failed].IsWaiting);
        Assert.True(rows[asks].IsWaiting);
    }

    [Theory]
    [InlineData("verify")]
    [InlineData("integrate")]
    [InlineData("pr")]
    [Trait("AC", "waiting-truth.manual-cases")]
    public void AManualCase_WaitsWithoutAResultAtHead_InTheBannerAndInTheList(string phase)
    {
        List(Ws("w", phase));
        var req = Req() with { Acceptance = [new CaseView("m", "manual", "no", null, [], null, new Dictionary<string, string>())] };
        var failed = new CaseVerification("m", "manual", new LatestResult("FAIL", "head", "developer", null, null, Now), true, false, "failed");

        Read("w", req, Verify(Manual("m", ok: false, recorded: false)));
        Assert.Equal((AttentionRule.ManualCases, 1, true), (Attention("w").Rule, Attention("w").ManualCases, Row("w").IsWaiting));

        foreach (var result in (CaseVerification[])[failed, Manual("m", ok: true)])
        {
            Read("w", req, Verify(result));
            Assert.Equal((AttentionRule.Idle, 0, false), (Attention("w").Rule, Attention("w").ManualCases, Row("w").IsWaiting));
        }
    }

    [Fact]
    [Trait("AC", "waiting-truth.first-seen")]
    public async Task AQuestion_WaitsSinceTheAppSawItAppear_AlsoAfterARestart()
    {
        var seen = Now.AddMinutes(5);
        using (var starts = new WaitStarts(_hub, _data))
        {
            List(Ws("old"), Ws("new"));
            Read("new", Req([Open("a")]), at: seen);
            await starts.FlushAsync();
            Assert.Equal(seen, Row("new").WaitingSince);
        }

        var next = new ForgeHub(null);
        using var again = new WaitStarts(next, _data);
        next.Apply(new RepositoryOpened(Repo, Now.AddHours(1)));
        next.Apply(new WorkspacesListed([Ws("old"), Ws("new")], Now.AddHours(1)));
        await again.FlushAsync();
        next.Apply(new DetailsRead("old", Req([Open("was-there")]), Verify(), Now.AddHours(1)));
        next.Apply(new DetailsRead("new", Req([Open("a")]), Verify(), Now.AddHours(1)));
        await again.FlushAsync();
        var rows = WorkRows.Of(next.State).ToDictionary(r => r.WorkspaceId!);
        Assert.Equal((true, null), (rows["old"].IsWaiting, rows["old"].WaitingSince));
        Assert.Equal(seen, rows["new"].WaitingSince);

        var back = Now.AddHours(3);
        next.Apply(new DetailsRead("new", Req(), Verify(), Now.AddHours(2)));
        next.Apply(new DetailsRead("new", Req([Open("a")]), Verify(), back));
        await again.FlushAsync();
        Assert.Equal(back, WorkRows.Of(next.State).Single(r => r.WorkspaceId == "new").WaitingSince);
    }

    [Fact]
    [Trait("AC", "waiting-truth.order")]
    public void OfOneUrgency_TheLongestWaitIsFirst_AcrossRepositories_AndAnUnknownStartIsLast()
    {
        _hub.Apply(new GroupOpened([Repo, OtherRepo], Now));
        List(Ws("young"), Ws("unknown", "spec", AgentActivity.Waiting), Ws("decide"));
        Read("decide", Req([Open("q")]));
        _hub.Apply(new GroupOpened([Repo, OtherRepo], Now));
        _hub.Apply(new RepositoryRead(OtherRepo, [Ws("old")], true, Now, null, new Dictionary<string, WorkspaceDetail> { ["old"] = Detail("old") }, [], Now));
        var other = Guid.NewGuid();
        _hub.Apply(new AgentSessionOpened(S1, "young", "lead", Now));
        _hub.Apply(new AgentSessionOpened(other, "old", "lead", Now) { Repository = OtherRepo });
        _hub.Apply(new PermissionRequested(Ask(S1, "p1", "a", PermissionRisk.Normal), Now.AddMinutes(-4)));
        _hub.Apply(new PermissionRequested(Ask(other, "p2", "b", PermissionRisk.Normal), Now.AddMinutes(-26)));

        var rows = WorkRows.Of(_hub.State, [Repo, OtherRepo]);

        Assert.Equal(["old", "young", "unknown", "decide"], rows.Select(r => r.Row.WorkspaceId));
        Assert.Equal([Now.AddMinutes(-26), Now.AddMinutes(-4), null, null], rows.Select(r => r.Row.WaitingSince));
    }
}
