using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>收起小人 is one choice for every workspace, and it stays (fold-setting).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageFoldTests
{
    [Fact]
    [Trait("AC", "stage.fold")]
    public void Folded_TheRestStays_InEveryWorkspace() => Run(
        (b, s) =>
        {
            s.Start("a", "implementer", "one");
            s.AskTwo();
            Assert.True(b.Shows("status-stage"));

            b.Click("status-figures");
            Assert.False(b.Shows("status-stage"));
            Assert.Equal("顯示小人", b.Text("status-figures"));
            Assert.True(b.Shows("status-text"));
            Assert.True(b.Shows("status-phase"));
            Assert.True(b.Shows("status-also"));

            b.Click("WorkspaceOpen-w2");
            Assert.False(b.Shows("status-stage"));
            b.Click("WorkspaceOpen-w1");
            Assert.False(b.Shows("status-stage"));

            b.Click("status-figures");
            Assert.True(b.Shows("status-stage"));
            Assert.Equal("收起小人", b.Text("status-figures"));
        },
        before: b => b.Put(AppBench.A, new BenchWork(Id), new BenchWork("w2")));

    [Fact]
    [Trait("AC", "stage.fold")]
    public void AfterARestart_ItIsStillFolded()
    {
        string? settings = null;
        Run((b, s) =>
        {
            s.Start("a", "implementer", "one");
            b.Click("status-figures");
            settings = b.Settings;
        });

        Run(
            (b, s) =>
            {
                s.Start("a", "implementer", "one");
                Assert.Equal("顯示小人", b.Text("status-figures"));
                Assert.False(b.Shows("status-stage"));
            },
            settings: Assert.IsType<string>(settings));
    }
}
