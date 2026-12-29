using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Fakes.StopHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// The spec review stop of the 規格 tab (spec-review-stop, spec-review-signal, approve-scope, approve-vs-gate,
/// decision-review-field; mockup spec-review-v3): the stop row, the low-confidence marks, and the approve.
/// </summary>
public sealed class SpecReviewStopTests
{
    private static readonly DecisionView Store = Decision("store", "keep it in review.json", "drafts survive a restart");
    private static readonly DecisionView Render = NeededDecision("render-tech", "stay WPF", "改到公開介面");
    private static readonly CaseView Plain = Case("a.plain", given: "A workspace", steps: ["add -> draft"]);
    private static readonly CaseView Needed = NeededCase("a.needed");

    private readonly StopHarness _s = new();

    private FakeReviewStopStore Stops => _s.Stops;

    // The req of the cases: one plain Decision, one low-confidence Decision, one plain case, one low-confidence case.
    private static ReqView Spec(OpenView[]? open = null, DecisionView[]? decisions = null, CaseView[]? cases = null) =>
        Req("The goal", decisions ?? [Store, Render], cases ?? [Plain, Needed], open ?? []);

    private static void Comment(SpecReviewViewModel review, string anchor, string text)
    {
        var line = review.Line(anchor);
        line.StartCommentCommand.Execute(null);
        line.NewText = text;
        line.AddCommentCommand.Execute(null);
    }

    private static async Task Submit(SpecReviewViewModel review)
    {
        review.SubmitCommand.Execute(null);
        await review.ConfirmSubmitCommand.ExecuteAsync(null);
    }

    private static List<string> Scrolls(SpecReviewViewModel review)
    {
        var scrolled = new List<string>();
        review.ScrollRequested += (_, id) => scrolled.Add(id);
        return scrolled;
    }

    // ---------- spec-review.final-stop ----------

