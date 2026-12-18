using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>Line comments on the 規格 tab (feature F, mockup spec-review-v1): drafts, submit, threads, changes.</summary>
public sealed class SpecReviewTests
{
    private const string Id = "w1";

    // The app's own session in w1.
    private static readonly Guid S1 = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly DecisionView Store = Decision("store", "keep it in review.json", "drafts survive a restart");
    private static readonly DecisionView Render = Decision("render-tech", "stay WPF", "items 4 and 7");
    private static readonly CaseView CaseA = Case("a.one", given: "A workspace", steps: ["add -> draft", "send -> sent"]);
    private static readonly OpenView EntryA = Open("a", "Which one?", ["one", "two"]);

    private readonly DetailHarness _h = new();
    private readonly FakeConversations _conversations = new();
    private readonly FakeReviewStore _store = new();
    private readonly Localizer _localizer = new(AppLocale.TraditionalChinese);

    private ForgeHub Hub => _h.Hub;

    private static string Worktree => Ws(Id, "spec").Path;

    private WorkspaceDetailViewModel Page()
    {
        var page = new WorkspaceDetailViewModel(
            Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, _localizer, _h.Time, null, null, _conversations, _h.Notifications, null, _store);
        page.Open(Id);
        return page;
    }

    private void Workspace(bool session, ReqView req)
    {
        _h.List(Ws(Id, "spec"));
        _h.Read(Id, req, Verify());
        if (session)
        {
            Hub.Apply(new AgentSessionOpened(S1, Id, Id + "-lead", Now));
        }
    }

    private static ReqView Spec(DecisionView[]? decisions = null, CaseView[]? cases = null, OpenView[]? open = null) =>
        Req("The goal", decisions ?? [Store, Render], cases ?? [CaseA], open ?? []);

    // The agent changed the req: the details are read again.
    private void Reread(ReqView req) => _h.Read(Id, req, Verify());

    private static void Comment(SpecReviewViewModel review, string anchor, string text)
    {
        var line = review.Line(anchor);
        line.StartCommentCommand.Execute(null);
        line.NewText = text;
        line.AddCommentCommand.Execute(null);
    }

    private static async Task Submit(SpecReviewViewModel review, string overall = "")
    {
        review.SubmitCommand.Execute(null);
        review.OverallComment = overall;
        await review.ConfirmSubmitCommand.ExecuteAsync(null);
    }

    private ReviewFile Saved => _store.Files[Worktree];

    private static CommentThreadViewModel Thread(SpecReviewViewModel review, string anchor) => Assert.Single(review.Line(anchor).Threads);

    [Fact]
    [Trait("AC", "spec-review.draft")]
    public void AddComment_ShowsADraftUnderTheLine_AndSavesIt()
    {
        Workspace(session: true, Spec());
        var review = Page().Review;

        Comment(review, "Decision-store", "為什麼不用記憶體？");

        var comment = Assert.Single(Thread(review, "Decision-store").Comments);
        Assert.Equal("c1", comment.Id);
        Assert.Equal("為什麼不用記憶體？", comment.Text);
        Assert.True(comment.IsDraft);
        Assert.Equal(1, review.DraftCount);
        var saved = Assert.Single(Saved.Comments);
        Assert.Equal(("c1", "Decision-store", CommentState.Draft), (saved.Id, saved.Anchor, saved.State));
        Assert.Equal("keep it in review.json", saved.LineText);
    }

    [Fact]
    [Trait("AC", "spec-review.draft")]
    public void EachNewComment_GetsTheNextId()
    {
        Workspace(session: true, Spec());
        var review = Page().Review;

        Comment(review, "Goal", "one");
        Comment(review, "CaseStep-a.one-2", "two");

        Assert.Equal(["c1", "c2"], Saved.Comments.Select(c => c.Id));
        Assert.Equal("c2", Assert.Single(Thread(review, "CaseStep-a.one-2").Comments).Id);
        Assert.Equal(2, review.DraftCount);
    }

