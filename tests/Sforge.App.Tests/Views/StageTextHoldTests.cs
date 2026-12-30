using Sforge.App.Core.Cli;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>What an agent says can be read before its next action takes the bubble (text-stands-first decision).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageTextHoldTests
{
    // 26 letters: 1.17 s to type.
    private const string Said = "I look at the tests first.";

    private static string? Speech(AppBench b, string id) => Assert.Single(b.Figures, f => f.Id == id).Speech;

    private static void PassSeconds(AppBench b, double seconds) => b.Pass(TimeSpan.FromSeconds(seconds));

    [Fact]
    [Trait("AC", "bubble-action.text-hold")]
    public void AText_StandsTwoSecondsAfterItIsTyped_ThenTheNewestActionShows() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Say("a", Said);
        s.Tool("a", "t1", "first");
        s.Tool("a", "t2", "second");
        Assert.Equal(Said, Speech(b, "a"));
        PassSeconds(b, 3);
        Assert.Equal(Said, Speech(b, "a"));

        PassSeconds(b, .3);
        Assert.Equal("正在執行 second", Speech(b, "a"));
    });

    [Fact]
    [Trait("AC", "bubble-action.text-hold")]
    public void ALongText_StandsSixSecondsAtMost() => Run((b, s) =>
    {
        var text = new string('x', 300);
        s.Say(null, text);
        s.Tool(null, "t1", "first");
        PassSeconds(b, 5.9);
        Assert.Equal(text, Speech(b, "lead"));

        PassSeconds(b, .2);
        Assert.Equal("正在執行 first", Speech(b, "lead"));
    });

    [Fact]
    [Trait("AC", "bubble-action.text-hold")]
    public void ANewText_TakesTheBubbleAtOnce_AndStandsItself() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Say("a", Said);
        s.Tool("a", "t1", "first");
        PassSeconds(b, 1);
        s.Say("a", "Two of the tests fail now.");
        Assert.Equal("Two of the tests fail now.", Speech(b, "a"));

        s.Tool("a", "t2", "second");
        PassSeconds(b, 3);
        Assert.Equal("Two of the tests fail now.", Speech(b, "a"));
        PassSeconds(b, .3);
        Assert.Equal("正在執行 second", Speech(b, "a"));
    });

    [Fact]
    [Trait("AC", "bubble-action.text-hold")]
    public void ATextFromBeforeTheWorkspaceWasOpened_DoesNotStandAgain() => Run(
        (b, _) => Assert.Equal("正在執行 dotnet test", Speech(b, Ui)),
        new BenchWork(Id) { Sessions = [Listed(Ui, "ui-ux", AgentActivity.Running)] },
        before: b => b.Hub.Apply(new TranscriptRead(
            Ui,
            new TranscriptPart(
                [
                    Wrote(new UserText(Guid.Parse(Ui), "mockup v5"), -2),
                    Wrote(new AssistantText(Guid.Parse(Ui), Said), -1),
                    Wrote(new ToolCalled(Guid.Parse(Ui), "u1", "Bash", AgentTalk.Json(new { command = "dotnet test" })), -1),
                ],
                true,
                false),
            AppBench.Now)));
}
