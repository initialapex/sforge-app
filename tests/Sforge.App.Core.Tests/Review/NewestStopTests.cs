using Sforge.App.Core.Review;

namespace Sforge.App.Core.Tests.Review;

/// <summary>Which stop is the newest when the file order is all that tells two stops apart (newest-stop-waits decision).</summary>
public sealed class NewestStopTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 14, 0, 0, TimeSpan.FromHours(8));

    [Fact]
    [Trait("AC", "mockup-review.superseded")]
    public void SpecStopsOfTheSameTime_TheLaterOneInTheFileWaits()
    {
        var mid = new ReviewStop("spec-mid", ReviewStopKind.SpecMid, null, null, 1, Now);
        var final = new ReviewStop("spec-final", ReviewStopKind.SpecFinal, null, null, 1, Now);

        Assert.Equal([final], ReviewStops.Waiting([mid, final], []));
        Assert.Equal([mid], ReviewStops.Waiting([final, mid], []));
    }

    [Fact]
    [Trait("AC", "mockup-review.superseded")]
    public void MockupStopsOfTheSameVersion_TheLaterOneInTheFileWaits()
    {
        var first = new ReviewStop("mockup-v2", ReviewStopKind.Mockup, 2, "a.html", null, Now);
        var again = new ReviewStop("mockup-v2b", ReviewStopKind.Mockup, 2, "b.html", null, Now);

        Assert.Equal([again], ReviewStops.Waiting([first, again], []));
    }
}
