using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using Sforge.App.Tests.Fakes;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The row of a subagent in the lead's open conversation, after claude woke the subagent.</summary>
public sealed class WokenAgentRowTests
{
    [Theory]
    [Trait("AC", "conversation.woken-agent-ends")]
    [InlineData(true)]
    [InlineData(false)]
    public void AWokenSubagent_ThatIsInNoCall_NoLongerRunsOnceClaudeEnds(bool stopped)
    {
        using var h = new ChatHarness();
        h.Open(ChatHarness.SA, ChatHarness.A);
        h.Panel.Show(ChatHarness.A);
        h.Say(ChatHarness.SA, "go");
        var talk = new AgentTalk(ChatHarness.SA, h.Chat, h.Time.GetUtcNow);
        talk.Start("a", "implementer", "the fix");
        talk.End("a");
        h.Chat(new AgentTaskStarted(ChatHarness.SA, "task-a", "a", "implementer", "the fix", false));
        talk.Say("a", "One more look.");
        Assert.Equal(EntryTone.Busy, Row(h).Tone);

        h.Hub.Apply(new AgentSessionEnded(ChatHarness.SA, stopped, stopped ? 0 : 1, null, ChatHarness.Now));

        Assert.Equal(EntryTone.Good, Row(h).Tone);
        Assert.Contains("已停止", Row(h).Text, StringComparison.Ordinal);
    }

    private static EntryView Row(ChatHarness h) => h.Entries.Single(e => e.Agent?.Id == "a");
}
