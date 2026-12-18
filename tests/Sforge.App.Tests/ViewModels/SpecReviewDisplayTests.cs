using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What the 規格 tab's review shows: hidden counts, the tab badge, chip counts and the agent's replies.</summary>
public sealed class SpecReviewDisplayTests
{
    private const string Id = "w1";

    private static readonly Guid S1 = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly DecisionView Store = Decision("store", "keep it in review.json", "drafts survive a restart");
    private static readonly DecisionView Render = Decision("render-tech", "stay WPF", "items 4 and 7");
    private static readonly CaseView CaseA = Case("a.one", given: "A workspace", steps: ["add -> draft", "send -> sent"]);
    private static readonly CaseView CaseB = Case("a.two", given: "Another", steps: ["x -> y"]);

    private readonly DetailHarness _h = new();
    private readonly FakeConversations _conversations = new();
    private readonly FakeReviewStore _store = new();
    private readonly Localizer _localizer = new(AppLocale.TraditionalChinese);

    private static string Worktree => Ws(Id, "spec").Path;

    private SpecReviewViewModel Review()
    {
        var page = new WorkspaceDetailViewModel(
            _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, _localizer, _h.Time, null, null, _conversations, _h.Notifications, null, _store);
        page.Open(Id);
        return page.Review;
    }

    private void Workspace(ReqView req)
    {
        _h.List(Ws(Id, "spec"));
        _h.Read(Id, req, Verify());
        _h.Hub.Apply(new AgentSessionOpened(S1, Id, Id + "-lead", Now));
    }

    private static ReqView Spec(CaseView[]? cases = null, DecisionView[]? decisions = null) =>
        Req("The goal", decisions ?? [Store, Render], cases ?? [CaseA, CaseB], []);

    private void Reread(ReqView req) => _h.Read(Id, req, Verify());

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

    [Fact]
    public async Task ChangesOnly_HidesAnUnchangedGoal_AndCountsHiddenLinesOfAShownCase()
    {
        Workspace(Spec());
        var review = Review();
        Comment(review, "Decision-store", "Why a file?");
        await Submit(review);
        Reread(Spec(cases: [Case("a.one", given: "A workspace", steps: ["add -> draft", "send -> sent now"]), CaseB]));

        review.ChangesOnly = true;

        Assert.False(review.GoalLine!.IsShown);
        Assert.Equal("Goal 沒變更，已隱藏", review.HiddenGoalText);
        // a.two is hidden whole; a.one shows its changed step but hides its Given and step 1.
        Assert.Equal("另有 1 個 case 和 2 行沒變更，已隱藏", review.HiddenAcceptanceText);

        review.ChangesOnly = false;

        Assert.Null(review.HiddenGoalText);
        Assert.Null(review.HiddenAcceptanceText);
    }

    [Fact]
    [Trait("AC", "spec-review.tab-count-name")]
    public void TheTabBadge_SaysDrafts_AndItsNameStartsWithItThenGivesTheCounts()
    {
        Workspace(Spec());
        var review = Review();

        Comment(review, "Goal", "first");
        Comment(review, "Decision-store", "second");

        Assert.Equal("2 草稿", review.TabCountText);
        Assert.Equal("2 草稿：2 則留言", review.TabCountName);
    }

    [Fact]
    [Trait("AC", "spec-review.tab-count-name")]
    public void TheTabBadgeName_WithAnOpenAnswer_AddsTheAnswers()
    {
        Workspace(Req("The goal", [Store, Render], [CaseA, CaseB], [Open("a", "Which one?", ["one", "two"])]));
        var page = new WorkspaceDetailViewModel(
            _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, _localizer, _h.Time, null, null, _conversations, _h.Notifications, null, _store);
        page.Open(Id);
        var review = page.Review;

        Comment(review, "Goal", "first");
        Comment(review, "Decision-store", "second");
        Assert.IsType<DecisionGroupViewModel>(page.OpenGroup).Cards.Single(c => c.Slug == "a").Options[1].IsSelected = true;

        Assert.Equal("3 草稿", review.TabCountText);
        Assert.Equal("3 草稿：2 則留言 · 1 個回答", review.TabCountName);
    }

