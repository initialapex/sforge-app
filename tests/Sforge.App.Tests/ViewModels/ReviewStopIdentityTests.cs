using Sforge.App.Core.Hub;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.StopHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What tells the review stops of one workspace apart in the workspace list.</summary>
public sealed class ReviewStopIdentityTests
{
    private readonly StopHarness _s = new();

    public ReviewStopIdentityTests() => _s.Workspace(DetailHarness.Req(), session: false);

    [Fact]
    public void AMockupAndASpecThatBothWait_HaveTheirOwnAutomationIds()
    {
        Show(MockupStop(2), SpecFinal());
        var list = new WorkspacesViewModel(_s.Hub, new FakeWorkspaceSource(), _s.Localizer, _s.Time);

        var row = Assert.Single(list.Groups.SelectMany(g => g.Rows));
        Assert.Equal(("WorkspaceReason-w1", "WorkspaceOther-w1"), (row.ReasonAutomationId, row.OtherAutomationId));
        Assert.Equal(("等你審查 mockup v2", "另有 審查規格"), (row.ReasonText, row.OtherText));
    }

    private void Show(params ReviewStop[] stops) => _s.Hub.Apply(new ReviewStopsRead(Id, stops, [], DetailHarness.Now));
}
