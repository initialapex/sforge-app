using Sforge.App.Core.Cli;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Fakes.StopHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// A follow-up question of a line comment (line-question, inbox-source; mockup spec-review-v3): an Open entry with
/// <c>comment: c1</c> shows as a decision card in thread c1, is the same answer as its card in 待決定 and the inbox,
/// and becomes a receipt once the agent moved it to Decisions.
/// </summary>
public sealed class LineDecisionTests
{
    private const string Question = "批次燒錄失敗時要不要自動重試？";
    private const string Retry = "自動重試一次，再失敗才列出";
    private const string NoRetry = "不重試，直接列出";

    private static readonly DecisionView FilterBar = Decision("filter-bar", "篩選列在清單上方", "最常用的是找到某一個");

    // The Open entry the agent added under comment c1.
    private static readonly OpenView BulkFlash = new(
        "bulk-flash",
        Question,
        [Retry, NoRetry],
        Retry,
        "多半是接觸不良",
        null,
        null,
        null,
        new Dictionary<string, string> { ["question"] = Question, ["comment"] = "c1" });

    private readonly StopHarness _s = new();

    private static ReqView Spec(params OpenView[] open) => Req("The goal", [FilterBar], [], open);

    // c1 on the filter-bar line went out with round 1, and the agent replied.
    private void CommentC1()
    {
        _s.Reviews.Files[Worktree] = new ReviewFile(
            2,
            [new ReviewComment("c1", "Decision-filter-bar", "篩選列在清單上方", "失敗的要不要自動再燒一次？", CommentState.Sent, null, false, Now.AddMinutes(-20), 1)],
            [new ReviewRound(1, Now.AddMinutes(-20), null)],
            null);
        _s.Reviews.Reply(Worktree, "c1", "兩種都做得到，這要你決定，我加成待決定的 bulk-flash。");
    }

    private static CommentThreadViewModel Thread(SpecReviewViewModel review) => Assert.Single(review.Line("Decision-filter-bar").Threads);

    private static DecisionCardViewModel OpenCard(WorkspaceDetailViewModel page) =>
        Assert.Single(Assert.IsType<DecisionGroupViewModel>(page.OpenGroup).Cards, c => c.Slug == "bulk-flash");

    private static List<string> Scrolls(SpecReviewViewModel review)
    {
        var scrolled = new List<string>();
        review.ScrollRequested += (_, id) => scrolled.Add(id);
        return scrolled;
    }

    // ---------- line-decision.card ----------

    [Fact]
    [Trait("AC", "line-decision.card")]
    public void TheThread_ShowsTheOpenEntrysCard_ToDecide_AndTheOpenCardNamesItsComment()
    {
        CommentC1();
        _s.Workspace(Spec(BulkFlash));

        var page = _s.Page();

        var card = Assert.Single(Thread(page.Review).Decisions);
        Assert.Equal("bulk-flash", card.Slug);
        Assert.Equal("待決定", card.StateText);
        Assert.Equal([Retry, NoRetry], card.Options.Select(o => o.Text));
        Assert.StartsWith("來自留言 c1 · filter-bar", OpenCard(page).SourceText, StringComparison.Ordinal);
        Assert.Equal("1 待決定", page.SpecBadge);
        Assert.Equal("等你決定 1 項", page.Banner!.Text);
    }

    [Fact]
    [Trait("AC", "line-decision.card")]
    public void TheSourceLink_GoesToTheThread_AndTheThreadsLink_GoesToTheOpenCard()
    {
        CommentC1();
        _s.Workspace(Spec(BulkFlash));
        var page = _s.Page();
        var scrolled = Scrolls(page.Review);

        OpenCard(page).OpenSourceCommand.Execute(null);
        Assert.Single(Thread(page.Review).Decisions).OpenLinkCommand.Execute(null);

        Assert.Equal(["Thread-c1", "InboxCard-w1-bulk-flash"], scrolled);
    }

    // ---------- line-decision.sync-send ----------

