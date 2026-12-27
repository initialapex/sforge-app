using Sforge.App.Core.Bridge;

namespace Sforge.App.Core.Tests.Bridge;

/// <summary>What the chat page and the app say to each other about an agent's conversation.</summary>
public class AgentMessagesTests
{
    [Fact]
    public void ThePage_AsksForAnAgent_AndLeavesIt()
    {
        Assert.Equal(new ShowAgentMessage("toolu_1"), BridgeSerializer.Parse("""{"type":"show-agent","agentId":"toolu_1"}"""));
        Assert.Equal(new LeaveAgentMessage(), BridgeSerializer.Parse("""{"type":"leave-agent"}"""));
    }

    [Fact]
    public void ARowOfAnAgent_CarriesItsLink()
    {
        var sent = new EntryMessage(new EntryView(3, EntryKind.Tool, "x") { Agent = new AgentLinkView("toolu_1", "看對話") });

        var json = BridgeSerializer.Serialize(sent);

        Assert.Contains("\"agent\":{\"id\":\"toolu_1\",\"linkText\":", json, StringComparison.Ordinal);
        Assert.Equal(sent.Entry.Agent, Assert.IsType<EntryMessage>(BridgeSerializer.Parse(json)).Entry.Agent);
    }
}
