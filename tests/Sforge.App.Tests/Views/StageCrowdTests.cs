using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>More agents than there is room for.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageCrowdTests
{
    [Fact]
    [Trait("AC", "stage.crowd")]
    public void TheOnesThatMatterMostStay_AndTheLastPlaceLeadsToTheList() => Run((b, s) =>
    {
        for (var n = 1; n <= 8; n++)
        {
            s.Start("a" + n, "implementer", "work " + n);
        }

        s.Pass(8);
        foreach (var n in (int[])[1, 2, 3, 4, 5, 6, 8])
        {
            s.Say("a" + n, "here");
        }

        s.Pass(3);
        s.AskPermission("a8");

        // Room for six figures of 118.
        for (var i = 0; i < 4; i++)
        {
            b.Resize(b.WindowWidth + 760 - b.Place("status-stage").Width);
        }

        Assert.Equal(760, b.Place("status-stage").Width, 5.0);
        string[] shown = [.. b.Ids("agent-").Append("status-more").OrderBy(id => b.Place(id).Left)];
        Assert.Equal(["agent-lead", "agent-a1", "agent-a2", "agent-a7", "agent-a8", "status-more"], shown);
        Assert.Contains("+4", b.Text("status-more"), StringComparison.Ordinal);
        Assert.Contains("還有 4 個", b.Text("status-more"), StringComparison.Ordinal);

        b.Click("status-more");
        Assert.Equal("收起清單", b.Text("status-agents"));
        Assert.Equal(8, b.Ids("agent-a").Length);
    });
}