    [Fact]
    [Trait("AC", "line-decision.sync-send")]
    public void APickInTheThread_IsThePickInOpen_AndADraftAnswer()
    {
        CommentC1();
        _s.Workspace(Spec(BulkFlash));
        var page = _s.Page();

        Assert.Single(Thread(page.Review).Decisions).Options[1].IsSelected = true;

        Assert.True(OpenCard(page).Options[1].IsSelected);
        var card = Assert.Single(Thread(page.Review).Decisions);
        Assert.Equal("已選，待送出", card.StateText);
        Assert.Equal(1, page.Review.AnswerCount);
        Assert.Contains("1 個回答", page.Review.DraftCountText, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "line-decision.sync-send")]
    public async Task SubmittingTheReview_SendsTheAnswerLikeAnOpenAnswer_ThenItIsSent_AndCanStillChange()
    {
        CommentC1();
        _s.Workspace(Spec(BulkFlash));
        var page = _s.Page();
        Assert.Single(Thread(page.Review).Decisions).Options[1].IsSelected = true;

        page.Review.SubmitCommand.Execute(null);
        await page.Review.ConfirmSubmitCommand.ExecuteAsync(null);

        var text = Assert.Single(_s.Conversations.Sent).Text;
        Assert.Contains($"- bulk-flash（{Question}）：{NoRetry}", text, StringComparison.Ordinal);
        var card = Assert.Single(Thread(page.Review).Decisions);
        Assert.Equal("已送出", card.StateText);

        card.Options[0].IsSelected = true;

        Assert.Equal("已選，待送出", Assert.Single(Thread(page.Review).Decisions).StateText);
    }

    // ---------- line-decision.resolve-blocked ----------

    [Fact]
    [Trait("AC", "line-decision.resolve-blocked")]
    public void AnUnansweredCardInTheThread_DisablesResolve_WithTheReason()
    {
        CommentC1();
        _s.Workspace(Spec(BulkFlash));

        var thread = Thread(_s.Page().Review);

        Assert.False(thread.ResolveCommand.CanExecute(null));
        Assert.Equal("還有待決定沒有回答，先回答再解決", thread.ResolveBlockedText);
    }

    // ---------- line-decision.done ----------

    [Fact]
    [Trait("AC", "line-decision.done")]
    public void OnceTheEntryIsADecision_TheThreadShowsTheReceipt_ItsLinkGoesToTheDecision_AndResolveIsEnabled()
    {
        CommentC1();
        var decided = new DecisionView(
            "bulk-flash",
            NoRetry,
            "多半是接觸不良",
            "developer",
            null,
            null,
            new Dictionary<string, string> { ["decision"] = NoRetry, ["comment"] = "c1" });
        _s.Workspace(Req("The goal", [FilterBar, decided], [], []));
        var page = _s.Page();
        var scrolled = Scrolls(page.Review);
        var thread = Thread(page.Review);

        var done = Assert.Single(thread.DoneDecisions);
        Assert.Equal("bulk-flash", done.Name);
        Assert.StartsWith($"✓ 已決定：{NoRetry}", done.Text, StringComparison.Ordinal);
        Assert.Empty(thread.Decisions);

        done.DoneLinkCommand.Execute(null);

        Assert.Equal(["Decision-bulk-flash"], scrolled);
        Assert.True(thread.ResolveCommand.CanExecute(null));
        Assert.Null(thread.ResolveBlockedText);
    }

    // ---------- inbox.line-source ----------

    private InboxViewModel Inbox(FakeSpecThreadOpener threads) =>
        new(_s.Hub, _s.H.Sessions, new FakeWorkspaceCloser(), new FakeClipboard(), _s.H.Notifications, _s.H.Folders, _s.Localizer, _s.Time,
            null, _s.Conversations, null, _s.Reviews, threads);

    private static DecisionCardViewModel InboxCard(InboxViewModel inbox, string slug) =>
        Assert.Single(
            Assert.Single(inbox.Sections.SelectMany(s => s.Items).OfType<DecisionGroupViewModel>(), g => g.WorkspaceId == Id).Cards,
            c => c.Slug == slug);

    [Fact]
    [Trait("AC", "inbox.line-source")]
    public void AnInboxCardFromAComment_NamesTheCommentAndLine_AndOpensTheThread_AnyOtherCardIsUnchanged()
    {
        CommentC1();
        _s.Workspace(Spec(BulkFlash, Open("q", "要不要保留舊設定？", ["保留", "不保留"])));
        var threads = new FakeSpecThreadOpener();
        var inbox = Inbox(threads);

        var card = InboxCard(inbox, "bulk-flash");
        Assert.StartsWith("來自規格留言 c1 · filter-bar", card.SourceText, StringComparison.Ordinal);
        Assert.Null(InboxCard(inbox, "q").SourceText);

        card.OpenSourceCommand.Execute(null);

        Assert.Equal([(Id, "c1")], threads.Opened);
    }

    [Fact]
    [Trait("AC", "inbox.line-source")]
    public void OpenThread_ShowsTheSpecTab_AndScrollsToTheThread()
    {
        CommentC1();
        _s.Workspace(Spec(BulkFlash), phase: "implement");
        var page = _s.Create();
        var scrolled = Scrolls(page.Review);

        page.OpenThread(Id, "c1");

        Assert.Equal(Id, page.WorkspaceId);
        Assert.Equal(DetailTab.Spec, page.SelectedTab);
        Assert.Equal(["Thread-c1"], scrolled);
    }
}
