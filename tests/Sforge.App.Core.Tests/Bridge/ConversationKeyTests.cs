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
        Assert.Equal(new SendMessage("w", "hi", true), BridgeSerializer.Parse("""{"type":"send","workspaceId":"w","text":"hi","confirmed":true}"""));
        Assert.Equal(new StopTurnMessage("w"), BridgeSerializer.Parse("""{"type":"stop","workspaceId":"w"}"""));
        Assert.Equal(
            new SendMessage("w", "hi", false, null),
            BridgeSerializer.Parse("""{"type":"send","workspaceId":"w","text":"hi","confirmed":false,"conversation":null}"""));
    }

    [Fact]
    public void AChatsMessages_CarryItsKey_WithoutAWorkspace()
    {
        Assert.Equal(
            new SendMessage(null, "look at X", false, "chat-1"),
            BridgeSerializer.Parse("""{"type":"send","workspaceId":null,"text":"look at X","confirmed":false,"conversation":"chat-1"}"""));
        Assert.Equal(new StopTurnMessage(null, "chat-1"), BridgeSerializer.Parse("""{"type":"stop","workspaceId":null,"conversation":"chat-1"}"""));

        Assert.Equal(
            """{"type":"send-result","workspaceId":null,"sent":true,"conversation":"chat-1"}""",
            BridgeSerializer.Serialize(new SendResultMessage(null, true, "chat-1")));
    }

    [Fact]
    public void ASendWithoutItsWorkspaceField_IsDropped()
    {
        Assert.Null(BridgeSerializer.Parse("""{"type":"send","text":"hi","confirmed":false}"""));
    }

    [Fact]
    public void ThePagesOwnMessages_HaveTheirWireNames()
    {
        Assert.Equal(new DraftMessage("look"), BridgeSerializer.Parse("""{"type":"draft","text":"look"}"""));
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
            new ComposerView(true, "p", "送出", Hint: "h"),
            "chat-1",
            new ChatPageView(IsChat: true, Workspace: new OpenedWorkspaceView("20261216-x", "Make X", "20261216-x · feat · spec", true, 3)));

        var json = BridgeSerializer.Serialize(new HeaderMessage(header));

        Assert.Contains(""""conversation":"chat-1","page":{"isNew":false,"isChat":true,"workspace":{"id":"20261216-x","title":"Make X","detail":"20261216-x · feat · spec","isNew":true,"afterEntry":3},"canRetry":false,"isReadOnly":false}"""", Unescape(json), StringComparison.Ordinal);
        Assert.Contains(""""hint":"h"""", json, StringComparison.Ordinal);
    }

    // The serializer escapes non-ASCII text; the page reads it the same either way.
    private static string Unescape(string json) => System.Text.RegularExpressions.Regex.Unescape(json);
}
