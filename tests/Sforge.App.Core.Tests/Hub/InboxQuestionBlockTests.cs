using System.Text.Json;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>
/// A workspace whose app agent asks shows its questions in one section only (hide-style, after-answer,
/// permission-scope, terminal-wait-unchanged decisions).
/// </summary>
public sealed class InboxQuestionBlockTests
{
    private const string Terminal = "9ea63db2-0000-0000-0000-000000000000";

    private const string TwoQuestions = """
        {"questions":[
          {"question":"Question a","header":"a","options":[{"label":"yes"},{"label":"no"}]},
          {"question":"Question b","header":"b","options":[{"label":"yes"},{"label":"no"}]}
        ]}
        """;

    private readonly ForgeHub _hub = new(null);

    public InboxQuestionBlockTests() => _hub.Apply(new RepositoryOpened(Repo, Now));

    private Inbox Inbox => InboxBuilder.Build(_hub.State);

    // What the inbox lists, one line per item: its section, workspace and what it is.
    private IEnumerable<string> Shown => Inbox.Sections.SelectMany(s => s.Items.Select(i => $"{s.Key} {i.WorkspaceId} " + i switch
    {
        PermissionItem { Permission.Ask: var ask } => ask.RequestId,
        DecisionGroupItem group => string.Join(',', group.Cards.Select(c => c.Name)),
        _ => i.GetType().Name,
    }));

    private void List(params (WorkspaceInfo Workspace, string[] Open)[] workspaces)
    {
        _hub.Apply(new WorkspacesListed([.. workspaces.Select(w => w.Workspace)], Now));
        foreach (var (workspace, open) in workspaces)
        {
            _hub.Apply(new DetailsRead(workspace.Id, Req([.. open.Select(name => Open(name))]), Verify(), Now));
        }
    }

    private void StartTurn(Guid session, string workspaceId)
    {
        _hub.Apply(new AgentSessionOpened(session, workspaceId, workspaceId + "-lead", Now));
        _hub.Apply(new MessageSent(session, "go", Now));
    }

    private void AskQuestions(Guid session, string requestId) =>
        _hub.Apply(new PermissionRequested(
            new PermissionAsked(session, requestId, "AskUserQuestion", "tool-" + requestId, JsonDocument.Parse(TwoQuestions).RootElement.Clone(), PermissionRisk.Normal, [], null), Now));

    private void Answer(string requestId) =>
        _hub.Apply(new PermissionResolved(requestId, Now)
        {
            Answer = PermissionAnswer.Answered(new Dictionary<string, string> { ["Question a"] = "yes", ["Question b"] = "no" }),
        });

    private void EndTurn(Guid session) =>
        _hub.Apply(new ChatEventReceived(new TurnCompleted(session, "success", false, "ok", 0.1m, 0.1m), Now));

    [Fact]
    [Trait("AC", "inbox.question-one-block")]
    public void WhileTheAgentAsks_ItsWorkspaceHasNoCards_AndAPermissionElsewhereKeepsThem()
    {
        List((Ws("a"), ["a", "b"]), (Ws("b"), ["q"]));
        StartTurn(S1, "a");
        StartTurn(S2, "b");
        AskQuestions(S1, "question");
        _hub.Apply(new PermissionRequested(Ask(S2, "permission", "git push", PermissionRisk.Normal), Now));

        Assert.Equal(["Stops a question", "Stops b permission", "Decide b q"], Shown);
        Assert.Equal(3, Inbox.Count);
        Assert.Equal((0, 1), (Inbox.ByWorkspace["a"].Decisions, Inbox.ByWorkspace["b"].Decisions));
    }

    [Fact]
    [Trait("AC", "inbox.question-after-answer")]
    public void AfterTheAnswer_TheCardsStayAway_UntilTheTurnEnds()
    {
        List((Ws("a"), ["a", "b"]));
        StartTurn(S1, "a");
        AskQuestions(S1, "question");

        Answer("question");
        Assert.Empty(Shown);
        Assert.Equal(0, Inbox.Count);

        // The agent often asks to edit the spec next: the answered questions do not come back beside that prompt.
        _hub.Apply(new PermissionRequested(Ask(S1, "edit", "edit req.md", PermissionRisk.Normal), Now));
        Assert.Equal(["Stops a edit"], Shown);

        _hub.Apply(new PermissionResolved("edit", Now) { Answer = PermissionAnswer.AllowOnce });
        EndTurn(S1);
        Assert.Equal(["Decide a a,b"], Shown);
        Assert.Equal(2, Inbox.Count);
    }

    [Fact]
    [Trait("AC", "inbox.question-after-answer")]
    public void AWithdrawnQuestion_BringsTheCardsBack()
    {
        List((Ws("a"), ["a", "b"]));
        StartTurn(S1, "a");
        AskQuestions(S1, "question");
        Assert.Equal(["Stops a question"], Shown);

        _hub.Apply(new PermissionResolved("question", Now));

        Assert.Equal(["Decide a a,b"], Shown);
    }

    // A session stopped in the middle of a turn never reports its end: the next turn starts without the old answer.
    [Fact]
    [Trait("AC", "inbox.question-after-answer")]
    public void ATurnCutOffAfterTheAnswer_DoesNotHideTheCardsOfTheNextTurn()
    {
        List((Ws("a"), ["a", "b"]));
        StartTurn(S1, "a");
        AskQuestions(S1, "question");
        Answer("question");
        Assert.Empty(Shown);

        _hub.Apply(new AgentSessionEnded(S1, true, 0, null, Now));
        Assert.Equal(["Decide a a,b"], Shown);

        StartTurn(S1, "a");
        Assert.Equal(["Decide a a,b"], Shown);
    }

    // The app went away in the middle of the turn: the history holds the answer and no end.
    [Fact]
    public void ARestoredSessionThatStoppedAfterTheAnswer_ShowsTheCards()
    {
        List((Ws("a"), ["a", "b"]));
        var ask = new PermissionAsked(S1, "question", "AskUserQuestion", "tool-question", JsonDocument.Parse(TwoQuestions).RootElement.Clone(), PermissionRisk.Normal, [], null);

        _hub.Apply(new SessionRestored(
            S1,
            "a",
            "a-lead",
            [
                new AgentSessionOpened(S1, "a", "a-lead", Now),
                new MessageSent(S1, "go", Now),
                new PermissionRequested(ask, Now),
                new PermissionResolved("question", Now) { Answer = PermissionAnswer.Answered(new Dictionary<string, string> { ["Question a"] = "yes" }) },
            ],
            Now));

        Assert.Equal(["Decide a a,b"], Shown);
    }

    [Fact]
    [Trait("AC", "inbox.question-terminal-wait")]
    public void ATerminalThatWaitsBesideTheQuestion_IsNotListedInstead()
    {
        var workspace = Ws("a", activity: AgentActivity.Waiting, updated: Now) with
        {
            Sessions = new ListedSessions([new ListedSession(Terminal, AgentActivity.Waiting, Now)]),
        };
        List((workspace, ["a"]));
        StartTurn(S1, "a");
        AskQuestions(S1, "question");

        Assert.Equal(["Stops a question"], Shown);
    }
}
