using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Fakes.StopHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// The lead's note of a mockup version (mockup-summary; mockup sketch-tab-v2): 看說明 on the review bar opens the
/// summary of review-stop.json; a version without one has no 看說明.
/// </summary>
public sealed class MockupSummaryTests
{
    private const string Summary = "篩選列移到清單上方";

    private readonly StopHarness _s = new();

    private WorkspaceDetailViewModel PageWithTwoVersions()
    {
        _s.Stops.Write(Worktree, MockupStop(1, ".sforge/scratch/x-v1.html"), MockupStop(2, ".sforge/scratch/x-v2.html") with { Summary = Summary });
        _s.Workspace(Req());
        var page = _s.Page();
        page.SelectTabCommand.Execute(DetailTab.Sketch);
        return page;
    }

    private static MockupViewModel Select(WorkspaceDetailViewModel page, int version)
    {
        var mockup = Assert.Single(page.Sketch.Mockups, m => m.Version == version);
        page.Sketch.SelectMockupCommand.Execute(mockup);
        return mockup;
    }

    [Fact]
    [Trait("AC", "mockup-review.summary")]
    public void AVersionWithASummary_OffersIt_Closed()
    {
        var page = PageWithTwoVersions();

        var v2 = Select(page, 2);

        Assert.True(v2.HasSummary);
        Assert.Equal(Summary, v2.Summary);
        Assert.False(v2.IsSummaryOpen);
        Assert.Equal("看說明 ›", v2.SummaryToggleText);
    }

    [Fact]
    [Trait("AC", "mockup-review.summary")]
    public void TheToggle_OpensTheSummary_AndClosesItAgain()
    {
        var page = PageWithTwoVersions();
        var v2 = Select(page, 2);

        v2.ToggleSummaryCommand.Execute(null);

        Assert.True(v2.IsSummaryOpen);
        Assert.Equal("收起說明", v2.SummaryToggleText);

        v2.ToggleSummaryCommand.Execute(null);

        Assert.False(v2.IsSummaryOpen);
        Assert.Equal("看說明 ›", v2.SummaryToggleText);
    }

    [Fact]
    [Trait("AC", "mockup-review.summary")]
    public void AVersionWithoutASummary_HasNoToggle()
    {
        var page = PageWithTwoVersions();

        var v1 = Select(page, 1);

        Assert.False(v1.HasSummary);
        Assert.Null(v1.Summary);
    }
}
