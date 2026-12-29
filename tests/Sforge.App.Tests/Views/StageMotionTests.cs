using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The figures move 15 times a second, and only while somebody can see it (figure-frames).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageMotionTests
{
    // How often the figures were drawn in one second.
    private static int InASecond(AppBench b)
    {
        var before = b.Frames;
        for (var i = 0; i < 40; i++)
        {
            b.Pass(TimeSpan.FromMilliseconds(25));
        }

        return b.Frames - before;
    }

    private static void RunMoving(Action<AppBench, StageScene> test) => Run(
        (b, s) =>
        {
            s.Start("a", "implementer", "one");
            Assert.Equal(15, InASecond(b));
            test(b, s);
        },
        before: b => b.Motion.AnimationsEnabled = true);

    [Fact]
    [Trait("AC", "stage.motion")]
    public void Folded_OrOnAnotherPage_NothingIsDrawn() => RunMoving((b, _) =>
    {
        b.Click("status-figures");
        Assert.Equal(0, InASecond(b));
        b.Click("status-figures");
        Assert.Equal(15, InASecond(b));

        b.Click("NavNotes");
        Assert.Equal(0, InASecond(b));
        b.Click("NavWorkspaces");
        Assert.Equal(15, InASecond(b));
    });

    [Fact]
    [Trait("AC", "stage.motion")]
    public void Minimized_NothingIsDrawn() => RunMoving((b, _) =>
    {
        b.Minimize(true);
        Assert.Equal(0, InASecond(b));

        b.Minimize(false);
        Assert.Equal(15, InASecond(b));
    });

    [Fact]
    [Trait("AC", "stage.motion")]
    public void WithoutWindowsAnimations_NothingIsDrawn() => RunMoving((b, _) =>
    {
        b.Motion.AnimationsEnabled = false;

        Assert.Equal(0, InASecond(b));
    });

    [Fact]
    [Trait("AC", "stage.motion")]
    public void WhenNoFigureMoves_NothingIsDrawn() => RunMoving((b, s) =>
    {
        s.EndTurn();
        s.Pass(11);

        // The one agent is quiet, and the lead waits for it.
        Assert.Contains("沒動靜", b.Text("agent-a"), StringComparison.Ordinal);
        Assert.Equal(0, InASecond(b));
    });
}
