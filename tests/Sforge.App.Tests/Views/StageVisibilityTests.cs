using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>When the stage is there (stage-appears, stage-on-dense-tabs).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageVisibilityTests
{
    [Fact]
    [Trait("AC", "stage.appears")]
    public void TheFirstAgentBringsIt_AndItStays() => Run((b, s) =>
    {
        Assert.True(b.Shows("status-text"));
        Assert.False(b.Shows("status-stage"));
        Assert.False(b.Shows("status-figures"));

        s.Start("a", "implementer", "one");
        Assert.True(b.Shows("status-stage"));
        Assert.True(b.Shows("status-figures"));
        Assert.True(b.Shows("agent-a"));

        s.End("a");
        Assert.True(b.Shows("status-stage"));
        Assert.True(b.Shows("agent-lead"));
        Assert.False(b.Shows("agent-a"));
    });

    [Fact]
    [Trait("AC", "stage.dense-tabs")]
    public void SpecAndSketch_FoldIt_AndTheOtherTabsBringItBack() => Run(
        (b, s) =>
        {
            s.Start("a", "implementer", "one");
            s.AskTwo();
            foreach (var (tab, shows) in ((string, bool)[])[("Spec", false), ("Checks", true), ("Sketch", false), ("Summary", true)])
            {
                b.Click("DetailTab-" + tab);

                Assert.Equal((tab, shows), (tab, b.Shows("status-stage")));
                Assert.True(b.Shows("status-text"));
                Assert.True(b.Shows("status-phase"));
                Assert.True(b.Shows("status-also"));
            }

            b.Click("DetailTab-Spec");
            b.Click("DetailShowChat");
            Assert.True(b.Shows("status-stage"));
            Assert.Equal("收起小人", b.Text("status-figures"));
        },
        new BenchWork(Id));
}