    [Fact]
    [Trait("AC", "spec-review.tab-count-name")]
    public void TheTabBadgeName_InEnglish_StartsWithTheBadgeText()
    {
        Workspace(Spec());
        var page = new WorkspaceDetailViewModel(
            _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(AppLocale.English), _h.Time, null, null, _conversations,
            _h.Notifications, null, _store);
        page.Open(Id);
        var review = page.Review;

        Comment(review, "Goal", "first");

        Assert.Equal("1 draft", review.TabCountText);
        Assert.Equal("1 draft: 1 comment", review.TabCountName);
    }

    private static string Lines(int count) =>
        string.Join("\n", Enumerable.Range(1, count).Select(i => $"Reply line {i}."));

    private async Task<SpecReviewViewModel> WithReplies(params string[] replies)
    {
        Workspace(Spec());
        var review = Review();
        Comment(review, "Decision-store", "Why a file?");
        await Submit(review);
        foreach (var reply in replies)
        {
            _store.Reply(Worktree, "c1", reply);
        }

        Reread(Spec());
        return review;
    }

    private static IReadOnlyList<ReplyViewModel> ReplyBlocks(SpecReviewViewModel review) =>
        Assert.Single(Assert.Single(review.Line("Decision-store").Threads).Comments).ReplyItems;

    [Fact]
    [Trait("AC", "spec-review.reply-fold")]
    public async Task ALongReply_ShowsItsFirstFourLines_AndAToggleWithTheLineCount()
    {
        var review = await WithReplies(Lines(30), Lines(6));

        var replies = ReplyBlocks(review);
        Assert.True(replies[0].CanFold);
        Assert.Equal(Lines(4), replies[0].ShownText);
        Assert.Equal("展開（共 30 行）", replies[0].ToggleText);
        Assert.Equal("ThreadReplyToggle-c1", replies[0].ToggleAutomationId);
        Assert.False(replies[1].CanFold);
        Assert.Equal(Lines(6), replies[1].ShownText);
        Assert.Null(replies[1].ToggleText);
        Assert.Equal("ThreadReplyToggle-c1-2", replies[1].ToggleAutomationId);
    }

    [Fact]
    [Trait("AC", "spec-review.reply-fold")]
    public async Task TheToggle_ExpandsTheWholeReply_AndFoldsItAgain()
    {
        var review = await WithReplies(Lines(30));
        var reply = Assert.Single(ReplyBlocks(review));

        reply.ToggleCommand.Execute(null);

        Assert.Equal(Lines(30), reply.ShownText);
        Assert.Equal("收合", reply.ToggleText);

        reply.ToggleCommand.Execute(null);

        Assert.Equal(Lines(4), reply.ShownText);
        Assert.Equal("展開（共 30 行）", reply.ToggleText);
    }

    [Fact]
    [Trait("AC", "spec-review.reply-fold")]
    public async Task AReplyOfSevenLines_Folds_AndTrailingLineBreaksDoNotCount()
    {
        var review = await WithReplies(Lines(7), Lines(6) + "\n\n");

        var replies = ReplyBlocks(review);
        Assert.True(replies[0].CanFold);
        Assert.Equal("展開（共 7 行）", replies[0].ToggleText);
        Assert.False(replies[1].CanFold);
    }

    [Fact]
    public async Task TheDecisionsChip_CountsUnresolvedThreadsOnly()
    {
        Workspace(Spec());
        var review = Review();
        Comment(review, "Decision-store", "Why a file?");
        Comment(review, "Decision-render-tech", "Why WPF?");
        await Submit(review);

        Assert.Single(review.Line("Decision-store").Threads).ResolveCommand.Execute(null);

        Assert.Equal(1, review.Sections.Single(s => s.Key == "Decisions").Comments);
    }

    [Fact]
    public async Task TwoReplies_AreTwoBlocks_EachWithItsOwnId()
    {
        Workspace(Spec());
        var review = Review();
        Comment(review, "Decision-store", "Why a file?");
        await Submit(review);

        _store.Reply(Worktree, "c1", "So drafts survive a restart.");
        _store.Reply(Worktree, "c1", "And the agent can read it.");
        Reread(Spec());

        var comment = Assert.Single(Assert.Single(review.Line("Decision-store").Threads).Comments);
        Assert.Equal(
            [("So drafts survive a restart.", "ThreadReplyText-c1"), ("And the agent can read it.", "ThreadReplyText-c1-2")],
            comment.ReplyItems.Select(r => (r.Text, r.AutomationId)));
    }
}
