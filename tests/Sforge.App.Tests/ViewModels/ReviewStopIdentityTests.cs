using Sforge.App.Core.Hub;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.StopHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What tells the review stops of one workspace apart in the inbox and the workspace list.</summary>
public sealed class ReviewStopIdentityTests
{
    private readonly StopHarness _s = new();

    public ReviewStopIdentityTests() => _s.Workspace(DetailHarness.Req(), session: false);

    [Fact]
    public void AMockupAndASpecThatBothWait_HaveTheirOwnAutomationIds()
    {
        Show(MockupStop(2), SpecFinal());
        var list = new WorkspacesViewModel(_s.Hub, new FakeWorkspaceSource(), _s.Localizer, _s.Time);

        Assert.Equal(["w1", "w1-2"], Items(Inbox()).Select(i => i.AutomationKey));
        var row = Assert.Single(list.Groups.SelectMany(g => g.Rows));
        Assert.Equal(("WorkspaceReason-w1", "WorkspaceOther-w1"), (row.ReasonAutomationId, row.OtherAutomationId));
        Assert.Equal(("等你審查 mockup v2", "另有 審查規格"), (row.ReasonText, row.OtherText));
    }

    [Fact]
    public void TheItem_StaysWhileItsStopWaits_AndTheNextRoundIsANewOne()
    {
        Show(SpecFinal());
        var inbox = Inbox();
        var first = Assert.Single(Items(inbox));

        Show(SpecFinal());
        Assert.Same(first, Assert.Single(Items(inbox)));

        Show(SpecFinal(round: 2));
        Assert.NotSame(first, Assert.Single(Items(inbox)));
    }

    private static IEnumerable<ReviewStopItemViewModel> Items(InboxViewModel inbox) => inbox.Sections.SelectMany(s => s.Items).OfType<ReviewStopItemViewModel>();

    private void Show(params ReviewStop[] stops) => _s.Hub.Apply(new ReviewStopsRead(Id, stops, [], DetailHarness.Now));

    private InboxViewModel Inbox() =>
        new(_s.Hub, new FakeAgentSessions(), new FakeWorkspaceCloser(), new FakeClipboard(), new FakeNotifications(), new FakeFolderOpener(), _s.Localizer, _s.Time);
}
