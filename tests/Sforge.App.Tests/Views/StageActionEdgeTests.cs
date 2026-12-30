using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>Where an action could pass for something that the agent said, or for what it does now.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageActionEdgeTests
{
    private static string? Speech(AppBench b, string id) => Assert.Single(b.Figures, f => f.Id == id).Speech;

    private static string[] Speaking(AppBench b) =>
        [.. b.Figures.Where(f => f.Speech is { } speech && b.Shows("agent-" + f.Id) && b.Text("agent-" + f.Id).Contains(speech, StringComparison.Ordinal)).Select(f => f.Id)];

    [Fact]
    public void WhereOnlyOneBubbleFits_NeitherAFirstAction_NorAnOldTextThatIsBack_TakesIt() => Run((b, s) =>
    {
        s.Say(null, "I hand it over.");
        foreach (var id in (string[])["a", "b", "c", "d", "e"])
        {
            s.Start(id, "implementer", id);
            s.Say(id, "Here is " + id + ".");
        }

        s.Start("f", "implementer", "f");
        for (var width = 1280; Speaking(b).Length > 1 && width >= 900; width -= 20)
        {
            b.Resize(width);
        }

        Assert.Equal(["e"], Speaking(b));

        s.Tool("f", "t1", "dotnet test");
        Assert.Equal("正在執行 dotnet test", Speech(b, "f"));
        Assert.Equal(["e"], Speaking(b));

        // The first of its actions stood for its 2 seconds. While the lead waits for an agent, its last words are back.
        b.Pass(TimeSpan.FromSeconds(2));
        Assert.Equal("正在交辦 f", Speech(b, "lead"));
        s.Start("g", "implementer", "g", background: false);
        Assert.Equal("I hand it over.", Speech(b, "lead"));
        Assert.Equal(["e"], Speaking(b));
    });

    [Fact]
    public void ALeadAboutToBeWoken_DoesNotShowTheActionOfTheTurnThatIsOver() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Say(null, "I wait for it.");
        s.Tool(null, "t1", "git status");
        s.Result(null, "t1", "clean");
        s.EndTurn();
        s.Pass(1);
        s.End("a");

        Assert.Equal("進行中 lead 接著處理中", b.NameOf("status-text"));
        Assert.Equal("I wait for it.", Speech(b, "lead"));
    });
}
