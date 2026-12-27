using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>How much of the stage there is for the height of the right side.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageLayoutTests
{
    private static bool HasBubble(AppBench b) => b.Text("agent-a").Contains("It works.", StringComparison.Ordinal);

    [Fact]
    [Trait("AC", "stage.low-window")]
    public void ALowerWindow_HasALowerStage_ThenNone_AndTheContentKeepsItsRoom() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Say("a", "It works.");
        s.ShowChat();

        b.ResizeRight(610);
        var full = b.Place("status-stage").Height;
        Assert.True(HasBubble(b));

        b.ResizeRight(590);
        Assert.True(b.Place("status-stage").Height < full);
        Assert.False(HasBubble(b));

        b.ResizeRight(450);
        Assert.True(b.Shows("status-stage"));

        b.ResizeRight(430);
        Assert.False(b.Shows("status-stage"));
        Assert.True(b.Shows("status-text"));
        Assert.True(b.Shows("status-phase"));
        Assert.InRange(b.Place("ChatWebView").Height, 80, 430);

        b.ResizeRight(700);
        Assert.Equal(full, b.Place("status-stage").Height, 1.0);
    });
}
