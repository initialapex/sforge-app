using Sforge.App.Core.Cli;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Fakes.StopHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// After the newest stop is answered nothing waits any more, even when an older one never got an answer
/// (newest-stop-waits), and the stop row stops asking for the approve.
/// </summary>
public sealed class SupersededStopTests
{
    private readonly StopHarness _s = new();

    private static ReqView Spec() =>
        Req("The goal", [Decision("store", "keep it in review.json", "drafts survive a restart")], [Case("a.plain", given: "A workspace", steps: ["add -> draft"])], []);

    [Fact]
    [Trait("AC", "mockup-review.superseded")]
    public async Task AcceptingTheNewestMockup_ClearsTheBannerAndTheBadge_ThoughV2WasNeverAnswered()
    {
        _s.Stops.Write(Worktree, MockupStop(1), MockupStop(2), MockupStop(3));
        _s.Stops.Append(Worktree, new ReviewStopAnswer("mockup-v1", ReviewStopAnswerState.Feedback, 1, null, Now.AddMinutes(-30)));
        _s.Workspace(Req());
        var page = _s.Page();
        var stage = _s.H.Stage(page);
        Assert.Equal(("需要你", "審查 mockup v3", "前往審查"), stage.Says);
        stage.Go();

        await Assert.IsType<MockupViewModel>(page.Sketch.SelectedMockup).AcceptCommand.ExecuteAsync(null);

        Assert.DoesNotContain("審查", stage.Text, StringComparison.Ordinal);
        Assert.Null(page.SketchBadge);
        Assert.Equal(["mockup-v1", "mockup-v3"], _s.Stops.Written(Worktree).Select(a => a.StopId));
    }

    [Fact]
    [Trait("AC", "mockup-review.superseded")]
    public async Task ApprovingRound2_LeavesTheRowGreen_ThoughRound1WasNeverAnswered()
    {
        _s.Stops.Write(Worktree, SpecFinal(round: 1), SpecFinal(round: 2));
        _s.Workspace(Spec());
        var page = _s.Page();
        Assert.Equal(2, page.Review.StopRound);

        await page.Review.ApproveCommand.ExecuteAsync(null);

        Assert.True(page.Review.IsApproved);
        Assert.Equal(2, page.Review.StopRound);
        Assert.Null(page.SpecReviewBadge);
        Assert.DoesNotContain("審查", _s.H.Stage(page).Text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "mockup-review.superseded")]
    public async Task ApprovingTheFinalSpec_AlsoClearsAnUnansweredMidStop_AndShowsTheFinalOne()
    {
        // The final stop is the later one although it comes first in the file.
        _s.Stops.Write(Worktree, SpecFinal(), SpecMid() with { RequestedAt = Now.AddHours(-1) });
        _s.Workspace(Spec());
        var page = _s.Page();
        Assert.Equal("定稿", page.SpecReviewBadge);

        await page.Review.ApproveCommand.ExecuteAsync(null);

        Assert.True(page.Review.IsApproved);
        Assert.Equal("規格 OK，開始", page.Review.ApproveText);
        Assert.Null(page.SpecReviewBadge);
    }

    [Fact]
    [Trait("AC", "spec-review.answered-hint")]
    public async Task AfterTheApprove_TheRowSaysWhatTheAgentDoesNext()
    {
        _s.Stops.Write(Worktree, SpecFinal());
        _s.Workspace(Spec());
        var review = _s.Page().Review;

        await review.ApproveCommand.ExecuteAsync(null);

        Assert.Equal("agent 接著跑 spec gate，然後寫測試（target）。", review.StopDetailText);
    }

    [Fact]
    [Trait("AC", "spec-review.answered-hint")]
    public async Task AfterAReview_TheRowSaysTheAgentStopsAgain()
    {
        _s.Stops.Write(Worktree, SpecFinal());
        _s.Workspace(Spec());
        var review = _s.Page().Review;
        var line = review.Line("Decision-store");
        line.StartCommentCommand.Execute(null);
        line.NewText = "why?";
        line.AddCommentCommand.Execute(null);

        review.SubmitCommand.Execute(null);
        await review.ConfirmSubmitCommand.ExecuteAsync(null);

        Assert.Equal("agent 改完會再停下來，改過的行會標「改」。", review.StopDetailText);
    }
}
