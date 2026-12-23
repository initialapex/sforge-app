using Sforge.App.Core.Hub;
using Sforge.App.Core.Review;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>A review stop that waits is an inbox item (stop-in-inbox, inbox-section decisions).</summary>
public sealed class InboxReviewStopTests
{
    // The workspace's terminal agent waits too.
    private static readonly WorkspaceInfo Waiting = Ws("w1", "spec", AgentActivity.Waiting, Now.AddMinutes(-1));
    private static readonly ReviewStop Final = new("spec-final", ReviewStopKind.SpecFinal, null, null, 1, Now.AddMinutes(-2));
    private static readonly ReviewStop Mockup = new("mockup-v2", ReviewStopKind.Mockup, 2, ".sforge/scratch/x-v2.html", null, Now.AddMinutes(-3));

    private static Inbox Build(ReviewStop[] stops, params ReviewStopAnswer[] answers) =>
        InboxBuilder.Build(new HubState(Repo, [Waiting], true, false, Now, null)
        {
            Details = new Dictionary<string, WorkspaceDetail> { ["w1"] = Detail("w1") with { Stops = stops, StopAnswers = answers } },
        });

    [Fact]
    [Trait("AC", "inbox.review-stop")]
    public void AWaitingStop_IsOneItemOfStops_InsteadOfTheTerminalWait()
    {
        var inbox = Build([Final]);

        var section = Assert.Single(inbox.Sections);
        Assert.Equal((InboxSectionKey.Stops, 1), (section.Key, section.Count));
        var item = Assert.IsType<ReviewStopItem>(Assert.Single(section.Items));
        Assert.Equal(("w1", Final), (item.WorkspaceId, item.Stop));
        Assert.Equal(1, inbox.Count);
    }

    [Fact]
    [Trait("AC", "inbox.review-stop")]
    public void EachWaitingStop_IsAnItem_AndAnAnsweredOneIsNot()
    {
        Assert.Equal(2, Build([Mockup, Final]).Count);

        var left = Build([Mockup, Final], new ReviewStopAnswer("mockup-v2", ReviewStopAnswerState.Accepted, null, null, Now));
        Assert.Equal([Final], left.Sections.SelectMany(s => s.Items).OfType<ReviewStopItem>().Select(i => i.Stop));

        // Nothing but the terminal's own wait is left.
        var none = Build([Final], new ReviewStopAnswer("spec-final", ReviewStopAnswerState.Approved, null, 1, Now));
        Assert.IsType<TerminalWaitItem>(Assert.Single(none.Sections.SelectMany(s => s.Items)));
    }
}