    [Fact]
    [Trait("AC", "spec-review.draft")]
    public void EditAndDeleteADraft_AreSaved()
    {
        Workspace(session: true, Spec());
        var review = Page().Review;
        Comment(review, "Goal", "first");
        Comment(review, "Decision-store", "second");

        var first = Assert.Single(Thread(review, "Goal").Comments);
        first.EditCommand.Execute(null);
        first.EditText = "first, edited";
        first.SaveEditCommand.Execute(null);
        Assert.Single(Thread(review, "Decision-store").Comments).DeleteCommand.Execute(null);

        Assert.Equal("first, edited", Assert.Single(Saved.Comments).Text);
        Assert.Empty(review.Line("Decision-store").Threads);
        Assert.Equal(1, review.DraftCount);
    }

    [Fact]
    [Trait("AC", "spec-review.draft")]
    public void DraftsSavedEarlier_ShowWhenThePageOpens()
    {
        _store.Files[Worktree] = new ReviewFile(
            2, [new ReviewComment("c1", "Decision-render-tech", "stay WPF", "Why not web?", CommentState.Draft, null, false, Now, null)], [], null);
        Workspace(session: true, Spec());

        var review = Page().Review;

        Assert.Equal("Why not web?", Assert.Single(Thread(review, "Decision-render-tech").Comments).Text);
        Assert.Equal(1, review.DraftCount);
    }

    [Fact]
    [Trait("AC", "spec-review.draft")]
    public void WithoutASession_DraftsCanBeAdded_SubmitIsDisabled()
    {
        Workspace(session: false, Spec());
        var review = Page().Review;

        Comment(review, "Goal", "a note");

        Assert.False(review.HasSession);
        Assert.Equal(1, review.DraftCount);
        Assert.False(review.SubmitCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "spec-review.draft")]
    public void WithNothingToSend_SubmitIsDisabled()
    {
        Workspace(session: true, Spec());

        Assert.False(Page().Review.SubmitCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "spec-review.submit")]
    public async Task Submit_SendsOneMessage_WithEveryDraftTheAnswersTheOverallAndTheReplyFile()
    {
        Workspace(session: true, Spec(open: [EntryA]));
        var page = Page();
        var review = page.Review;
        Comment(review, "Decision-store", "為什麼不用記憶體？");
        Comment(review, "CaseStep-a.one-2", "Also the error case");
        Assert.IsType<DecisionGroupViewModel>(page.OpenGroup).Cards.Single(c => c.Slug == "a").Options[1].IsSelected = true;
        Assert.Equal(1, review.AnswerCount);

        await Submit(review, "整體可以");

        var (workspace, text) = Assert.Single(_conversations.Sent);
        Assert.Equal(Id, workspace);
        Assert.Contains("[c1]", text, StringComparison.Ordinal);
        Assert.Contains("為什麼不用記憶體？", text, StringComparison.Ordinal);
        Assert.Contains("Decision-store", text, StringComparison.Ordinal);
        Assert.Contains("keep it in review.json", text, StringComparison.Ordinal);
        Assert.Contains("[c2]", text, StringComparison.Ordinal);
        Assert.Contains("Also the error case", text, StringComparison.Ordinal);
        Assert.Contains("Which one?", text, StringComparison.Ordinal);
        Assert.Contains("two", text, StringComparison.Ordinal);
        Assert.Contains("整體可以", text, StringComparison.Ordinal);
        Assert.Contains(ReviewPaths.RepliesRelative, text, StringComparison.Ordinal);
        Assert.Contains("## c", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "spec-review.submit")]
    public async Task AfterASentReview_DraftsAreSent_ARoundIsRecorded_TheSpecIsTheSnapshot_AnswersCountAsSent()
    {
        Workspace(session: true, Spec(open: [EntryA]));
        var page = Page();
        var review = page.Review;
        Comment(review, "Goal", "Shorter please");
        Assert.IsType<DecisionGroupViewModel>(page.OpenGroup).Cards.Single(c => c.Slug == "a").Options[0].IsSelected = true;

        await Submit(review, "ok");

        Assert.Equal(CommentState.Sent, Assert.Single(Saved.Comments).State);
        Assert.False(Assert.Single(Thread(review, "Goal").Comments).IsDraft);
        var round = Assert.Single(Saved.Rounds);
        Assert.Equal((1, "ok"), (round.Number, round.Overall));
        Assert.Equal(SpecLines.From(Spec(open: [EntryA])), Saved.Snapshot);
        Assert.Equal(0, review.DraftCount);
        Assert.Equal(0, review.AnswerCount);
        Assert.True(Hub.State.Drafts[Id].Sent?.Answers.ContainsKey("a"));
        Assert.False(review.IsSubmitPanelOpen);
    }

