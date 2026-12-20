using Sforge.App.Core.Cli;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Fakes.StopHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>Line 2 of the stop row at a spec-mid stop: no spec gate follows its approve (answered-hint case).</summary>
public sealed class StopDetailTests
{
    [Fact]
    [Trait("AC", "spec-review.answered-hint")]
    public async Task AnApprovedMidStop_HasNoDetailLine()
    {
        var s = new StopHarness();
        s.Stops.Write(Worktree, SpecMid());
        s.Workspace(Req("The goal", [Decision("store", "keep it", "drafts survive")], [], []));
        var review = s.Page().Review;
        Assert.StartsWith("看過沒問題就按", review.StopDetailText, StringComparison.Ordinal);

        await review.ApproveCommand.ExecuteAsync(null);

        Assert.True(review.IsApproved);
        Assert.Null(review.StopDetailText);
    }
}
