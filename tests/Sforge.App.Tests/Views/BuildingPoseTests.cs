using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views.Stage;

namespace Sforge.App.Tests.Views;

/// <summary>How the house of a new task grows, with the numbers of the accepted mockup (accepted-mockup decision).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class BuildingPoseTests
{
    private const int Parts = 9;
    private const double PartTime = 1.35;
    private const double Round = 14.2;

    // The parts that lie in their place.
    private static int Placed(HouseState house) => house.Parts.Count(p => p == 0);

    [Fact]
    [Trait("AC", "building.loop")]
    public void ItBeginsWithAnEmptyPlace_AndTheFirstPartComesFromAbove()
    {
        var house = BuildingMotion.HouseAt(0);

        Assert.Equal(Parts, house.Parts.Count);
        Assert.True(house.Parts[0] > 20);
        Assert.All(house.Parts.Skip(1), Assert.Null);
        Assert.False(house.IsLit);
        Assert.Null(house.Flag);
    }

    [Fact]
    [Trait("AC", "building.loop")]
    public void EveryPart_FallsShort_AndTheHammerPutsItInItsPlace_InThreeRounds()
    {
        for (var round = 0; round < 3; round++)
        {
            for (var part = 0; part < Parts; part++)
            {
                var from = (round * Round) + (part * PartTime);

                var loose = BuildingMotion.HouseAt(from + .7);
                Assert.Equal((round, part, part), (round, part, Placed(loose)));
                Assert.InRange(loose.Parts[part] ?? 0, .5, 2);

                Assert.Equal((round, part, part + 1), (round, part, Placed(BuildingMotion.HouseAt(from + 1))));
            }
        }
    }

    [Fact]
    [Trait("AC", "building.loop")]
    public void AWholeHouse_GoesUp_AndTheNextOneHasAnotherRoof()
    {
        var whole = BuildingMotion.HouseAt((Parts * PartTime) + .5);
        Assert.Equal(Parts, Placed(whole));

        var leaving = BuildingMotion.HouseAt((Parts * PartTime) + 1.6);
        Assert.All(leaving.Parts, p => Assert.True(p is null or > 5));

        int[] roofs = [.. Enumerable.Range(0, 3).Select(round => BuildingMotion.HouseAt((round * Round) + 1).Roof)];
        Assert.Equal(3, roofs.Distinct().Count());
    }

    // The narrowest place of a figure is 118 pixels, and a block is 3.
    [Fact]
    [Trait("AC", "building.loop")]
    public void TheHouseAndTheLead_StayInTheNarrowestPlace() => BuildingScene.Run((b, s) =>
    {
        var scene = DetailLayout.Descendants(b["agent-lead"]).OfType<Viewport3D>().Single();
        for (var at = 0.0; at < 3 * Round; at += .2)
        {
            b.Pass(TimeSpan.FromSeconds(.2));
            Assert.NotNull(s.House);
            var xs = Xs(((ModelVisual3D)scene.Children[0]).Content, Matrix3D.Identity).ToList();
            Assert.True(xs.Min() * 3 >= -59 && xs.Max() * 3 <= 59, $"{at:0.0} s: {xs.Min() * 3:0.0} to {xs.Max() * 3:0.0}");
        }
    });

    private static IEnumerable<double> Xs(Model3D model, Matrix3D around)
    {
        var place = model.Transform.Value * around;
        return model switch
        {
            Model3DGroup group => group.Children.SelectMany(c => Xs(c, place)),
            GeometryModel3D { Geometry: MeshGeometry3D mesh } => mesh.Positions.Select(p => place.Transform(p).X),
            _ => [],
        };
    }
}
