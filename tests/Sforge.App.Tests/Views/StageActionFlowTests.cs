using Sforge.App.Core.Chat;
using Sforge.App.Core.Tests.Fakes;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views.Stage;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>What the developer sees while actions follow each other (action-typed-fast, handover-is-work decisions).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageActionFlowTests
{
    private static readonly string Long = "git log " + string.Join(' ', Enumerable.Range(1, 20).Select(n => "--option" + n));

    // The letters in the bubble that can be seen so far.
    private static string Typed(AppBench b, string id) => Assert.IsType<StageFigure>(b["agent-" + id]).Said.Text;

    private static void PassMilliseconds(AppBench b, int milliseconds)
    {
        for (var i = 0; i < milliseconds; i += 25)
        {
            b.Pass(TimeSpan.FromMilliseconds(25));
        }
    }

    private static void Shows(AppBench b, string speech, bool waits)
    {
        var lead = Assert.Single(b.Figures, f => f.Id == "lead");
        Assert.Equal((speech, waits), (lead.Speech, lead.Sub == "等 agent"));
    }

    [Fact]
    [Trait("AC", "bubble-action.typed-fast")]
    public void ALongAction_IsTypedBeforeTheNextMayCome_ButATextKeepsItsSpeed() => Run(
        (b, s) =>
        {
            s.Start("a", "implementer", "one");
            s.Tool("a", "t1", Long);
            PassMilliseconds(b, 300);
            Assert.InRange(Typed(b, "a").Length, 1, Long.Length - 1);
            PassMilliseconds(b, 400);
            Assert.Equal("正在執行 " + Long, Typed(b, "a"));

            s.Say("a", Long);
            PassMilliseconds(b, 700);
            Assert.InRange(Typed(b, "a").Length, 10, 20);
        },
        before: b => b.Motion.AnimationsEnabled = true);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("AC", "bubble-action.handover")]
    public void HandingOverInTheBackground_NeverBringsTheOldTextBack(bool saysSo) => Run((b, s) =>
    {
        s.Say(null, "I begin.");
        s.Tool(null, "t0", "git status");
        s.Result(null, "t0", "clean");
        s.Pass(.1);
        Shows(b, "正在執行 git status", waits: false);

        // Most calls do not say that the agent runs in the background.
        object input = saysSo ? new { description = "one", prompt = "Do it.", run_in_background = true } : new { description = "one", prompt = "Do it." };
        s.Hear(new ToolCalled(s.Session, "a", "Agent", AgentTalk.Json(input)));
        Shows(b, "正在交辦 one", waits: false);
        s.Hear(new SubagentsChanged(s.Session, [new RunningSubagent("task-a", "general-purpose", "one", b.Time.GetUtcNow())]));
        Shows(b, "正在交辦 one", waits: false);
        s.Hear(new AgentTaskStarted(s.Session, "task-a", "a", "general-purpose", "one", false));
        Shows(b, "正在交辦 one", waits: false);
        s.Hear(new ToolResult(s.Session, "a", "Launched.", false) { Background = true });
        Shows(b, "正在交辦 one", waits: false);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("AC", "bubble-action.handover")]
    public void ALeadThatWaitsForTheAgent_SaysWhatItSaidBefore_OnceTheAgentRuns(bool saysSo) => Run((b, s) =>
    {
        s.Say(null, "I begin.");
        s.Tool(null, "t0", "git status");
        s.Result(null, "t0", "clean");
        s.Pass(.1);

        object input = saysSo ? new { description = "one", prompt = "Do it.", run_in_background = false } : new { description = "one", prompt = "Do it." };
        s.Hear(new ToolCalled(s.Session, "a", "Agent", AgentTalk.Json(input)));
        Shows(b, saysSo ? "I begin." : "正在交辦 one", waits: saysSo);
        s.Hear(new AgentTaskStarted(s.Session, "task-a", "a", "general-purpose", "one", false));
        Shows(b, "I begin.", waits: true);
    });
}