    [Fact]
    [Trait("AC", "spec-review.final-stop")]
    [Trait("AC", "stage.says-what-waits")]
    public void AWaitingSpecFinalStop_IsTheBanner_AndTheSpecBadge()
    {
        Stops.Write(Worktree, SpecFinal(round: 1));
        _s.Workspace(Spec(decisions: [Store], cases: [Plain, Needed]));

        var page = _s.Page();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Waiting, banner.State);
        Assert.Equal(("需要你", "審查規格，準備定稿", "前往審查"), _s.H.Stage(page).Says);
        Assert.Equal("定稿", page.SpecReviewBadge);
    }

    [Fact]
    [Trait("AC", "spec-review.final-stop")]
    [Trait("AC", "stage.go-targets")]
    public void GoToSpec_ShowsTheStopRow_AndScrollsToTheFirstItemToCheck()
    {
        Stops.Write(Worktree, SpecFinal(round: 1));
        _s.Workspace(Spec(decisions: [Store], cases: [Plain, Needed]));
        var page = _s.Page();
        page.SelectTabCommand.Execute(DetailTab.Summary);
        var scrolled = Scrolls(page.Review);

        _s.H.Stage(page).Go();

        Assert.Equal(DetailTab.Spec, page.SelectedTab);
        var marked = Assert.Single(page.Review.Lines, l => l.IsLowConfidence);
        Assert.Equal("a.needed", marked.CaseId);
        Assert.Equal([marked.Anchor], scrolled);
        Assert.True(page.Review.ShowsStop);
        Assert.Equal("規格 OK，開始", page.Review.ApproveText);
    }

    [Fact]
    [Trait("AC", "spec-review.final-stop")]
    public void WhenTheStopIsGone_TheStopRowIsGone()
    {
        Stops.Write(Worktree, SpecFinal(round: 1));
        _s.Workspace(Spec());
        var page = _s.Page();
        Assert.True(page.Review.ShowsStop);

        Stops.Write(Worktree);
        _s.Reread(Spec());

        Assert.False(page.Review.ShowsStop);
        Assert.Null(page.SpecReviewBadge);
    }

    // ---------- spec-review.low-confidence ----------

    [Fact]
    [Trait("AC", "spec-review.low-confidence")]
    public void ADecisionAndACaseWithReviewNeeded_AreMarked_TheDecisionWithItsWhy()
    {
        _s.Workspace(Spec());

        var review = _s.Page().Review;

        var marked = review.Lines.Where(l => l.IsLowConfidence).ToList();
        Assert.Equal(2, marked.Count);
        Assert.All(marked, l => Assert.Equal("要確認", l.LowConfidenceText));
        var decision = Assert.Single(marked, l => l.Anchor == "Decision-render-tech");
        Assert.Equal("為什麼：改到公開介面", decision.LowConfidenceWhy);
        Assert.Single(marked, l => l.CaseId == "a.needed");
        Assert.DoesNotContain(review.Lines, l => l.IsLowConfidence && (l.Anchor == "Decision-store" || l.CaseId == "a.plain"));
    }

    [Fact]
    [Trait("AC", "spec-review.low-confidence")]
    public void Next_CountsTwo_AndGoesToBothItemsInTurn()
    {
        _s.Workspace(Spec());
        var review = _s.Page().Review;
        var scrolled = Scrolls(review);

        Assert.Equal(2, review.LowConfidenceCount);
        review.NextLowConfidenceCommand.Execute(null);
        review.NextLowConfidenceCommand.Execute(null);

        var caseLine = Assert.Single(review.Lines, l => l.IsLowConfidence && l.CaseId == "a.needed");
        Assert.Equal(["Decision-render-tech", caseLine.Anchor], scrolled);
    }

    [Fact]
    [Trait("AC", "spec-review.low-confidence")]
    public void OnlyToCheck_ShowsOnlyTheTwoItems()
    {
        _s.Workspace(Spec());
        var review = _s.Page().Review;

        review.LowConfidenceOnly = true;

        var shown = review.Lines.Where(l => l.IsShown).ToList();
        Assert.Contains(shown, l => l.Anchor == "Decision-render-tech");
        Assert.Contains(shown, l => l.CaseId == "a.needed");
        Assert.All(shown, l => Assert.True(l.Anchor == "Decision-render-tech" || l.CaseId == "a.needed", l.Anchor));
    }

    // ---------- spec-review.approve-blocked ----------

    [Fact]
    [Trait("AC", "spec-review.approve-blocked")]
    public void ADraftComment_BlocksTheApprove_AndMakesSubmitThePrimaryButton()
    {
        Stops.Write(Worktree, SpecFinal());
        _s.Workspace(Spec(decisions: [Store], cases: [Plain]));
        var review = _s.Page().Review;

        Comment(review, "Decision-store", "為什麼不用記憶體？");

        Assert.True(review.ShowsStop);
        Assert.False(review.ApproveCommand.CanExecute(null));
        Assert.Equal("有 1 則草稿，先送出 review", review.ApproveBlockedText);
        Assert.True(review.IsSubmitPrimary);
    }

    [Fact]
    [Trait("AC", "spec-review.approve-blocked")]
    public void AnUnansweredOpenEntry_BlocksTheApprove_WithALinkToItsCard()
    {
        Stops.Write(Worktree, SpecFinal());
        _s.Workspace(Spec(open: [Open("a", "Which one?", ["one", "two"])], decisions: [Store], cases: [Plain]));
        var review = _s.Page().Review;
        var scrolled = Scrolls(review);

        Assert.False(review.ApproveCommand.CanExecute(null));
        Assert.StartsWith("還有 1 項待決定", review.ApproveBlockedText, StringComparison.Ordinal);
        Assert.True(review.IsApproveBlockedLink);

        review.GoToBlockingCommand.Execute(null);

        Assert.Equal(["InboxCard-w1-a"], scrolled);
    }

    [Fact]
    [Trait("AC", "spec-review.approve-blocked")]
    public void SentAnswersNotYetInDecisions_BlockTheApprove_UntilTheAgentWritesThem()
    {
        Stops.Write(Worktree, SpecFinal());
        _s.Workspace(Spec(open: [Open("a", "Which one?", ["one", "two"])], decisions: [Store], cases: [Plain]));
        var page = _s.Page();
        Assert.IsType<DecisionGroupViewModel>(page.OpenGroup).Cards.Single(c => c.Slug == "a").Options[0].IsSelected = true;
        _s.Hub.Apply(new DraftSent(Id, new Dictionary<string, CardAnswer> { ["a"] = new(0, null) }, Now));

        Assert.False(page.Review.ApproveCommand.CanExecute(null));
        Assert.Equal("等 agent 把回答寫進 Decisions", page.Review.ApproveBlockedText);
    }

    [Fact]
    [Trait("AC", "spec-review.approve-blocked")]
    public void WithoutASession_ApproveAndSubmitAreDisabled()
    {
        Stops.Write(Worktree, SpecFinal());
        _s.Workspace(Spec(decisions: [Store], cases: [Plain]), session: false);
        var review = _s.Page().Review;
        Comment(review, "Decision-store", "a note");

        Assert.True(review.ShowsStop);
        Assert.False(review.ApproveCommand.CanExecute(null));
        Assert.False(review.SubmitCommand.CanExecute(null));
    }

    // ---------- spec-review.approve ----------

    [Fact]
    [Trait("AC", "spec-review.approve")]
    public async Task Approve_RecordsApproved_AndSendsSpecOkStart()
    {
        Stops.Write(Worktree, SpecFinal());
        _s.Workspace(Spec(decisions: [Store], cases: [Plain]));
        var review = _s.Page().Review;
        Assert.True(review.ApproveCommand.CanExecute(null));

        await review.ApproveCommand.ExecuteAsync(null);

        var answer = Assert.Single(Stops.Written(Worktree));
        Assert.Equal(("spec-final", ReviewStopAnswerState.Approved, Now), (answer.StopId, answer.State, answer.At));
        var (workspace, text) = Assert.Single(_s.Conversations.Sent);
        Assert.Equal(Id, workspace);
        Assert.Equal("規格 OK，開始", text);
    }

    [Fact]
    [Trait("AC", "spec-review.approve")]
    public async Task AfterApprove_TheStateIsGreen_AndTheBannerDropsTheStop()
    {
        Stops.Write(Worktree, SpecFinal());
        _s.Workspace(Spec(decisions: [Store], cases: [Plain]));
        var page = _s.Page();

        await page.Review.ApproveCommand.ExecuteAsync(null);

        Assert.True(page.Review.IsApproved);
        Assert.StartsWith("你已核可規格", page.Review.ApproveStateText, StringComparison.Ordinal);
        Assert.DoesNotContain("審查", _s.H.Stage(page).Text, StringComparison.Ordinal);
        Assert.Null(page.SpecReviewBadge);
    }

    // ---------- spec-review.mid-stop ----------

    [Fact]
    [Trait("AC", "spec-review.mid-stop")]
    [Trait("AC", "stage.says-what-waits")]
    public void AMidStop_AsksForTheTwoItems_AndTheSpecTabShowsOnlyThem()
    {
        Stops.Write(Worktree, SpecMid());
        _s.Workspace(Spec(open: [Open("a", "Which one?", ["one", "two"])]));

        var page = _s.Page();

        Assert.Equal(("需要你", "確認 2 個低信心項目", "前往審查"), _s.H.Stage(page).Says);
        Assert.Equal("確認 2", page.SpecReviewBadge);
        Assert.True(page.Review.LowConfidenceOnly);
    }

    [Fact]
    [Trait("AC", "spec-review.mid-stop")]
    public async Task AtAMidStop_AnUnansweredOpenDoesNotBlock_ApproveSendsTheItemNames()
    {
        Stops.Write(Worktree, SpecMid());
        _s.Workspace(Spec(open: [Open("a", "Which one?", ["one", "two"])]));
        var review = _s.Page().Review;

        Assert.Equal("這幾項 OK，繼續", review.ApproveText);
        Assert.True(review.ApproveCommand.CanExecute(null));

        await review.ApproveCommand.ExecuteAsync(null);

        var answer = Assert.Single(Stops.Written(Worktree));
        Assert.Equal(("spec-mid", ReviewStopAnswerState.Approved), (answer.StopId, answer.State));
        var text = Assert.Single(_s.Conversations.Sent).Text;
        Assert.StartsWith("這幾項 OK，繼續（", text, StringComparison.Ordinal);
        Assert.EndsWith("）", text, StringComparison.Ordinal);
        Assert.Contains("render-tech", text, StringComparison.Ordinal);
        Assert.Contains("a.needed", text, StringComparison.Ordinal);
    }

    // ---------- spec-review.submit-round ----------

    [Fact]
    [Trait("AC", "spec-review.submit-round")]
    public async Task SubmittingAReview_RecordsReviewedForTheRound_AndGraysTheStop()
    {
        Stops.Write(Worktree, SpecFinal(round: 1));
        _s.Workspace(Spec(decisions: [Store], cases: [Plain]));
        var review = _s.Page().Review;
        Comment(review, "Decision-store", "為什麼不用記憶體？");

        await Submit(review);

        var answer = Assert.Single(Stops.Written(Worktree));
        Assert.Equal(("spec-final", ReviewStopAnswerState.Reviewed, (int?)1), (answer.StopId, answer.State, answer.Round));
        Assert.True(review.ShowsStop);
        Assert.True(review.IsReviewed);
        Assert.Equal("已送出 review（第 1 輪）· 等 agent 回覆", review.ApproveStateText);
    }

    [Fact]
    [Trait("AC", "spec-review.submit-round")]
    public async Task TheLeadsNextRound_ShowsTheStopAgain()
    {
        Stops.Write(Worktree, SpecFinal(round: 1));
        _s.Workspace(Spec(decisions: [Store], cases: [Plain]));
        var review = _s.Page().Review;
        Comment(review, "Decision-store", "為什麼不用記憶體？");
        await Submit(review);
        Assert.True(review.IsReviewed);

        Stops.Write(Worktree, SpecFinal(round: 2));
        _s.Reread(Spec(decisions: [Store], cases: [Plain]));

        Assert.True(review.ShowsStop);
        Assert.False(review.IsReviewed);
        Assert.Equal(2, review.StopRound);
        Assert.Contains("第 2 輪", review.StopPromptText, StringComparison.Ordinal);
        Assert.True(review.ApproveCommand.CanExecute(null));
    }
}
