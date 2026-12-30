using Sforge.App.Core.Chat;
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

        // Its text stood for its time. While the lead waits for an agent, its last words are back.
        b.Pass(TimeSpan.FromSeconds(3));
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

    [Fact]
    public void ATextThatCameInPieces_StandsFromWhenItWasWhole() => Run((b, s) =>
    {
        s.Hear(new TextDelta(s.Session, "I look at "));
        b.Pass(TimeSpan.FromSeconds(10));
        s.Say(null, "I look at the tests first.");
        s.Tool(null, "t1", "first");
        b.Pass(TimeSpan.FromSeconds(3));
        Assert.Equal("I look at the tests first.", Speech(b, "lead"));

        b.Pass(TimeSpan.FromSeconds(.3));
        Assert.Equal("正在執行 first", Speech(b, "lead"));
    });

    [Fact]
    public void TheActionAfterAText_StandsItsOwnTwoSeconds() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Say("a", "I look at the tests first.");
        s.Tool("a", "t1", "first");
        b.Pass(TimeSpan.FromSeconds(3.2));
        s.Tool("a", "t2", "second");
        b.Pass(TimeSpan.FromSeconds(1.9));
        Assert.Equal("正在執行 first", Speech(b, "a"));

        b.Pass(TimeSpan.FromSeconds(.1));
        Assert.Equal("正在執行 second", Speech(b, "a"));
    });
}
