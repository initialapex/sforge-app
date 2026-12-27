using Sforge.App.Core.Bridge;

namespace Sforge.App.Core.Tests.Bridge;

/// <summary>
/// The conversation key of the chat page's messages: the 對話 page names a chat by it, the chat panel's messages
/// without it read as before (the workspace is the key).
/// </summary>
public class ConversationKeyTests
{
    [Fact]
    public void ThePanelsMessages_WithoutAKey_ReadAsBefore()
    {
        Assert.Equal(new StopTurnMessage("w"), BridgeSerializer.Parse("""{"type":"stop","workspaceId":"w"}"""));
    }

    [Fact]
    public void AChatsMessages_CarryItsKey_WithoutAWorkspace()
    {
        Assert.Equal(new StopTurnMessage(null, "chat-1"), BridgeSerializer.Parse("""{"type":"stop","workspaceId":null,"conversation":"chat-1"}"""));
    }

    [Fact]
    public void AStopWithoutItsWorkspaceField_IsDropped()
    {
        Assert.Null(BridgeSerializer.Parse("""{"type":"stop"}"""));
    }

    [Fact]
    public void ThePagesOwnMessages_HaveTheirWireNames()
    {
        Assert.Equal(new FocusBoxMessage(), BridgeSerializer.Parse("""{"type":"focus-box"}"""));
        Assert.Equal(new RetryMessage("chat-1"), BridgeSerializer.Parse("""{"type":"retry","conversation":"chat-1"}"""));
        Assert.Equal(new DismissFailureMessage("chat-1"), BridgeSerializer.Parse("""{"type":"dismiss-failure","conversation":"chat-1"}"""));
        Assert.Equal(new NewChatMessage(), BridgeSerializer.Parse("""{"type":"new-chat"}"""));
        Assert.Equal(new OpenWorkspaceMessage("20261216-x"), BridgeSerializer.Parse("""{"type":"open-workspace","workspaceId":"20261216-x"}"""));
        Assert.Null(BridgeSerializer.Parse("""{"type":"retry"}"""));
        Assert.Null(BridgeSerializer.Parse("""{"type":"dismiss-failure"}"""));
        Assert.Null(BridgeSerializer.Parse("""{"type":"open-workspace"}"""));
    }

    [Fact]
    public void TheHeadOfAChat_CarriesTheKeyAndWhatOnlyThePageShows()
    {
        var header = new HeaderView(
            "20261216-x",
            "make X",
            "working",
            "執行中",
            true,
            null,
            "chat-1",
            new ChatPageView(IsChat: true, Workspace: new OpenedWorkspaceView("20261216-x", "Make X", "20261216-x · feat · spec", true, 3)));

        var json = BridgeSerializer.Serialize(new HeaderMessage(header));

        Assert.Contains(""""conversation":"chat-1","page":{"isNew":false,"isChat":true,"workspace":{"id":"20261216-x","title":"Make X","detail":"20261216-x · feat · spec","isNew":true,"afterEntry":3},"canRetry":false,"isReadOnly":false}"""", Unescape(json), StringComparison.Ordinal);
    }

    // The serializer escapes non-ASCII text; the page reads it the same either way.
    private static string Unescape(string json) => System.Text.RegularExpressions.Regex.Unescape(json);
}
