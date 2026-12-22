using Sforge.App.Core.Cli;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Fakes.StopHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// Every comment thread is resolved and nothing new waits (all-resolved-next-step): at a waiting stop the review bar
/// points to the approve; without one the review itself tells the agent to go on.
/// </summary>
public sealed class SpecReviewAllResolvedTests
{
    private const string StoreLine = "Decision-store";
    private const string RenderLine = "Decision-render";
    private const string CanSend = "留言都已解決，可以送出 review 讓 agent 繼續";

    private readonly StopHarness _s = new();

    private static ReqView Spec(params OpenView[] open) =>
        Req(
            "The goal",
            [Decision("store", "keep it in review.json", "drafts survive a restart"), Decision("render", "stay WPF", "no web view")],
            [Case("a.plain", given: "A workspace", steps: ["add -> draft"])],
            open);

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

    private static CommentThreadViewModel Thread(SpecReviewViewModel review, string anchor) => Assert.Single(review.Line(anchor).Threads);

    private static void Resolve(SpecReviewViewModel review, string anchor) => Thread(review, anchor).ResolveCommand.Execute(null);

    private static void Reopen(SpecReviewViewModel review, string anchor) => Thread(review, anchor).ReopenCommand.Execute(null);

    private static bool CanSubmit(SpecReviewViewModel review) => review.SubmitCommand.CanExecute(null);

    // The agent answered the sent comments c1..cN.
    private void AgentReplies(int comments)
    {
        for (var n = 1; n <= comments; n++)
        {
            _s.Reviews.Reply(Worktree, "c" + n, "Done.");
        }

        _s.Reread(Spec());
    }

    // ---------- spec-review.all-resolved-send ----------

