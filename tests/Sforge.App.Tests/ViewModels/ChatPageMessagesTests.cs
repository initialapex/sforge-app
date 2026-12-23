using System.Text.Json;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>What the panel sends to the page, and how often (web-thin).</summary>
public sealed class ChatPageMessagesTests
{
    private static JsonElement Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static ChatHarness ShowingA()
    {
        var h = new ChatHarness();
        h.Open(SA, A);
        h.Panel.Show(A);
        h.Page.Posted.Clear();
        return h;
    }

    // The entry messages since the page was cleared, each entry as it was last sent.
    private static List<EntryView> LastSent(ChatHarness h) =>
        [.. h.Page.Posted.OfType<EntryMessage>().Select(m => m.Entry).GroupBy(e => e.Id).Select(g => g.Last())];

    [Fact]
    [Trait("AC", "chat.messages")]
    public void ShowingAWorkspace_SendsOneFullMessage()
    {
        using var h = new ChatHarness();
        h.Open(SA, A);
        h.Say(SA, "one");
        h.Chat(new AssistantText(SA, "**two**"));
        h.Page.Posted.Clear();

        h.Panel.Show(A);

        var message = Assert.IsType<ConversationMessage>(Assert.Single(h.Page.Posted));
        Assert.Equal("working", message.Header.StateKey);
        Assert.Equal([(EntryKind.Me, "one"), (EntryKind.Agent, "**two**")], message.Entries.Select(e => (e.Kind, e.Text)));
    }

    [Fact]
    [Trait("AC", "chat.messages")]
    public void ToolCallAndTurnEnd_AreOneEntryMessageEach()
    {
        using var h = ShowingA();

        h.Chat(new ToolCalled(SA, "t", "Bash", Json("""{"command":"dotnet test"}""")));
        h.Time.Advance(TimeSpan.FromSeconds(1));
        h.Chat(new ToolResult(SA, "t", "all green", false));
        h.EndTurn(SA);

        var entries = h.Page.Posted.OfType<EntryMessage>().Select(m => m.Entry).ToList();
        Assert.Equal(3, entries.Count);
        Assert.Equal(new EntryView(entries[0].Id, EntryKind.Tool, "Bash dotnet test", null, "執行中", EntryTone.Busy, Argument: "dotnet test", IsCommand: true), entries[0]);
        Assert.Equal(new EntryView(entries[0].Id, EntryKind.Tool, "Bash dotnet test", "all green", "完成", EntryTone.Good, Argument: "dotnet test", IsCommand: true), entries[1]);
        Assert.Equal(new EntryView(entries[2].Id, EntryKind.Line, "這一輪結束", At: Now), entries[2]);
        Assert.NotEqual(entries[0].Id, entries[2].Id);
        Assert.DoesNotContain(h.Page.Posted, m => m is ConversationMessage);
    }

    [Fact]
    [Trait("AC", "chat.messages")]
    public void FailedTool_AndFailedSession_SaySo()
    {
        using var h = ShowingA();

        h.Chat(new ToolCalled(SA, "t", "Read", Json("""{"file_path":"a.cs"}""")));
        h.Chat(new ToolResult(SA, "t", "no such file", true));
        h.Hub.Apply(new AgentSessionEnded(SA, false, 1, "boom", Now));
        h.Time.Advance(TimeSpan.FromSeconds(1));

        var shown = LastSent(h);
        Assert.Equal(2, shown.Count);
        Assert.Equal(("Read a.cs", "失敗", (EntryTone?)EntryTone.Bad), (shown[0].Text, shown[0].Result, shown[0].Tone));
        Assert.Equal((EntryKind.Failure, "agent 的工作階段意外結束（exit code 1）。", "boom"), (shown[1].Kind, shown[1].Text, shown[1].Detail));
    }

    [Fact]
    [Trait("AC", "chat.messages")]
    public void BurstOfTextPieces_IsAtMostOneMessageEvery50Ms_AndTheLastHasTheFullText()
    {
        using var h = ShowingA();

        for (var i = 0; i < 100; i++)
        {
            h.Chat(new TextDelta(SA, "x"));
        }

        Assert.InRange(h.Page.Posted.OfType<EntryMessage>().Count(), 0, 1);

        h.Time.Advance(TimeSpan.FromMilliseconds(50));

        Assert.InRange(h.Page.Posted.OfType<EntryMessage>().Count(), 1, 2);
        Assert.Equal(new string('x', 100), h.Page.Posted.OfType<EntryMessage>().Last().Entry.Text);

        h.Time.Advance(TimeSpan.FromSeconds(1));
        Assert.InRange(h.Page.Posted.OfType<EntryMessage>().Count(), 1, 2);
    }

    [Fact]
    [Trait("AC", "chat.messages")]
    public void HeldTextPieces_ArriveBeforeTheEntryThatFollowsThem()
    {
        using var h = ShowingA();

        h.Chat(new TextDelta(SA, "a"));
        h.Chat(new TextDelta(SA, "b"));
        h.Chat(new ToolCalled(SA, "t", "Bash", Json("""{"command":"x"}""")));
        h.Time.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(["ab", "Bash x"], LastSent(h).Select(e => e.Text));
    }

