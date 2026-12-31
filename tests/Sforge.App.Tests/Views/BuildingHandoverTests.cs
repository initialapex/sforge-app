using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.AppBench;

namespace Sforge.App.Tests.Views;

/// <summary>The moment the workspace of a new task is there: the same lead goes on (keep-lead-on-link decision).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class BuildingHandoverTests
{
    private static void After(AppBench b, double seconds) => b.Pass(TimeSpan.FromSeconds(seconds));

    [Fact]
    [Trait("AC", "building.handover")]
    public void TheWordsChangeAtOnce_AndTheSameLeadStays() => BuildingScene.Run((b, s) =>
    {
        After(b, 7);
        var (lead, place) = (b["agent-lead"], b.Place("agent-lead"));

        s.Finish();

        Assert.Equal("進行中 lead 接著處理中", b.NameOf("status-text"));
        Assert.Contains("規格 ✓", b.Text("status-phase"), StringComparison.Ordinal);
        Assert.Contains("處理中", b.Text("agent-lead"), StringComparison.Ordinal);
        Assert.DoesNotContain("建立工作區中", b.Text("agent-lead"), StringComparison.Ordinal);
        Assert.Same(lead, b["agent-lead"]);
        Assert.Equal(place, b.Place("agent-lead"));
        Assert.NotNull(s.House);
    });

    // Early, with half a house, with a whole one, while that goes up, and in the third round.
    [Theory]
    [Trait("AC", "building.handover")]
    [InlineData(.2)]
    [InlineData(7)]
    [InlineData(12.6)]
    [InlineData(13.6)]
    [InlineData(36)]
    public void TheHouseIsFinished_Lit_AndGone(double built) => BuildingScene.Run((b, s) =>
    {
        After(b, built);
        s.Finish();

        After(b, 1);
        var house = Assert.IsType<Sforge.App.Views.Stage.HouseState>(s.House);
        Assert.All(house.Parts, p => Assert.Equal(0, p));
        Assert.True(house.IsLit);
        Assert.Equal(0, house.Flag);

        After(b, 1.7);
        Assert.Null(s.House);
        Assert.True(b.Shows("agent-lead"));
    });

    [Fact]
    [Trait("AC", "building.handover")]
    public void AnotherWorkspace_HasItsOwnLeadAtOnce() => BuildingScene.Run(
        (b, s) =>
        {
            b.Agent(A, "w1");
            After(b, 3);
            var lead = b["agent-lead"];
            Assert.NotNull(s.House);

            b.Click("WorkspaceOpen-w1");
            Assert.NotSame(lead, b["agent-lead"]);
            Assert.Null(s.House);

            s.Finish();
            b.Click("WorkspaceOpen-" + BuildingScene.Id);
            Assert.Null(s.House);
        },
        works: new BenchWork("w1"));
}