    [Theory]
    [Trait("AC", "spec-review.all-resolved-send")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithoutAWaitingStop_TheReviewTellsTheAgentToGoOn_Once(bool reviewedStop)
    {
        if (reviewedStop)
        {
            _s.Stops.Write(Worktree, SpecFinal(round: 1));
        }

        _s.Workspace(Spec());
        var review = _s.Page().Review;
        Comment(review, StoreLine, "Why a file?");
        await Submit(review);
        AgentReplies(1);

        Resolve(review, StoreLine);

        Assert.Single(_s.Conversations.Sent);
        Assert.True(CanSubmit(review));
        Assert.Equal(CanSend, review.StatusText);

        review.SubmitCommand.Execute(null);

        Assert.True(review.IsSubmitPanelOpen);
        Assert.Contains("1 則留言已解決，沒有新留言", review.PanelLines);

        await review.ConfirmSubmitCommand.ExecuteAsync(null);

        Assert.Equal(2, _s.Conversations.Sent.Count);
        var (workspace, text) = _s.Conversations.Sent[1];
        Assert.Equal(Id, workspace);
        Assert.Contains("c1", text, StringComparison.Ordinal);
        Assert.Contains("已解決", text, StringComparison.Ordinal);
        Assert.Contains("沒有新留言", text, StringComparison.Ordinal);
        Assert.Contains("接著做", text, StringComparison.Ordinal);
        Assert.DoesNotContain(ReviewPaths.RepliesRelative, text, StringComparison.Ordinal);
        Assert.False(CanSubmit(review));
        Assert.NotEqual(CanSend, review.StatusText);

        Assert.False(CanSubmit(_s.Page().Review));
    }

    [Fact]
    [Trait("AC", "spec-review.all-resolved-send")]
    public async Task TheOverallComment_GoesWithIt()
    {
        _s.Workspace(Spec());
        var review = _s.Page().Review;
        Comment(review, StoreLine, "Why a file?");
        await Submit(review);
        AgentReplies(1);
        Resolve(review, StoreLine);
        Assert.True(CanSubmit(review));

        review.SubmitCommand.Execute(null);
        review.OverallComment = "Looks good";
        await review.ConfirmSubmitCommand.ExecuteAsync(null);

        Assert.Equal(2, _s.Conversations.Sent.Count);
        Assert.Contains("Looks good", _s.Conversations.Sent[1].Text, StringComparison.Ordinal);
    }

    // ---------- spec-review.all-resolved-approve ----------

    [Theory]
    [Trait("AC", "spec-review.all-resolved-approve")]
    [InlineData(ReviewStopKind.SpecFinal, "留言都已解決，沒問題就按「規格 OK，開始」")]
    [InlineData(ReviewStopKind.SpecMid, "留言都已解決，沒問題就按「這幾項 OK，繼續」")]
    public async Task AtAWaitingStop_TheHintPointsToTheApprove_AndTheApproveSettlesIt(ReviewStopKind kind, string hint)
    {
        ReviewStop Stop(int round) => kind == ReviewStopKind.SpecFinal ? SpecFinal(round) : SpecMid(round);
        _s.Stops.Write(Worktree, Stop(1));
        _s.Workspace(Spec());
        var review = _s.Page().Review;
        Comment(review, StoreLine, "Why a file?");
        await Submit(review);
        _s.Stops.Write(Worktree, Stop(2));
        AgentReplies(1);

        Resolve(review, StoreLine);

        Assert.False(CanSubmit(review));
        Assert.Equal(hint, review.SubmitTip);
        Assert.Equal(hint, review.StatusText);
        Assert.True(review.ApproveCommand.CanExecute(null));

        await review.ApproveCommand.ExecuteAsync(null);

        Assert.True(review.IsApproved);
        Assert.False(CanSubmit(review));
        Assert.NotEqual(hint, review.StatusText);
        Assert.NotEqual(CanSend, review.StatusText);
    }

    [Fact]
    [Trait("AC", "spec-review.all-resolved-approve")]
    public async Task ABlockedApprove_NamesItsReasonInstead()
    {
        _s.Stops.Write(Worktree, SpecFinal(round: 1));
        _s.Workspace(Spec());
        var review = _s.Page().Review;
        Comment(review, StoreLine, "Why a file?");
        await Submit(review);
        _s.Stops.Write(Worktree, SpecFinal(round: 2));
        _s.Reviews.Reply(Worktree, "c1", "Please decide.");
        _s.Reread(Spec(Open("a", "Which one?", ["one", "two"])));

        Resolve(review, StoreLine);

        Assert.False(CanSubmit(review));
        Assert.Equal("留言都已解決，還有 1 項待決定", review.StatusText);
        Assert.Equal("留言都已解決，還有 1 項待決定", review.SubmitTip);
    }

    // ---------- spec-review.all-resolved-limits ----------

    [Fact]
    [Trait("AC", "spec-review.all-resolved-limits")]
    public async Task OnlyWhenEveryThreadIsResolved_AndAgainAfterOneWasReopened()
    {
        _s.Workspace(Spec());
        var review = _s.Page().Review;
        Comment(review, StoreLine, "Why a file?");
        Comment(review, RenderLine, "Why WPF?");
        await Submit(review);
        AgentReplies(2);

        Resolve(review, StoreLine);
        Assert.False(CanSubmit(review));

        Resolve(review, RenderLine);
        Assert.True(CanSubmit(review));

        Reopen(review, RenderLine);
        Assert.False(CanSubmit(review));

        Resolve(review, RenderLine);
        await Submit(review);
        Assert.Equal(2, _s.Conversations.Sent.Count);
        Assert.False(CanSubmit(review));

        Reopen(review, StoreLine);
        Assert.False(CanSubmit(review));

        Resolve(review, StoreLine);
        Assert.True(CanSubmit(review));
    }

    [Fact]
    [Trait("AC", "spec-review.all-resolved-limits")]
    public async Task AFailedSend_ShowsTheError_AndCanBeSentAgain()
    {
        _s.Workspace(Spec());
        var review = _s.Page().Review;
        Comment(review, StoreLine, "Why a file?");
        await Submit(review);
        AgentReplies(1);
        Resolve(review, StoreLine);

        _s.Conversations.Result = false;
        await Submit(review);

        Assert.NotNull(review.ErrorText);
        Assert.True(CanSubmit(review));
    }

    [Fact]
    [Trait("AC", "spec-review.all-resolved-limits")]
    public async Task WithoutASession_OrWithoutAnyComment_NothingChanges()
    {
        _s.Workspace(Spec());
        var review = _s.Page().Review;
        Assert.False(CanSubmit(review));
        Assert.Equal("還沒有留言或回答", review.SubmitTip);
        Comment(review, StoreLine, "Why a file?");
        await Submit(review);
        AgentReplies(1);
        Resolve(review, StoreLine);
        Assert.True(CanSubmit(review));

        var other = new StopHarness();
        other.Reviews.Files[Worktree] = _s.Reviews.Load(Worktree);
        other.Workspace(Spec(), session: false);
        var withoutSession = other.Page().Review;

        Assert.False(CanSubmit(withoutSession));
        Assert.Equal("沒有 agent session，無法送出", withoutSession.SubmitTip);
        Assert.NotEqual(CanSend, withoutSession.StatusText);
    }

    // ---------- spec-review.normal-submit-kept ----------

    [Fact]
    [Trait("AC", "spec-review.normal-submit-kept")]
    public async Task AReviewWithDrafts_DoesNotMentionTheResolvedThreads_SoTheyAreToldLater()
    {
        _s.Workspace(Spec());
        var review = _s.Page().Review;
        Comment(review, StoreLine, "Why a file?");
        await Submit(review);
        AgentReplies(1);
        Resolve(review, StoreLine);
        Comment(review, RenderLine, "Why WPF?");

        await Submit(review);

        var text = _s.Conversations.Sent[1].Text;
        Assert.Contains("[c2]", text, StringComparison.Ordinal);
        Assert.Contains(ReviewPaths.RepliesRelative, text, StringComparison.Ordinal);
        Assert.DoesNotContain("[c1]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("已解決", text, StringComparison.Ordinal);

        AgentReplies(2);
        Resolve(review, RenderLine);
        Assert.True(CanSubmit(review));
        await Submit(review);

        Assert.Equal(3, _s.Conversations.Sent.Count);
        Assert.DoesNotContain(ReviewPaths.RepliesRelative, _s.Conversations.Sent[2].Text, StringComparison.Ordinal);
        Assert.Contains("c1", _s.Conversations.Sent[2].Text, StringComparison.Ordinal);
        Assert.Contains("c2", _s.Conversations.Sent[2].Text, StringComparison.Ordinal);
    }
}
