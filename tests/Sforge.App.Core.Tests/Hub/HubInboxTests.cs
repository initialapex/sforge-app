using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The inbox slices of the hub: permissions, app sessions, drafts, and merges (core-shapes decision).</summary>
public sealed class HubInboxTests
{
    private const string Name = "20261211-x-lead";

    private static readonly Guid S = Guid.Parse("e350fa78-393d-48a7-9663-b1041e57eb25");
    private static readonly DateTimeOffset T0 = Now;

    private readonly ForgeHub _hub = new(null);
    private readonly List<HubChangedEventArgs> _events = [];
    private readonly WorkspaceInfo _w1 = Ws("w1", "pr");
    private readonly WorkspaceInfo _w2 = Ws("w2");

    public HubInboxTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, T0));
        _hub.Apply(new WorkspacesListed([_w1, _w2], T0));
        _hub.Changed += (_, e) => _events.Add(e);
    }

    private static readonly PermissionAsked P1 = Ask(S, "p1", "git push origin develop", PermissionRisk.Risky,
        new GuardFinding("git-push-protected", "Pushes to the protected branch 'develop'."));

    private static readonly PermissionAsked P2 = Ask(S, "p2", "dotnet build", PermissionRisk.Normal);

    private void OpenSession() => _hub.Apply(new AgentSessionOpened(S, "w1", Name, T0));

    [Fact]
    [Trait("AC", "inbox.hub-permissions")]
    public void PermissionRequested_AddsItWithItsTime()
    {
        OpenSession();

        _hub.Apply(new PermissionRequested(P1, T0.AddSeconds(5)));

        var pending = new PendingPermission(P1, T0.AddSeconds(5));
        Assert.Equal([pending], _hub.State.Permissions);
        Assert.Equal<HubChange>([new PermissionAdded(pending)], _events[^1].Changes);
    }

    [Fact]
    [Trait("AC", "inbox.hub-permissions")]
    public void PermissionsStayInArrivalOrder()
    {
        OpenSession();

        _hub.Apply(new PermissionRequested(P1, T0.AddSeconds(5)));
        _hub.Apply(new PermissionRequested(P2, T0.AddSeconds(6)));

        Assert.Equal(["p1", "p2"], _hub.State.Permissions.Select(p => p.Ask.RequestId));
    }

    [Fact]
    [Trait("AC", "inbox.hub-permissions")]
    public void PermissionResolved_RemovesIt()
    {
        OpenSession();
        _hub.Apply(new PermissionRequested(P1, T0.AddSeconds(5)));
        _hub.Apply(new PermissionRequested(P2, T0.AddSeconds(6)));

        _hub.Apply(new PermissionResolved("p1", T0.AddSeconds(7)));

        Assert.Equal(["p2"], _hub.State.Permissions.Select(p => p.Ask.RequestId));
        Assert.Equal<HubChange>([new PermissionRemoved(new PendingPermission(P1, T0.AddSeconds(5)))], _events[^1].Changes);
    }

    [Fact]
    [Trait("AC", "inbox.hub-permissions")]
    public void ResolvingAnUnknownRequest_ChangesNothing()
    {
        OpenSession();
        _hub.Apply(new PermissionRequested(P2, T0.AddSeconds(6)));
        var before = _hub.State.Permissions;

        _hub.Apply(new PermissionResolved("unknown", T0.AddSeconds(7)));

        Assert.Same(before, _hub.State.Permissions);
        Assert.Empty(_events[^1].Changes);
    }

    [Fact]
    [Trait("AC", "inbox.hub-permissions")]
    public void AnotherRepository_KeepsThePermissions()
    {
        OpenSession();
        _hub.Apply(new PermissionRequested(P1, T0.AddSeconds(5)));

        _hub.Apply(new RepositoryOpened(@"C:\work\other", T0.AddSeconds(10)));

        Assert.Equal(["p1"], _hub.State.Permissions.Select(p => p.Ask.RequestId));
    }

    [Fact]
    [Trait("AC", "inbox.hub-sessions")]
    public void SessionOpened_IsRunning()
    {
        _hub.Apply(new AgentSessionOpened(S, "w1", Name, T0));

        var session = new AgentSessionInfo(S, "w1", Name, AgentSessionState.Running, null, null, T0);
        Assert.Equal([session], _hub.State.Sessions);
        Assert.Equal<HubChange>([new AgentSessionChanged(null, session)], _events[^1].Changes);
    }

    [Fact]
    [Trait("AC", "inbox.hub-sessions")]
    public void SessionEndedOnItsOwn_IsFailed_WithExitCodeAndTail()
    {
        _hub.Apply(new AgentSessionOpened(S, "w1", Name, T0));

        _hub.Apply(new AgentSessionEnded(S, false, 1, "boom", T0.AddMinutes(1)));

        var session = Assert.Single(_hub.State.Sessions);
        Assert.Equal(AgentSessionState.Failed, session.State);
        Assert.Equal(1, session.ExitCode);
        Assert.Equal("boom", session.StdErrTail);
        Assert.Equal("w1", session.WorkspaceId);
        var change = Assert.IsType<AgentSessionChanged>(Assert.Single(_events[^1].Changes));
        Assert.Equal(AgentSessionState.Running, change.Before?.State);
        Assert.Equal(session, change.After);
    }

    [Fact]
    [Trait("AC", "inbox.hub-sessions")]
    public void SessionOpenedAgain_IsRunning_AndClearsExitCodeAndTail()
    {
        _hub.Apply(new AgentSessionOpened(S, "w1", Name, T0));
        _hub.Apply(new AgentSessionEnded(S, false, 1, "boom", T0.AddMinutes(1)));

        _hub.Apply(new AgentSessionOpened(S, "w1", Name, T0.AddMinutes(2)));

        var session = Assert.Single(_hub.State.Sessions);
        Assert.Equal(AgentSessionState.Running, session.State);
        Assert.Null(session.ExitCode);
        Assert.Null(session.StdErrTail);
    }

    [Fact]
    [Trait("AC", "inbox.hub-sessions")]
    public void SessionStoppedByTheApp_IsStopped_NotFailed()
    {
        _hub.Apply(new AgentSessionOpened(S, "w1", Name, T0));

        _hub.Apply(new AgentSessionEnded(S, true, 0, string.Empty, T0.AddMinutes(1)));

        Assert.Equal(AgentSessionState.Stopped, Assert.Single(_hub.State.Sessions).State);
    }

    private void ReadOpen(params string[] slugs) =>
        _hub.Apply(new DetailsRead("w1", Req([.. slugs.Select(s => Open(s))]), null, T0));

    [Fact]
    [Trait("AC", "inbox.hub-drafts")]
    public void DraftAnswerSet_KeepsOptionAndOtherAnswers()
    {
        ReadOpen("a", "b");

        _hub.Apply(new DraftAnswerSet("w1", "a", new CardAnswer(0, null), T0));
        var first = Assert.IsType<DraftChanged>(Assert.Single(_events[^1].Changes));
        _hub.Apply(new DraftAnswerSet("w1", "b", new CardAnswer(null, "use 45 s"), T0));

        Assert.Equal("w1", first.WorkspaceId);
        Assert.Null(first.Before);
        var answers = _hub.State.Drafts["w1"].Answers;
        Assert.Equal(2, answers.Count);
        Assert.Equal(new CardAnswer(0, null), answers["a"]);
        Assert.Equal(new CardAnswer(null, "use 45 s"), answers["b"]);
    }

    [Fact]
    [Trait("AC", "inbox.hub-drafts")]
    public void DraftAnswerSetAgain_ReplacesTheAnswer()
    {
        ReadOpen("a", "b");
        _hub.Apply(new DraftAnswerSet("w1", "a", new CardAnswer(0, null), T0));

        _hub.Apply(new DraftAnswerSet("w1", "a", new CardAnswer(1, null), T0));

        Assert.Equal(new CardAnswer(1, null), _hub.State.Drafts["w1"].Answers["a"]);
    }

    [Fact]
    [Trait("AC", "inbox.hub-drafts")]
    public void DraftAnswerCleared_RemovesOnlyThatAnswer()
    {
        ReadOpen("a", "b");
        _hub.Apply(new DraftAnswerSet("w1", "a", new CardAnswer(1, null), T0));
        _hub.Apply(new DraftAnswerSet("w1", "b", new CardAnswer(null, "use 45 s"), T0));

        _hub.Apply(new DraftAnswerCleared("w1", "b", T0));

        Assert.Equal(["a"], _hub.State.Drafts["w1"].Answers.Keys);
    }

    [Fact]
    [Trait("AC", "inbox.hub-drafts")]
    public void DetailsWithoutAnOpenEntry_DropItsAnswer()
    {
        ReadOpen("a", "b");
        _hub.Apply(new DraftAnswerSet("w1", "a", new CardAnswer(1, null), T0));
        _hub.Apply(new DraftAnswerSet("w1", "b", new CardAnswer(null, "use 45 s"), T0));

        ReadOpen("b");

        Assert.Equal(["b"], _hub.State.Drafts["w1"].Answers.Keys);
    }

    [Fact]
    [Trait("AC", "inbox.hub-drafts")]
    public void DetailsWithoutTheLastAnsweredEntry_LeaveNoDraft()
    {
        ReadOpen("a", "b");
        _hub.Apply(new DraftAnswerSet("w1", "a", new CardAnswer(1, null), T0));

        ReadOpen("b");

        Assert.False(_hub.State.Drafts.ContainsKey("w1"));
        Assert.Contains(_events[^1].Changes, c => c is DraftChanged { WorkspaceId: "w1", After: null });
    }

    [Fact]
    [Trait("AC", "inbox.hub-merges")]
    public void MergesChecked_SetsMerged()
    {
        _hub.Apply(new MergesChecked(["w1"], T0));

        Assert.Equal(["w1"], _hub.State.Merged);
        var change = Assert.IsType<MergesChanged>(Assert.Single(_events[^1].Changes));
        Assert.Equal(["w1"], change.Merged);
    }

    [Fact]
    [Trait("AC", "inbox.hub-merges")]
    public void SameMergesAgain_ListNoChange()
    {
        _hub.Apply(new MergesChecked(["w1"], T0));

        _hub.Apply(new MergesChecked(["w1"], T0.AddMinutes(5)));

        Assert.Equal(["w1"], _hub.State.Merged);
        Assert.Empty(_events[^1].Changes);
    }

    [Fact]
    [Trait("AC", "inbox.hub-merges")]
    public void AListWithoutTheWorkspace_RemovesItFromMerged()
    {
        _hub.Apply(new MergesChecked(["w1"], T0));

        _hub.Apply(new WorkspacesListed([_w2], T0.AddMinutes(1)));

        Assert.Empty(_hub.State.Merged);
    }

    [Fact]
    [Trait("AC", "inbox.hub-merges")]
    public void MergeCheckFailed_KeepsMerged_AndSetsTheError()
    {
        _hub.Apply(new MergesChecked(["w1"], T0));

        _hub.Apply(new MergeCheckFailed("fetch failed", T0.AddMinutes(5)));

        Assert.Equal(["w1"], _hub.State.Merged);
        Assert.Equal("fetch failed", _hub.State.MergeError);
    }

    // inbox.hub-sent: w1 with Open a and b, both answered.
    private void AnsweredAB()
    {
        ReadOpen("a", "b");
        _hub.Apply(new DraftAnswerSet("w1", "a", new CardAnswer(0, null), T0));
        _hub.Apply(new DraftAnswerSet("w1", "b", new CardAnswer(null, "use 45 s"), T0));
    }

    private static Dictionary<string, CardAnswer> SentAB() => new(StringComparer.Ordinal)
    {
        ["a"] = new CardAnswer(0, null),
        ["b"] = new CardAnswer(null, "use 45 s"),
    };

    [Fact]
    [Trait("AC", "inbox.hub-sent")]
    public void DraftSent_KeepsThePicks_AndRecordsWhatWasSentAndWhen()
    {
        AnsweredAB();
        var at = T0.AddMinutes(2);

        _hub.Apply(new DraftSent("w1", SentAB(), at));

        var draft = _hub.State.Drafts["w1"];
        Assert.Equal(2, draft.Answers.Count);
        var sent = Assert.IsType<SentAnswers>(draft.Sent);
        Assert.Equal(at, sent.At);
        Assert.Equal(new CardAnswer(0, null), sent.Answers["a"]);
        Assert.Equal(new CardAnswer(null, "use 45 s"), sent.Answers["b"]);
        Assert.Contains(_events[^1].Changes, c => c is DraftChanged { WorkspaceId: "w1" });
    }

    [Fact]
    [Trait("AC", "inbox.hub-sent")]
    public void APickChangedAfterTheSend_KeepsWhatWasSent()
    {
        AnsweredAB();
        _hub.Apply(new DraftSent("w1", SentAB(), T0.AddMinutes(2)));

        _hub.Apply(new DraftAnswerSet("w1", "b", new CardAnswer(null, "use 60 s"), T0.AddMinutes(3)));

        var draft = _hub.State.Drafts["w1"];
        Assert.Equal(new CardAnswer(null, "use 60 s"), draft.Answers["b"]);
        Assert.Equal(new CardAnswer(null, "use 45 s"), draft.Sent!.Answers["b"]);
        Assert.Equal(T0.AddMinutes(2), draft.Sent.At);
    }

    [Fact]
    [Trait("AC", "inbox.hub-sent")]
    public void AnEntryThatLeftOpen_LeavesThePicksAndTheSentAnswers()
    {
        AnsweredAB();
        _hub.Apply(new DraftSent("w1", SentAB(), T0.AddMinutes(2)));

        ReadOpen("b");

        var draft = _hub.State.Drafts["w1"];
        Assert.Equal(["b"], draft.Answers.Keys);
        Assert.Equal(["b"], draft.Sent!.Answers.Keys);
    }

    [Fact]
    [Trait("AC", "inbox.hub-sent")]
    public void AnotherRepository_LeavesNoDraftAndNothingSent()
    {
        AnsweredAB();
        _hub.Apply(new DraftSent("w1", SentAB(), T0.AddMinutes(2)));

        _hub.Apply(new RepositoryOpened(@"C:\work\other", T0.AddMinutes(5)));

        Assert.Empty(_hub.State.Drafts);
    }
}
