using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views.Stage;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The figures of the four roles that review a spec, as the accepted mockup spec-role-figures v1 has them.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class SpecRoleFigureTests
{
    private const string Art = "art-design";
    private const string Architect = "software-architect-designer";
    private const string Normal = "normal-user";
    private const string Pro = "pro-user";

    private static readonly string[] SpecRoles = [Art, Architect, Normal, Pro];
    private static readonly string[] OldRoles = ["lead", "implementer", "verifier", "ui-ux", "Explore"];

    // Skin, shirt, trousers and hair in the mockup.
    private static readonly Dictionary<string, string[]> Colors = new()
    {
        [Art] = ["#f0c8a4", "#c9577f", "#4a3a4f", "#b5583a"],
        [Architect] = ["#b97f56", "#3d8fc4", "#5a4a3c", "#b4b9bf"],
        [Normal] = ["#e3b08a", "#a39e95", "#3f6a9a", "#a8743a"],
        [Pro] = ["#8f5e3f", "#86b02c", "#33383f", "#1c1614"],
    };

    // The turns in degrees at the marks of the mockup's movements; null where the mockup is between two marks.
    private static readonly (string Role, double Second, Turn? Right, Turn? Left, Turn? Head)[] Marks =
    [
        (Art, 0, new(84, 0, 10), new(0, 0, 0), new(-4, -14, 0)),
        (Art, .42 * 4, new(76, 0, 46), new(0, 0, 0), new(-4, -36, 0)),
        (Art, .56 * 4, new(76, 0, 38), new(0, 0, 0), new(-4, -36, 13)),
        (Art, .7 * 4, new(76, 0, 52), new(0, 0, 0), null),
        (Art, .88 * 4, new(76, 0, 46), new(0, 0, 0), new(-4, -36, -11)),
        (Architect, 0, new(38, 0, 0), new(0, 0, 0), new(-18, -16, 0)),
        (Architect, .28 * 3.6, new(58, 0, 0), new(0, 0, 0), new(-10, -16, 0)),
        (Architect, .48 * 3.6, new(58, 0, 0), new(0, 0, 0), new(-10, -16, 0)),
        (Architect, .56 * 3.6, new(80, 0, 0), new(0, 0, 0), new(0, -16, 0)),
        (Architect, .82 * 3.6, new(80, 0, 0), new(0, 0, 0), new(0, -16, 0)),
        (Normal, 0, new(58, 0, -26), new(34, 0, 22), new(-20, 0, 0)),
        (Normal, .12 * 3.6, new(58, 0, -26), new(60, 0, 36), new(-20, 0, 0)),
        (Normal, .22 * 3.6, new(58, 0, -26), new(38, 0, 24), new(-20, 0, 0)),
        (Normal, .34 * 3.6, new(58, 0, -26), new(60, 0, 36), new(-20, 0, 0)),
        (Normal, .46 * 3.6, new(58, 0, -26), new(34, 0, 22), new(-20, 0, 0)),
        (Normal, .7 * 3.6, new(58, 0, -26), new(34, 0, 22), new(5, 0, 15)),
        (Pro, 0, new(54, 0, 14), new(46, 0, 14), new(-9, -12, 0)),
        (Pro, .06 * 1.6, new(47, 0, 14), null, new(-9, -12, 0)),
        (Pro, .6, new(54, 0, -14), new(62, 0, 14), new(-9, -12, 0)),
        (Pro, 1.4, new(54, 0, 14), new(62, 0, 14), new(-9, 14, 0)),
    ];

    private readonly record struct Turn(double X, double Y, double Z)
    {
        // Around z first, then y, then x, as every joint of a figure turns.
        public Matrix3D Matrix
        {
            get
            {
                var matrix = Matrix3D.Identity;
                matrix.Rotate(new Quaternion(new Vector3D(0, 0, 1), Z));
                matrix.Rotate(new Quaternion(new Vector3D(0, 1, 0), Y));
                matrix.Rotate(new Quaternion(new Vector3D(1, 0, 0), X));
                return matrix;
            }
        }
    }

    private static Model3DGroup Figure(string role, double second = 0, double? say = null)
    {
        BlockFigure figure = new(role, isGray: false);
        figure.Pose(FigureLook.Work, new(null, say, null), 0, second);
        return (Model3DGroup)figure.Model;
    }

    // The part that hangs at a joint; the joints are where the mockup has them.
    private static Model3DGroup PartAt(Model3DGroup figure, double x, double y) => Assert.Single(
        figure.Children.OfType<Model3DGroup>(),
        g => Math.Abs(g.Transform.Value.OffsetX - x) < .001 && Math.Abs(g.Transform.Value.OffsetY - y) < .001);

    private static Model3DGroup RightArm(Model3DGroup figure) => PartAt(figure, -5.6, 9.2);

    private static Model3DGroup LeftArm(Model3DGroup figure) => PartAt(figure, 5.6, 9.2);

    private static Model3DGroup Head(Model3DGroup figure) => PartAt(figure, 0, 9);

    // The greatest difference between two turns, about 0.017 for one degree.
    private static double Apart(Matrix3D a, Matrix3D b) => new[]
    {
        a.M11 - b.M11, a.M12 - b.M12, a.M13 - b.M13,
        a.M21 - b.M21, a.M22 - b.M22, a.M23 - b.M23,
        a.M31 - b.M31, a.M32 - b.M32, a.M33 - b.M33,
    }.Max(Math.Abs);

    private static void IsTurned(Turn? expected, Model3DGroup part, string what)
    {
        if (expected is { } turn)
        {
            Assert.True(Apart(turn.Matrix, part.Transform.Value) < .001, $"{what} is not at {turn}.");
        }
    }

    private static IEnumerable<GeometryModel3D> Meshes(Model3D model) => model switch
    {
        Model3DGroup group => group.Children.SelectMany(Meshes),
        GeometryModel3D mesh => [mesh],
        _ => [],
    };

    // Every corner of a model with its color, without where its joints are turned to.
    private static List<(Point3D Corner, Color Color)> Corners(Model3D model)
    {
        List<(Point3D, Color)> corners = [];
        foreach (var mesh in Meshes(model))
        {
            var geometry = (MeshGeometry3D)mesh.Geometry;
            var image = (BitmapSource)((ImageBrush)((DiffuseMaterial)mesh.Material).Brush).ImageSource;
            var pixels = new byte[image.PixelWidth * 4];
            image.CopyPixels(pixels, pixels.Length, 0);
            foreach (var (corner, at) in geometry.Positions.Zip(geometry.TextureCoordinates))
            {
                var i = (int)(at.X * image.PixelWidth) * 4;
                corners.Add((corner, Color.FromRgb(pixels[i + 2], pixels[i + 1], pixels[i])));
            }
        }

        return corners;
    }

    private static bool LooksLike(Model3D a, Model3D b) => Corners(a).SequenceEqual(Corners(b));

    private static Model3D OnStage(AppBench b, string id)
    {
        var button = Assert.IsType<StageFigure>(b["agent-" + id]);
        return ((ModelVisual3D)((Viewport3D)button.FindName("Scene")).Children[0]).Content;
    }

    [Fact]
    [Trait("AC", "stage.spec-role-looks")]
    public void EachSpecRole_HasItsOwnColorsHandHeadAndPlace() => AppResources.Run(() =>
    {
        foreach (var role in SpecRoles)
        {
            var figure = Figure(role);
            var colors = Corners(figure).Select(c => c.Color).ToHashSet();
            Assert.All(Colors[role], c => Assert.Contains((Color)ColorConverter.ConvertFromString(c), colors));

            foreach (var other in OldRoles.Concat(SpecRoles).Where(r => r != role).Select(r => Figure(r)))
            {
                Assert.False(LooksLike(RightArm(figure), RightArm(other)), role);
                Assert.False(LooksLike(Head(figure), Head(other)), role);
            }
        }

        // What stands beside the light, the body, two legs, two arms and the head is the desk.
        Assert.Equal([1, 1, 0, 1], SpecRoles.Select(r => Figure(r).Children.Count - 7));
    });

    [Fact]
    [Trait("AC", "stage.spec-role-looks")]
    public void ASpecRole_LooksTheSame_AsASubagentAndInTheMeetingRoom()
    {
        foreach (var role in SpecRoles)
        {
            Run(
                (b, s) =>
                {
                    s.Start("sub", "sforge:" + role, "spec");
                    s.Start("explorer", "Explore", "spec");
                    s.Start("other", "somebody-new", "spec");
                    Assert.True(LooksLike(OnStage(b, "sub"), OnStage(b, Ui)), role);
                    Assert.True(LooksLike(OnStage(b, "other"), OnStage(b, "explorer")));
                    Assert.False(LooksLike(OnStage(b, "sub"), OnStage(b, "explorer")), role);
                },
                new BenchWork(Id) { Sessions = [Listed(Ui, role, AgentActivity.Running)] },
                before: b => b.Motion.AnimationsEnabled = false);
        }
    }

    [Fact]
    [Trait("AC", "stage.spec-role-work")]
    public void EachSpecRole_WorksAsInTheMockup() => AppResources.Run(() =>
    {
        foreach (var (role, second, right, left, head) in Marks)
        {
            var figure = Figure(role, second);
            var what = $"{role} at {second:0.###} s: ";
            IsTurned(right, RightArm(figure), what + "the right arm");
            IsTurned(left, LeftArm(figure), what + "the left arm");
            IsTurned(head, Head(figure), what + "the head");
        }
    });

    [Fact]
    [Trait("AC", "stage.spec-role-work")]
    public void EachSpecRole_BeginsItsRoundAgain_WhereItEnded() => AppResources.Run(() =>
    {
        foreach (var (role, round) in new[] { (Art, 4), (Architect, 3.6), (Normal, 3.6), (Pro, 4.8) })
        {
            // Just before and just after the end of a round nothing jumps.
            var (before, after) = (Figure(role, round - .0001), Figure(role, round + .0001));
            var (later, now) = (Figure(role, round + 1.1), Figure(role, 1.1));
            foreach (var part in (Func<Model3DGroup, Model3DGroup>[])[RightArm, LeftArm, Head])
            {
                Assert.True(Apart(part(before).Transform.Value, part(after).Transform.Value) < .001, role);
                Assert.True(Apart(part(later).Transform.Value, part(now).Transform.Value) < .001, role);
            }

            // It is not the walk of an Explorer.
            Assert.True(Apart(Head(now).Transform.Value, Head(Figure("Explore", 1.1)).Transform.Value) > .02, role);
        }
    });

    [Fact]
    [Trait("AC", "stage.spec-role-speaks")]
    public void WhoSpeaks_WavesFromWhereItsLeftArmWorks_AndBack() => AppResources.Run(() =>
    {
        // Without a word before, half way up, at the top, and down again after 0.84 s; the work stands still meanwhile.
        foreach (var (role, work) in new[]
        {
            (Normal, new Turn(34, 0, 22)), (Pro, new Turn(46, 0, 14)), (Art, default), (Architect, default),
            ("lead", default), ("implementer", default), ("verifier", default), ("ui-ux", default), ("Explore", default),
        })
        {
            Turn half = new((work.X + 58) / 2, 0, (work.Z + 12) / 2);
            foreach (var (say, expected) in new (double?, Turn)[] { (null, work), (0, work), (.21, half), (.42, new(58, 0, 12)), (.84, work), (1.6799, work), (1.7, work) })
            {
                IsTurned(expected, LeftArm(Figure(role, 0, say)), $"{role}, speaking for {say} s: the left arm");
            }
        }
    });

    [Fact]
    [Trait("AC", "stage.speaking-head")]
    public void WhoSpeaks_TurnsItsHeadFromItsWork_Nods_AndTurnsItBack() => AppResources.Run(() =>
    {
        foreach (var role in SpecRoles.Concat(OldRoles))
        {
            // At 2 s art-design looks at the easel. The nods in the middle are the same for everybody.
            const double Start = 2;
            foreach (var (say, nod) in new[] { (.42, default), (.63, new Turn(-9, 6, 0)), (.84, default), (1.05, new Turn(-9, 6, 0)), (1.26, default) })
            {
                IsTurned(nod, Head(Figure(role, Start + say, say)), $"{role}, speaking for {say} s: the head");
            }

            // From before the first word until after the last nod, 60 times a second: about 5 degrees are 0.09.
            var before = Head(Figure(role, Start)).Transform.Value;
            for (var i = 0; i <= 104; i++)
            {
                var say = i / 60.0;
                var now = Head(Figure(role, Start + say, say)).Transform.Value;
                Assert.True(Apart(before, now) < .09, $"{role}: the head jumps after {say:0.###} s.");
                before = now;
            }

            Assert.True(Apart(before, Head(Figure(role, Start + (104 / 60.0))).Transform.Value) < .001, role);
        }
    });

    [Fact]
    [Trait("AC", "stage.speaking-head")]
    public void WhoSpeaksAgain_WhileItStillNods_DoesNotJump() => Run(
        (b, s) =>
        {
            s.Start("a", "sforge:" + Art, "spec");
            b.Pass(TimeSpan.FromSeconds(1));
            var before = Head((Model3DGroup)OnStage(b, "a")).Transform.Value;
            for (var i = 0; i < 400; i++)
            {
                // Every 0.7 s another text, at another moment of its work.
                if (i % 28 == 0)
                {
                    s.Say("a", $"Text {i}.");
                }

                b.Pass(TimeSpan.FromMilliseconds(25));
                var now = Head((Model3DGroup)OnStage(b, "a")).Transform.Value;

                // One frame of the stage, 1/15 s, turns the head by less than 20 degrees.
                Assert.True(Apart(before, now) < .35, $"The head jumps after {i * 25} ms.");
                before = now;
            }
        },
        before: b => b.Motion.AnimationsEnabled = true);
}
