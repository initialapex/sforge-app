using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>Every subagent has a conversation of its own, by the rules of the lead's (agent-transcripts).</summary>
public sealed class AgentTranscriptTests
{
    private static AgentRun Run(StageFixture f, string id) => Assert.Single(f.Lead.Agents, a => a.ToolUseId == id);

    [Fact]
    [Trait("AC", "agent-chat.full-text")]
    public void ItsConversation_HasTheWholeText_AndTheLast200LinesOfAnOutput()
    {
        var f = new StageFixture();
        var text = string.Join('\n', Enumerable.Range(1, 5).Select(n => $"sentence {n}"));
        f.Start("a", "implementer", "共用訊息框");
        f.Say("a", text);
        f.Tool("a", "t1", "dotnet test");
        f.Result("a", "t1", string.Join('\n', Enumerable.Range(1, 300).Select(n => $"line {n}")));

        var entries = Run(f, "a").Conversation.Entries;
        Assert.Equal("Please do: 共用訊息框", Assert.IsType<DeveloperMessage>(entries[0]).Text);
        Assert.Equal(text, Assert.IsType<AgentMessage>(entries[1]).Text);
        var tool = Assert.IsType<ToolCallEntry>(entries[2]);
        Assert.Equal(("dotnet test", ToolCallState.Done, true), (tool.Argument, tool.State, tool.IsOutputCut));
        var lines = tool.Output!.Split('\n');
        Assert.Equal((200, "line 101", "line 300"), (lines.Length, lines[0], lines[^1]));
    }

    [Fact]
    [Trait("AC", "agent-chat.full-text")]
    public void WhatTheInnerOneDoes_IsInItsOwnConversationOnly()
    {
        var f = new StageFixture();
        f.Start("OUTER", "general-purpose", "outer");
        f.Start("INNER", "Explore", "inner", parent: "OUTER");
        f.Say("INNER", "inner says");
        f.Say("OUTER", "outer says");

        Assert.Equal(["inner says"], Run(f, "INNER").Conversation.Entries.OfType<AgentMessage>().Select(m => m.Text));
        Assert.Equal(["outer says"], Run(f, "OUTER").Conversation.Entries.OfType<AgentMessage>().Select(m => m.Text));
        Assert.Equal(["INNER"], Run(f, "OUTER").Conversation.Entries.OfType<ToolCallEntry>().Select(t => t.ToolUseId));
        Assert.Empty(f.Lead.Entries.OfType<AgentMessage>());
        Assert.Equal(["OUTER"], f.Lead.Entries.OfType<ToolCallEntry>().Select(t => t.ToolUseId));
    }
}
