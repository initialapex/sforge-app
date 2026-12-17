using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The read-only 規格 tab of the workspace detail (v0.1).</summary>
public sealed class SpecTabTests
{
    private readonly DetailHarness _h = new();

    private WorkspaceDetailViewModel OpenW1(Core.Cli.ReqView req)
    {
        _h.List(Ws("w1", "spec"));
        _h.Read("w1", req, Verify());
        var page = _h.Create();
        page.Open("w1");
        return page;
    }

    private static Core.Cli.ReqView SampleReq() => Req(
        goal: "G",
        open: [Open("a", "Which one?", ["x", "y"], recommend: "y", why: "W"), Open("b", "Then what?", after: "a")],
        decisions: [Decision("d1", "D", "R", "developer")],
        cases: [Case("c1", "auto", "Gv", ["s1", "s2"], "E")]);

    [Fact]
    [Trait("AC", "spec-tab.content")]
    public void Goal_AndReadOnlyDecisionCards_WithTheRecommendationAndLocks()
    {
        var page = OpenW1(SampleReq());

        Assert.Equal("G", page.Goal);
        Assert.Equal(["a", "b"], page.OpenCards.Select(c => c.Name));

        var a = page.OpenCards[0];
        Assert.Equal("Which one?", a.Question);
        Assert.Equal(["x", "y"], a.Options.Select(o => o.Text));
        Assert.Equal([false, true], a.Options.Select(o => o.IsRecommended));
        Assert.Equal("W", a.Why);
        Assert.False(a.IsLocked);
        Assert.Null(a.LockedText);

        var b = page.OpenCards[1];
        Assert.True(b.IsLocked);
        Assert.Equal("等「a」回答後才能決定", b.LockedText);
    }

    [Fact]
    [Trait("AC", "spec-tab.content")]
    public void Decisions_AndAcceptance_WithNumberedSteps()
    {
        var page = OpenW1(SampleReq());

        var d1 = Assert.Single(page.Decisions);
        Assert.Equal(new DecisionItemViewModel("d1", "D", "R", "developer"), d1);

        var c1 = Assert.Single(page.Cases);
        Assert.Equal("c1", c1.Id);
        Assert.Equal("auto", c1.Level);
        Assert.Equal("Gv", c1.Given);
        Assert.Equal(["1. s1", "2. s2"], c1.Steps);
        Assert.Equal("E", c1.Evidence);
    }

    [Fact]
    [Trait("AC", "spec-tab.content")]
    public void NoOpenEntries_NoCards()
    {
        var page = OpenW1(Req(goal: "G", decisions: [Decision("d1")]));

        Assert.Empty(page.OpenCards);
    }

    [Fact]
    [Trait("AC", "spec-tab.content")]
    public void AnsweredAfter_UnlocksTheCard()
    {
        var page = OpenW1(Req(open: [Open("b", after: "a")]));

        Assert.False(Assert.Single(page.OpenCards).IsLocked);
    }
}
