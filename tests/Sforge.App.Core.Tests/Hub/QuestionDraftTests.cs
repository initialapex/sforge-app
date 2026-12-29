using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The drafts of question answers in the hub, and what stays of them when the question is withdrawn.</summary>
public sealed class QuestionDraftTests
{
    private const string Other = @"C:\work\other";

    private static readonly QuestionDraft Picked = new([new QuestionPick([1])]);

    private readonly ForgeHub _hub = new(null);
    private readonly List<HubChange> _changes = [];

    public QuestionDraftTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new GroupOpened([Repo, Other], Now));
        _hub.Apply(new WorkspacesListed([Ws("w1"), Ws("w2")], Now));
        _hub.Apply(new RepositoryRead(Other, [Ws("w1")], true, Now, null, new Dictionary<string, WorkspaceDetail>(), [], Now));
        _hub.Apply(new AgentSessionOpened(S1, "w1", "w1-lead", Now));
        _hub.Changed += (_, e) => _changes.AddRange(e.Changes);
    }

    private void Ask(Guid session, string requestId, params string[] questions) =>
        _hub.Apply(new PermissionRequested(Questions.Asked(session, requestId, questions), Now));

    private void Draft(string requestId, QuestionDraft? draft) => _hub.Apply(new QuestionDraftSet(requestId, draft, Now));

    private void Withdraw(string requestId) => _hub.Apply(new PermissionResolved(requestId, Now));

    [Fact]
    public void ADraft_IsKeptOnlyForAWaitingQuestion()
    {
        _hub.Apply(new PermissionRequested(InboxFixture.Ask(S1, "bash", "dir", PermissionRisk.Normal), Now));
        _changes.Clear();

        Draft("bash", Picked);
        Draft("unknown", Picked);

        Assert.Empty(_hub.State.QuestionDrafts);
        Assert.Empty(_changes);
    }

    [Fact]
    public void ADraft_TellsItsChange_AndTheSameOneAgainDoesNot()
    {
        Ask(S1, "q", "Which?");
        _changes.Clear();

        Draft("q", Picked);
        Draft("q", new QuestionDraft([new QuestionPick([1])]));
        Draft("q", new QuestionDraft([QuestionPick.None]));

        Assert.Equal<HubChange>([new QuestionDraftChanged("q", null, Picked), new QuestionDraftChanged("q", Picked, null)], _changes);
        Assert.Empty(_hub.State.QuestionDrafts);
    }

    [Fact]
    public void AnAnsweredQuestion_LeavesNothingBehind()
    {
        Ask(S1, "q", "Which?");
        Draft("q", Picked);

        _hub.Apply(new PermissionResolved("q", Now) { Answer = PermissionAnswer.Answered(new Dictionary<string, string> { ["Which?"] = "b" }) });

        Assert.Empty(_hub.State.QuestionDrafts);
        Assert.Empty(_hub.State.CancelledQuestions);
    }

    [Fact]
    public void AWithdrawnQuestion_KeepsItsPicks_WithoutTheCountdown()
    {
        Ask(S1, "q", "Which?");
        Draft("q", Picked with { Countdown = new SendCountdown(Now.AddSeconds(5)) });

        Withdraw("q");

        Assert.Equal(Picked, Assert.Single(_hub.State.CancelledQuestions).Draft);
        Assert.Empty(_hub.State.QuestionDrafts);
    }

    [Fact]
    public void AnOpened其他WithoutText_IsNoAnswerToKeep()
    {
        Ask(S1, "q", "Which?");
        Draft("q", new QuestionDraft([new QuestionPick([], " ")]));

        Withdraw("q");

        Assert.Empty(_hub.State.CancelledQuestions);
    }

    [Fact]
    public void TheEndOfTheSession_KeepsThePicksOfItsQuestions()
    {
        Ask(S1, "q", "Which?");
        Draft("q", Picked);

        _hub.Apply(new AgentSessionEnded(S1, Stopped: false, 1, "boom", Now));

        Assert.Equal("q", Assert.Single(CancelledQuestions.In(_hub.State, "w1")).Ask.RequestId);

        // A new agent of the workspace does not take them away.
        _hub.Apply(new AgentSessionOpened(Guid.NewGuid(), "w1", "w1-lead", Now.AddMinutes(1)));
        Assert.Single(CancelledQuestions.In(_hub.State, "w1"));
        Assert.Empty(CancelledQuestions.In(_hub.State, "w2"));
    }

    [Fact]
    public void AnotherRepositoryOfTheGroup_KeepsItsOwn_AlsoWithTheSameId()
    {
        _hub.Apply(new AgentSessionOpened(S2, "w1", "w1-lead", Now) { Repository = Other });
        Ask(S2, "q", "Which?");
        Draft("q", Picked);
        Withdraw("q");

        Assert.Empty(CancelledQuestions.In(_hub.State, "w1"));
        Assert.Single(CancelledQuestions.In(_hub.State.In(Other)!, "w1"));

        // The end of the workspace with the same id here is not its end.
        _hub.Apply(new WorkspaceEnded(Repo, "w1", Now));
        Assert.Single(_hub.State.CancelledQuestions);
        _hub.Apply(new WorkspaceEnded(Other, "w1", Now));
        Assert.Empty(_hub.State.CancelledQuestions);
    }

    [Fact]
    public void AWorkspaceThatLeavesTheList_TakesItsCancelledQuestionsWithIt()
    {
        Ask(S1, "q", "Which?");
        Draft("q", Picked);
        Withdraw("q");

        _hub.Apply(new WorkspacesListed([Ws("w1"), Ws("w2")], Now));
        Assert.Single(_hub.State.CancelledQuestions);
        _hub.Apply(new WorkspacesListed([Ws("w2")], Now));

        Assert.Empty(_hub.State.CancelledQuestions);
    }

    [Fact]
    public void ADeletedChat_TakesItsDraftsAndCancelledQuestionsWithIt()
    {
        _hub.Apply(new AgentSessionOpened(S2, null, "chat", Now));
        Ask(S2, "q1", "Which?");
        Draft("q1", Picked);
        Withdraw("q1");
        Ask(S2, "q2", "Which?");
        Draft("q2", Picked);

        _hub.Apply(new ChatDeleted(S2, Now));

        Assert.Empty(_hub.State.CancelledQuestions);
        Assert.Empty(_hub.State.QuestionDrafts);
        Assert.Contains(new QuestionDraftChanged("q2", Picked, null), _changes);
    }

    [Fact]
    public void Dismissing_TakesOnlyThatOne()
    {
        foreach (var id in new[] { "q1", "q2" })
        {
            Ask(S1, id, "Which?");
            Draft(id, Picked);
            Withdraw(id);
        }

        _hub.Apply(new CancelledQuestionsDismissed("q1", Now));

        Assert.Equal("q2", Assert.Single(_hub.State.CancelledQuestions).Ask.RequestId);
    }

    [Fact]
    public void QuestionsWithTheSameText_BothReachTheAgent()
    {
        var questions = Questions.Asked(S1, "q", "Which?", "Which?", "How?").Questions!;

        Assert.Equal(new Dictionary<string, string> { ["Which?"] = "a, b", ["How?"] = "b" }, QuestionAnswers.Of(questions, ["a", "b", "b"]));
        Assert.Null(QuestionAnswers.Of(questions, ["a", null, "b"]));
    }

    [Fact]
    public void TheBackground_IsNotATextThatStillGrows_NorOneOfAnotherQuestion()
    {
        const string Text = "The list loads again after each reconnect.";
        _hub.Apply(new MessageSent(S1, "go", Now));
        _hub.Apply(new ChatEventReceived(new AssistantText(S1, Text), Now));
        Ask(S1, "q", "Which?");

        Assert.Equal(Text, QuestionBackground.Of(_hub.State, S1, "q"));
        Assert.Null(QuestionBackground.Of(_hub.State, S1, "unknown"));
        Assert.Null(QuestionBackground.Of(_hub.State, S2, "q"));
    }
}
