using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views.Stage;
using static Sforge.App.Tests.Fakes.FigureModel;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The figure of the test lead, as the accepted mockup test-lead-figure v1 has it.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class TestLeadFigureTests
{
    private const string TestLead = "test-lead";

    // One round of its work, in seconds.
    private const double Round = 4.8;

    private static readonly string[] OtherRoles =
        ["lead", "implementer", "verifier", "ui-ux", "Explore", "art-design", "software-architect-designer", "normal-user", "pro-user"];

    // Skin, shirt, trousers, hair, vest, tie, the box of what is verified again, the box of what is carried, and a card.
    private static readonly string[] Colors =
        ["#dca27a", "#f1ebdd", "#4d5a6e", "#d9b25a", "#3f4753", "#c8452f", "#e2703a", "#3f86c6", "#ffffff"];

    // The left hand rests on the edge of the desk all the time.
    private static readonly Turn LeftHand = new(44, 0, 10);

    // The turns in degrees at the marks of the mockup's movement; null where the head is between two marks.
    private static readonly (double At, Turn Right, Turn? Head)[] Marks =
    [
        (0, new(46, 0, 0), new(-18, -10, 0)),
        (.07, new(76, 0, 0), new(-9, -10, 0)),
        (.14, new(76, 0, 0), new(-9, -30, 8)),
        (.22, new(76, 0, 0), new(-9, 14, -8)),
        (.3, new(76, 0, 27), null),
        (.36, new(44, 0, 27), new(-18, -30, 0)),
        (.42, new(76, 0, 27), new(-18, -30, 0)),
        (.5, new(46, 0, 0), new(-18, -10, 0)),
        (.6, new(76, 0, 0), new(-9, -10, 0)),
        (.74, new(76, 0, -36), null),
        (.8, new(38, 0, -36), new(-18, 14, 0)),
        (.87, new(76, 0, -36), new(-18, 14, 0)),
    ];

    private static Model3DGroup Figure(string role, double second = 0, double? say = null, FigureLook look = FigureLook.Work, bool isGray = false)
    {
        BlockFigure figure = new(role, isGray);
        figure.Pose(look, new(null, say, null), 0, second);
        return (Model3DGroup)figure.Model;
    }

    private static Model3D OnStage(AppBench b, string id)
    {
        var button = Assert.IsType<StageFigure>(b["agent-" + id]);
        return ((ModelVisual3D)((Viewport3D)button.FindName("Scene")).Children[0]).Content;
    }

    // How far the head reaches up; y points down.
    private static double TopOfHead(Model3DGroup figure) => Corners(Head(figure)).Min(c => c.Corner.Y);

    private static int Chroma(Color c) => Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B));

    [Fact]
    [Trait("AC", "stage.test-lead-look")]
    public void TheTestLead_HasItsOwnColorsHandHeadAndDesk() => AppResources.Run(() =>
    {
        var figure = Figure(TestLead);
        var colors = Corners(figure).Select(c => c.Color).ToHashSet();
        Assert.All(Colors, c => Assert.Contains((Color)ColorConverter.ConvertFromString(c), colors));

        foreach (var other in OtherRoles)
        {
            Assert.False(LooksLike(RightArm(figure), RightArm(Figure(other))), other);
            Assert.False(LooksLike(Head(figure), Head(Figure(other))), other);
        }

        // What stands beside the light, the body, two legs, two arms and the head is the desk.
        Assert.Equal(1, figure.Children.Count - 7);
    });

    [Fact]
    [Trait("AC", "stage.test-lead-look")]
    public void TheQuietTestLead_IsGray_AndIsKnownByItsBun() => AppResources.Run(() =>
    {
        var quiet = Figure(TestLead, look: FigureLook.Stale, isGray: true);
        Assert.Equal(-13.2, TopOfHead(quiet), 3);
        Assert.All(OtherRoles, r => Assert.True(TopOfHead(Figure(r, look: FigureLook.Stale, isGray: true)) > -12, r));

        var gray = Corners(quiet).Max(c => Chroma(c.Color));
        Assert.True(gray * 2 < Corners(Figure(TestLead, look: FigureLook.Stale)).Max(c => Chroma(c.Color)), $"The strongest color is still {gray}.");
    });

    [Fact]
    [Trait("AC", "stage.test-lead-look")]
    public void TheSubagentOfThePlugin_HasTheLook_AndAnUnknownOneThatOfExplore() => Run(
        (b, s) =>
        {
            s.Start("lead-of-tests", "sforge:" + TestLead, "scope");
            s.Start("explorer", "Explore", "scope");
            s.Start("other", "somebody-new", "scope");
            Assert.Equal(-13.2, TopOfHead((Model3DGroup)OnStage(b, "lead-of-tests")), 3);
            Assert.False(LooksLike(OnStage(b, "lead-of-tests"), OnStage(b, "explorer")));
            Assert.True(LooksLike(OnStage(b, "other"), OnStage(b, "explorer")));
        },
        before: b => b.Motion.AnimationsEnabled = false);

    [Fact]
    [Trait("AC", "stage.test-lead-work")]
    public void TheTestLead_SortsItsCardsAsInTheMockup() => AppResources.Run(() =>
    {
        foreach (var (at, right, head) in Marks)
        {
            var figure = Figure(TestLead, at * Round);
            IsTurned(right, RightArm(figure), $"At {at:0%} the right arm");
            IsTurned(LeftHand, LeftArm(figure), $"At {at:0%} the left arm");
            IsTurned(head, Head(figure), $"At {at:0%} the head");
        }
    });

    [Fact]
    [Trait("AC", "stage.test-lead-work")]
    public void TheTestLead_BeginsItsRoundAgain_WhereItEnded() => AppResources.Run(() =>
    {
        // At 0.7 s it looks at the left box. The next round is the same, and nothing jumps between the two.
        var again = Figure(TestLead, Round + (.14 * Round));
        IsTurned(new(76, 0, 0), RightArm(again), "In the next round the right arm");
        IsTurned(new(-9, -30, 8), Head(again), "In the next round the head");

        var (before, after) = (Figure(TestLead, Round - .0001), Figure(TestLead, Round + .0001));
        foreach (var part in (Func<Model3DGroup, Model3DGroup>[])[RightArm, LeftArm, Head])
        {
            Assert.True(Apart(part(before).Transform.Value, part(after).Transform.Value) < .001);
        }
    });

    [Fact]
    [Trait("AC", "stage.test-lead-speaks")]
    public void TheTestLeadThatSpeaks_MovesFromItsWorkAndBack_WithoutAJump() => AppResources.Run(() =>
    {
        // The left hand: before, at the first word, half way up, at the top, down again, at the last word, and after.
        Turn half = new(51, 0, 11);
        foreach (var (say, expected) in new (double?, Turn)[]
        {
            (null, LeftHand), (0, LeftHand), (.21, half), (.42, new(58, 0, 12)), (.84, LeftHand), (1.6799, LeftHand), (1.7, LeftHand),
        })
        {
            IsTurned(expected, LeftArm(Figure(TestLead, 0, say)), $"Speaking for {say} s the left arm");
        }

        // It begins to speak at different moments of its work. In 1/600 s neither turns by more than about a degree.
        BlockFigure figure = new(TestLead, isGray: false);
        foreach (var start in new[] { 0, .55, 1.1, 2, 3.3 })
        {
            figure.Pose(FigureLook.Work, default, 0, start);
            var model = (Model3DGroup)figure.Model;
            var (head, arm) = (Head(model).Transform.Value, LeftArm(model).Transform.Value);
            for (var i = 0; i <= 1020; i++)
            {
                var say = i / 600.0;
                figure.Pose(FigureLook.Work, new(null, say, null), 0, start + say);
                var (nextHead, nextArm) = (Head(model).Transform.Value, LeftArm(model).Transform.Value);
                Assert.True(Apart(head, nextHead) < .02, $"The head jumps {say:0.###} s after it began to speak at {start} s.");
                Assert.True(Apart(arm, nextArm) < .02, $"The left arm jumps {say:0.###} s after it began to speak at {start} s.");
                (head, arm) = (nextHead, nextArm);
            }
        }
    });
}
