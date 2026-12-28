using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>停止 of the lead's turn stands beside 送出 in 對話 of a workspace (turn-stop-place).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class ChatStopPlaceTests
{
    [Fact]
    [Trait("AC", "chat.stop-turn")]
    public void WhileTheLeadWorks_StopIsBesideSend() => Run(
        (b, s) =>
        {
            s.ShowChat();
            var (stop, send) = (b.Place("chat-stop"), b.Place("chat-send"));
            Assert.Equal("停止", b.Text("chat-stop"));
            Assert.InRange(Math.Abs(stop.Top + (stop.Height / 2) - send.Top - (send.Height / 2)), 0, 4);
            Assert.True(Math.Min(Math.Abs(stop.Right - send.Left), Math.Abs(send.Right - stop.Left)) <= 16);

            // The row above the conversation that had it is gone.
            Assert.False(b.RightChat.Header!.CanStop);

            b.Click("chat-stop");
            Assert.Equal(1, b.Claudes[0].Interrupts);

            s.EndTurn();
            Assert.False(b.Shows("chat-stop"));
            Assert.True(b.Shows("chat-send"));
        },
        hasClaude: true);

    [Fact]
    [Trait("AC", "chat.stop-turn")]
    public void InTheConversationOfAnAgent_ThereIsNone() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.ShowChat();
        Assert.True(b.Shows("chat-stop"));

        b.Click("agent-a");
        b.WaitFor("agent-readonly");

        Assert.False(b.Shows("chat-stop"));
    });

    [Fact]
    [Trait("AC", "chat.stop-turn")]
    public void TheChatsPage_IsAsBefore() => Run((b, s) =>
    {
        s.ShowChat();
        Assert.True(b.Shows("chat-stop"));

        var chat = b.Chat(AppBench.A, "Hello");
        b.Click("NavChat");
        b.Click($"ChatRow-{chat:D}");
        AppBench.Until(() => b.ChatsPage.Header is { CanStop: true }, "停止 in the head of the chats page");
        Assert.False(b.Shows("chat-stop"));
    });
}