    [Fact]
    [Trait("AC", "spec-review.submit")]
    public async Task AFailedSend_KeepsTheDraftsAndTheAnswers_AndShowsTheError()
    {
        Workspace(session: true, Spec(open: [EntryA]));
        var page = Page();
        var review = page.Review;
        Comment(review, "Goal", "Shorter please");
        Assert.IsType<DecisionGroupViewModel>(page.OpenGroup).Cards.Single(c => c.Slug == "a").Options[0].IsSelected = true;
        _conversations.Result = false;

        await Submit(review);

        Assert.Equal(CommentState.Draft, Assert.Single(Saved.Comments).State);
        Assert.Empty(Saved.Rounds);
        Assert.Equal(1, review.DraftCount);
        Assert.Equal(1, review.AnswerCount);
        Assert.False(string.IsNullOrEmpty(review.ErrorText));

        _conversations.Result = true;
        await review.RetryCommand.ExecuteAsync(null);

        Assert.Equal(2, _conversations.Sent.Count);
        Assert.Equal(CommentState.Sent, Assert.Single(Saved.Comments).State);
        Assert.Null(review.ErrorText);
    }

    [Fact]
    [Trait("AC", "spec-review.thread")]
    public async Task TheAgentsReply_ShowsUnderItsComment()
    {
        Workspace(session: true, Spec());
        var review = Page().Review;
        Comment(review, "Decision-store", "Why a file?");
        await Submit(review);

        _store.Reply(Worktree, "c1", "So drafts survive a restart.");
        Reread(Spec());

        var comment = Assert.Single(Thread(review, "Decision-store").Comments);
        Assert.Equal(["So drafts survive a restart."], comment.Replies);
    }

    [Fact]
    [Trait("AC", "spec-review.thread")]
    public async Task Resolve_FoldsTheThread_SavesIt_AndSendsNothing()
    {
        Workspace(session: true, Spec());
        var review = Page().Review;
        Comment(review, "Decision-store", "Why a file?");
        await Submit(review);
        _store.Reply(Worktree, "c1", "So drafts survive a restart.");
        Reread(Spec());

        Thread(review, "Decision-store").ResolveCommand.Execute(null);

        Assert.True(Thread(review, "Decision-store").IsResolved);
        Assert.True(Assert.Single(Saved.Comments).Resolved);
        Assert.Single(_conversations.Sent);
        Assert.Equal(0, review.DraftCount);
    }

    [Fact]
    [Trait("AC", "spec-review.thread")]
    public async Task ReplyToAResolvedThread_OpensItAgain_AsADraftFollowUp()
    {
        Workspace(session: true, Spec());
        var review = Page().Review;
        Comment(review, "Decision-store", "Why a file?");
        await Submit(review);
        var thread = Thread(review, "Decision-store");
        thread.ResolveCommand.Execute(null);

        thread = Thread(review, "Decision-store");
        thread.StartReplyCommand.Execute(null);
        thread.ReplyText = "One more thing";
        thread.AddReplyCommand.Execute(null);

        thread = Thread(review, "Decision-store");
        Assert.False(thread.IsResolved);
        Assert.Equal(["c1", "c2"], thread.Comments.Select(c => c.Id));
        Assert.True(thread.Comments[1].IsDraft);
        var followUp = Assert.Single(Saved.Comments, c => c.Id == "c2");
        Assert.Equal("c1", followUp.ReplyTo);
        Assert.False(Assert.Single(Saved.Comments, c => c.Id == "c1").Resolved);
        Assert.Equal(1, review.DraftCount);
    }

