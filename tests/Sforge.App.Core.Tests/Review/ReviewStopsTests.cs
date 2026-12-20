using Sforge.App.Core.Review;

namespace Sforge.App.Core.Tests.Review;

/// <summary>
/// Which review stops wait (review-files decision): a stop waits while review-stop.json has it and the answers have no
/// answer for it; a spec stop waits while no answer names its id with its round.
/// </summary>
public sealed class ReviewStopsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 20, 0, 0, TimeSpan.FromHours(8));

    private static readonly ReviewStop MockupV1 = new("mockup-v1", ReviewStopKind.Mockup, 1, ".sforge/scratch/x-v1.html", null, Now.AddHours(-1));
    private static readonly ReviewStop MockupV2 = new("mockup-v2", ReviewStopKind.Mockup, 2, ".sforge/scratch/x-v2.html", null, Now.AddMinutes(-5));

    private static ReviewStop SpecFinal(int round) => new("spec-final", ReviewStopKind.SpecFinal, null, null, round, Now.AddMinutes(-1));

    [Fact]
    [Trait("AC", "mockup-review.waiting")]
    public void AStopWithoutAnAnswer_Waits_AnAnsweredOneDoesNot()
    {
        var answers = new[] { new ReviewStopAnswer("mockup-v1", ReviewStopAnswerState.Feedback, 1, null, Now.AddMinutes(-30)) };

        var waiting = ReviewStops.Waiting([MockupV1, MockupV2], answers);

        Assert.Equal(["mockup-v2"], waiting.Select(s => s.Id));
    }

    [Fact]
    [Trait("AC", "mockup-review.waiting")]
    public void AnAnswer_IsTheNewestForItsStop()
    {
        var answers = new[]
        {
            new ReviewStopAnswer("mockup-v1", ReviewStopAnswerState.Feedback, 1, null, Now.AddMinutes(-30)),
            new ReviewStopAnswer("mockup-v1", ReviewStopAnswerState.Accepted, null, null, Now.AddMinutes(-10)),
        };

        Assert.Equal(ReviewStopAnswerState.Accepted, ReviewStops.AnswerOf(MockupV1, answers)?.State);
        Assert.Null(ReviewStops.AnswerOf(MockupV2, answers));
    }

    [Fact]
    [Trait("AC", "spec-review.submit-round")]
    public void ASpecStopReviewedInRound1_WaitsAgainInRound2()
    {
        var answers = new[] { new ReviewStopAnswer("spec-final", ReviewStopAnswerState.Reviewed, null, 1, Now.AddMinutes(-20)) };

        Assert.Empty(ReviewStops.Waiting([SpecFinal(1)], answers));
        Assert.Equal([2], ReviewStops.Waiting([SpecFinal(2)], answers).Select(s => s.Round));
        Assert.Null(ReviewStops.AnswerOf(SpecFinal(2), answers));
    }
}
