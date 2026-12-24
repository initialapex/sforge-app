using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Fakes.StopHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>An approve or an accept that did not reach the agent says so beside its button (send-error-places).</summary>
public sealed class SendErrorStaysTests
{
    private readonly StopHarness _s = new();

    [Fact]
    [Trait("AC", "send-error.stays")]
    public async Task AnApproveThatWasNotSent_StaysBesideTheButton_UntilItWorks()
    {
        _s.Stops.Write(Worktree, SpecFinal());
        _s.Workspace(Req());
        var review = _s.Page().Review;
        _s.Conversations.Result = false;

        await review.ApproveCommand.ExecuteAsync(null);

        Assert.Equal("核可沒送出：agent 沒有收到訊息。規格還沒核可，可以再按一次「規格 OK，開始」。", review.ApproveErrorText);
        Assert.Empty(_s.Stops.Written(Worktree));
        Assert.Empty(_s.H.Notifications.Shown);

        _s.Conversations.Result = true;
        await review.ApproveCommand.ExecuteAsync(null);

        Assert.Null(review.ApproveErrorText);
        Assert.Equal(ReviewStopAnswerState.Approved, Assert.Single(_s.Stops.Written(Worktree)).State);
    }

    [Fact]
    [Trait("AC", "send-error.stays")]
    public async Task AnAcceptThatWasNotSent_StaysBesideTheButton_UntilItWorks()
    {
        _s.Stops.Write(Worktree, MockupStop(2));
        _s.Workspace(Req());
        var mockup = Assert.Single(_s.Page().Sketch.Mockups);
        _s.Conversations.Result = false;

        await mockup.AcceptCommand.ExecuteAsync(null);

        Assert.Equal("接受沒送出：agent 沒有收到訊息。mockup v2 還沒接受，可以再按一次「接受 v2」。", mockup.AcceptErrorText);
        Assert.Empty(_s.Stops.Written(Worktree));
        Assert.Empty(_s.H.Notifications.Shown);

        _s.Conversations.Result = true;
        await mockup.AcceptCommand.ExecuteAsync(null);

        Assert.Null(mockup.AcceptErrorText);
        Assert.Equal(ReviewStopAnswerState.Accepted, Assert.Single(_s.Stops.Written(Worktree)).State);
    }

    [Fact]
    [Trait("AC", "send-error.stays")]
    public async Task AfterTheDeveloperWentToAnotherWorkspace_TheSnackbarSaysIt()
    {
        _s.Stops.Write(Worktree, SpecFinal());
        _s.Workspace(Req());
        _s.H.List(Ws(StopHarness.Id, "spec"), Ws("w2"));
        _s.H.Read("w2", Req(), Verify());
        var page = _s.Page();
        _s.Conversations.SendGate = new TaskCompletionSource<bool>();

        var approving = page.Review.ApproveCommand.ExecuteAsync(null);
        page.Open("w2");
        _s.Conversations.SendGate.SetResult(false);
        await approving;

        Assert.Null(page.Review.ApproveErrorText);
        Assert.StartsWith("核可沒送出：", Assert.Single(_s.H.Notifications.Shown), StringComparison.Ordinal);
    }
}