    [Fact]
    [Trait("AC", "spec-review.changes")]
    public void BeforeTheFirstSubmit_NothingIsMarked()
    {
        Workspace(session: true, Spec());

        Assert.All(Page().Review.Lines, l => Assert.Equal(ChangeKind.Unchanged, l.Change));
    }

    [Fact]
    [Trait("AC", "spec-review.changes")]
    public async Task AfterTheAgentsEdit_ChangedAddedAndRemovedLinesAreMarked_TheRemovedLineKeepsItsOutdatedThread()
    {
        Workspace(session: true, Spec());
        var review = Page().Review;
        Comment(review, "CaseStep-a.one-2", "Is this step needed?");
        await Submit(review);

        var changedRender = Decision("render-tech", "stay native WPF", "items 4 and 7");
        var caseB = Case("a.two", given: "Another", steps: ["x -> y"]);
        var shorterA = Case("a.one", given: "A workspace", steps: ["add -> draft"]);
        Reread(Spec(decisions: [Store, changedRender], cases: [shorterA, caseB]));

        Assert.Equal(ChangeKind.Unchanged, review.Line("Decision-store").Change);
        var render = review.Line("Decision-render-tech");
        Assert.Equal(ChangeKind.Changed, render.Change);
        Assert.Contains(render.TextDiff, t => t.Op == DiffOp.Inserted && t.Text.Trim() == "native");
        Assert.Equal(ChangeKind.Added, review.Line("CaseGiven-a.two").Change);
        Assert.Equal(ChangeKind.Added, review.Line("CaseStep-a.two-1").Change);
        var removed = review.Line("CaseStep-a.one-2");
        Assert.Equal(ChangeKind.Removed, removed.Change);
        Assert.False(removed.CanComment);
        Assert.True(Assert.Single(removed.Threads).IsOutdated);
        Assert.Equal(4, review.ChangeCount);
    }

    [Fact]
    [Trait("AC", "spec-review.changes")]
    public async Task ChangesOnly_HidesLinesWithoutAChangeOrANewReply_AndCountsThem()
    {
        Workspace(session: true, Spec());
        var review = Page().Review;
        Comment(review, "Decision-store", "Why a file?");
        await Submit(review);
        _store.Reply(Worktree, "c1", "So drafts survive a restart.");
        Reread(Spec(decisions: [Store, Decision("render-tech", "stay native WPF", "items 4 and 7")]));

        review.ChangesOnly = true;

        var shown = review.Lines.Where(l => l.IsShown).Select(l => l.Anchor).ToList();
        Assert.Equal(["Decision-store", "Decision-render-tech"], shown);
        Assert.Equal(review.Lines.Count - 2, review.HiddenCount);

        review.ChangesOnly = false;

        Assert.All(review.Lines, l => Assert.True(l.IsShown));
        Assert.Equal(0, review.HiddenCount);
    }

    [Fact]
    [Trait("AC", "spec-review.changes")]
    public async Task TheNextSubmit_ClearsTheMarks()
    {
        Workspace(session: true, Spec());
        var review = Page().Review;
        Comment(review, "Goal", "first round");
        await Submit(review);
        var changed = Spec(decisions: [Store, Decision("render-tech", "stay native WPF", "items 4 and 7")]);
        Reread(changed);
        Assert.Equal(ChangeKind.Changed, review.Line("Decision-render-tech").Change);

        Comment(review, "Goal", "second round");
        await Submit(review);

        Assert.All(review.Lines, l => Assert.Equal(ChangeKind.Unchanged, l.Change));
        Assert.Equal(0, review.ChangeCount);
        Assert.Equal(2, Saved.Rounds.Count);
        Assert.Equal(SpecLines.From(changed), Saved.Snapshot);
    }
}