    [Fact]
    [Trait("AC", "chat.messages")]
    public void ChangesOfAnotherWorkspace_AreNotSent()
    {
        using var h = ShowingA();
        h.Open(SB, B);

        h.Say(SB, "to b");
        h.Time.Advance(TimeSpan.FromSeconds(1));
        Assert.DoesNotContain(h.Page.Posted, m => m is EntryMessage or ConversationMessage);

        h.Say(SA, "to a");
        Assert.Equal("to a", Assert.Single(h.Page.Posted.OfType<EntryMessage>()).Entry.Text);
    }

    [Fact]
    [Trait("AC", "chat.messages")]
    public void BeforeTheHandshake_NothingIsSent_AndTheFullMessageFollowsIt()
    {
        using var h = new ChatHarness(connect: false);
        h.Panel.Show(A, ChatFocus.End);
        h.Open(SA, A);
        h.Say(SA, "one");
        Assert.Empty(h.Page.Posted);

        h.Connect();

        var sent = h.Page.Posted.Where(m => m is not InitMessage).ToList();
        Assert.Equal("one", Assert.Single(Assert.IsType<ConversationMessage>(sent[0]).Entries).Text);
        Assert.Equal([new FocusMessage(ChatFocus.End)], sent.Skip(1));
    }

    [Fact]
    [Trait("AC", "chat.messages")]
    public void PageMessages_HaveTheAgreedWireNames_AndBadOnesAreDropped()
    {
        Assert.Equal(new SendMessage("w", "hi", true), BridgeSerializer.Parse("""{"type":"send","workspaceId":"w","text":"hi","confirmed":true}"""));
        Assert.Equal(new StopTurnMessage("w"), BridgeSerializer.Parse("""{"type":"stop","workspaceId":"w"}"""));
        Assert.Equal(new AnswerMessage("p", false, "no"), BridgeSerializer.Parse("""{"type":"answer","requestId":"p","allow":false,"reason":"no"}"""));
        Assert.Equal(new OpenLinkMessage("https://x.y"), BridgeSerializer.Parse("""{"type":"open-link","url":"https://x.y"}"""));
        Assert.Null(BridgeSerializer.Parse("""{"type":"send","workspaceId":"w"}"""));
        Assert.Null(BridgeSerializer.Parse("""{"type":"no-such-message"}"""));

        // A message for a workspace that is not shown, or of a kind only the app sends, does nothing.
        using var h = ShowingA();
        h.Page.Receive(new SendMessage(B, "not shown"));
        h.Page.Receive(new FocusMessage(ChatFocus.End));
        Assert.Empty(h.Conversations.Sent);
        h.Page.Receive(new SendMessage(A, "shown"));
        Assert.Equal([(A, "shown")], h.Conversations.Sent);
    }

    [Fact]
    [Trait("AC", "chat.messages")]
    public void Link_GoesToTheBrowser()
    {
        using var h = ShowingA();

        h.Page.Receive(new OpenLinkMessage("https://example.com/a"));

        Assert.Equal(["https://example.com/a"], h.Links.Opened);
    }

    // The lead's Agent call toolu_A ("Child probe") and its result, as in thread.subagent-fold.
    private static void AgentLaunched(ChatHarness h)
    {
        h.Chat(new ToolCalled(SA, "toolu_A", "Agent", Json("""{"description":"Child probe","subagent_type":"general-purpose","prompt":"Run echo x."}""")));
        h.Chat(new ToolResult(SA, "toolu_A", "Async agent launched successfully.", false));
    }

    [Fact]
    [Trait("AC", "thread.subagent-detail")]
    public void AgentEntry_ListsItsSteps_AboveItsOwnOutput()
    {
        using var h = ShowingA();
        AgentLaunched(h);
        h.Chat(new ToolCalled(SA, "toolu_B", "Bash", Json("""{"command":"echo x"}""")) { ParentToolUseId = "toolu_A" });
        h.Chat(new ToolResult(SA, "toolu_B", "x", false) { ParentToolUseId = "toolu_A" });
        h.Chat(new AssistantText(SA, "done") { ParentToolUseId = "toolu_A" });

        // Only the Agent entry's view is checked here; that the steps add no entries is thread.subagent-fold.
        var agent = Assert.Single(LastSent(h), e => e.Text.StartsWith("Agent ", StringComparison.Ordinal));
        Assert.Equal((EntryKind.Tool, "Agent Child probe", "完成", EntryTone.Good), (agent.Kind, agent.Text, agent.Result, agent.Tone));
        var lines = agent.Detail!.Split('\n');
        var bash = Array.IndexOf(lines, "Bash echo x · 完成");
        var text = Array.IndexOf(lines, "done");
        var output = Array.IndexOf(lines, "Async agent launched successfully.");
        Assert.True(bash >= 0, $"No step line 'Bash echo x · 完成' in: {agent.Detail}");
        Assert.True(text > bash, $"The text step 'done' does not follow the Bash step in: {agent.Detail}");
        Assert.True(output > text, $"The call's own output does not follow the steps in: {agent.Detail}");
    }

    [Fact]
    [Trait("AC", "thread.subagent-detail")]
    public void AgentEntryWithoutSteps_IsAsBefore()
    {
        using var h = ShowingA();
        AgentLaunched(h);

        var agent = Assert.Single(LastSent(h));
        Assert.Equal(
            new EntryView(agent.Id, EntryKind.Tool, "Agent Child probe", "Async agent launched successfully.", "完成", EntryTone.Good, Argument: "Child probe"),
            agent);
    }
}
