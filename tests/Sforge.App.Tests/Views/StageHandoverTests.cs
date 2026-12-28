using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>A lead whose turn is over: it waits for its agents, or claude is about to wake it (terminal-lead-waits and handover-moment decisions).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageHandoverTests
{
    [Fact]
    public void AfterTheLastAgent_TheLeadGoesOnForHalfAMinute_WithoutAReplyBox() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Stop("Waiting for it.");
        s.Pass(1);
        s.End("a");

        b.Pass(TimeSpan.FromSeconds(29));
        Assert.Equal("進行中 lead 接著處理中", b.NameOf("status-text"));
        Assert.False(b.Shows("DetailPausedReply"));

        b.Pass(TimeSpan.FromSeconds(1));
        Assert.StartsWith("lead 停下來了", b.NameOf("status-text"), StringComparison.Ordinal);
        Assert.True(b.Shows("DetailPausedReply"));
    });

    [Fact]
    public void AnAgentThatEndedBeforeTheTurn_LeavesALeadThatStopped() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.End("a");
        s.Pass(0.1);
        s.Stop("Done.");

        Assert.StartsWith("lead 停下來了", b.NameOf("status-text"), StringComparison.Ordinal);
        Assert.True(b.Shows("DetailPausedReply"));
    });

    [Fact]
    public void ATerminalsLead_StaysOnTheStage_WhileItsAgentWorks()
    {
        var term = Guid.Parse(Term);
        TimedEvent[] talk =
        [
            Wrote(new UserText(term, "更新操作手冊")),
            Wrote(new ToolCalled(term, "x", "Agent", System.Text.Json.JsonSerializer.SerializeToElement(new { subagent_type = "Explore", description = "找用法", prompt = "Find." }))),
            Wrote(new ToolResult(term, "x", "Launched.", false) { Background = true }),
        ];
        Run(
            (b, _) =>
            {
                Assert.StartsWith("進行中 Explore 正在找用法", b.NameOf("status-text"), StringComparison.Ordinal);
                Assert.True(b.Shows("agent-" + Term));
                Assert.Contains("等 agent", b.NameOf("agent-" + Term), StringComparison.Ordinal);

                b.Hub.Apply(new TranscriptRead(Term, new TranscriptPart([Wrote(new SubagentEnded(term, "x", "completed"))], false, false), b.Time.GetUtcNow()));
                ViewHost.Drain();
                Assert.False(b.Shows("agent-" + Term));
            },
            new BenchWork(Id) { Sessions = [Listed(Term, "lead", AgentActivity.Idle)] },
            before: b => b.Hub.Apply(new TranscriptRead(Term, new TranscriptPart(talk, true, false), AppBench.Now)));
    }
}
