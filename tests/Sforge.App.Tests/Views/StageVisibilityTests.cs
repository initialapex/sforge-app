using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>When the stage is there, and how high (stage-from-start, dense-tabs decisions).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageVisibilityTests
{
    private const string Saying = "I read the code first.";

    private static bool HasBubble(AppBench b) => b.Text("agent-lead").Contains(Saying, StringComparison.Ordinal);

    [Fact]
    [Trait("AC", "stage.appears")]
    public void TheLeadAlone_HasTheStage_AndItStays() => Run((b, s) =>
    {
        Assert.True(b.Shows("status-stage"));
        Assert.Equal(["agent-lead"], b.Ids("agent-"));
        Assert.Equal("收起小人", b.Text("status-figures"));
        Assert.False(b.Shows("status-agents"));

        s.Start("a", "implementer", "one");
        Assert.True(b.Shows("agent-a"));

        s.End("a");
        Assert.True(b.Shows("status-stage"));
        Assert.True(b.Shows("agent-lead"));
        Assert.False(b.Shows("agent-a"));
    });

    [Theory]
    [Trait("AC", "stage.appears")]
    [InlineData("spec")]
    [InlineData("target")]
    [InlineData("implement")]
    [InlineData("verify")]
    public void EveryPhase_HasTheStage(string phase) => Run(
        (b, _) =>
        {
            Assert.True(b.Shows("status-stage"));
            Assert.True(b.Shows("agent-lead"));
        },
        new BenchWork(Id, phase));

    [Fact]
    [Trait("AC", "stage.appears")]
    public void WithNobodyToShow_ThereIsNoStage() => Run((b, _) =>
    {
        b.Put(AppBench.A, new BenchWork(Id), new BenchWork("w2"));
        Assert.True(b.Shows("status-stage"));

        b.Click("WorkspaceOpen-w2");
        Assert.True(b.Shows("status-text"));
        Assert.False(b.Shows("status-stage"));
        Assert.False(b.Shows("status-figures"));
    });

    [Fact]
    [Trait("AC", "stage.dense-tabs")]
    public void SpecAndSketch_HaveTheLowStage_WithoutBubbles() => Run(
        (b, s) =>
        {
            s.Say(null, Saying);
            b.Resize(1280, 1000);
            var full = b.Place("status-stage").Height;
            Assert.True(HasBubble(b));

            foreach (var (tab, isLow) in ((string, bool)[])[("Spec", true), ("Checks", false), ("Sketch", true), ("Summary", false)])
            {
                b.Click("DetailTab-" + tab);

                Assert.Equal((tab, isLow), (tab, b.Place("status-stage").Height < full));
                Assert.Equal((tab, isLow), (tab, !HasBubble(b)));
                Assert.True(b.Shows("agent-lead"));
                Assert.True(b.Shows("status-phase"));
            }

            b.Click("DetailTab-Spec");
            b.Click("DetailShowChat");
            Assert.Equal(full, b.Place("status-stage").Height, 1.0);
            Assert.True(HasBubble(b));
        },
        new BenchWork(Id));

    [Fact]
    [Trait("AC", "stage.dense-tabs")]
    public void AnEnlargedSketch_HasNoStage() => Run((b, _) =>
    {
        b.Click("DetailTab-Sketch");
        Assert.True(b.Shows("status-stage"));

        b.Click("SketchFocusToggle");
        Assert.False(b.Shows("status-stage"));
        Assert.False(b.Shows("status-text"));
    });

    [Fact]
    [Trait("AC", "stage.dense-tabs")]
    public void Folded_NoTabHasIt() => Run((b, _) =>
    {
        b.Click("status-figures");
        foreach (var tab in (string[])["Spec", "Checks", "Sketch", "Summary"])
        {
            b.Click("DetailTab-" + tab);

            Assert.False(b.Shows("status-stage"));
            Assert.Equal("顯示小人", b.Text("status-figures"));
        }
    });
}
