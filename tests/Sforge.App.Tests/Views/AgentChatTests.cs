using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The read-only conversation of an agent, in the place of the lead's.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class AgentChatTests
{
    // The whole of what the page shows: texts, details and results.
    private static string Shown(AppBench b) => string.Join('\n', b.RightChat.Entries.SelectMany(e => (string?[])[e.Text, e.Detail, e.Result]).Where(t => t is not null));

    private static List<BridgeMessage> Contents(StageScene s, int since) => [.. s.Posted(since).Where(m => m is EntryMessage or ConversationMessage)];

    private static void Work(StageScene s)
    {
        s.Start("a", "implementer", "共用訊息框");
        s.Say("a", "The height follows the text.");
        s.Tool("a", "t1", "dotnet build");
        s.Result("a", "t1", "Build succeeded.");
    }

    private static void IsTheAgents(AppBench b)
    {
        b.WaitForRightChat("The height follows the text.");
        Assert.Contains("Please do: 共用訊息框", Shown(b), StringComparison.Ordinal);
        Assert.Contains("dotnet build", Shown(b), StringComparison.Ordinal);
        Assert.Contains("Build succeeded.", Shown(b), StringComparison.Ordinal);
        Assert.DoesNotContain(AppBench.TalkOf(AppBench.A, Id), Shown(b), StringComparison.Ordinal);
        Assert.Contains("唯讀：implementer · 共用訊息框", b.Text("agent-readonly"), StringComparison.Ordinal);
        Assert.Equal("回到 lead", b.Text("agent-back").Split('\n')[0]);
        Assert.False(b.Shows("chat-composer"));
    }

    private static void GoBack(AppBench b)
    {
        b.Click("agent-back");
        b.WaitForRightChat(AppBench.TalkOf(AppBench.A, Id));
        Assert.False(b.Shows("agent-readonly"));
        Assert.True(b.Shows("chat-composer"));
    }

    [Fact]
    [Trait("AC", "agent-chat.open")]
    public void EveryWayIn_ShowsTheConversationOfTheAgent() => Run((b, s) =>
    {
        Work(s);

        // The list needs a second one.
        s.Start("x", "Explore", "找用法");
        s.End("x");

        b.Click("agent-a");
        IsTheAgents(b);
        GoBack(b);

        b.Click("status-agents");
        b.Click("agent-a");
        IsTheAgents(b);
        GoBack(b);
        if (b.Text("status-agents") == "收起清單")
        {
            b.Click("status-agents");
        }

        var row = Assert.Single(b.RightChat.Entries, e => e.Agent?.Id == "a");
        Assert.Equal(new AgentLinkView("a", "看對話"), row.Agent);
        Assert.Contains("已交給 implementer：共用訊息框", row.Text, StringComparison.Ordinal);
        b.FromRightChat(new ShowAgentMessage("a"));
        IsTheAgents(b);
        b.FromRightChat(new LeaveAgentMessage());
        b.WaitForRightChat(AppBench.TalkOf(AppBench.A, Id));

        s.AskTwo();
        b.Click("status-also-show");
        IsTheAgents(b);
    });

    [Fact]
    [Trait("AC", "agent-chat.open")]
    public void WhatTheDeveloperBegan_IsStillThereAfterwards() => Run((b, s) =>
    {
        Work(s);
        s.ShowChat();
        b.Type("chat-composer", "half a sen");

        b.Click("agent-a");
        IsTheAgents(b);
        GoBack(b);

        Assert.Equal("half a sen", b.Typed("chat-composer"));
    });

    [Fact]
    [Trait("AC", "agent-chat.stream")]
    public void OnlyWhatTheShownAgentDoes_ReachesThePage() => Run((b, s) =>
    {
        Work(s);
        s.Start("b", "verifier", "驗收案例");
        b.Click("agent-a");
        IsTheAgents(b);
        s.Tool("a", "t2", "dotnet test");

        var before = b.RightPosted.Count;
        s.Result("a", "t2", "24 passed");
        Assert.Contains("24 passed", ((EntryMessage)Assert.Single(Contents(s, before))).Entry.Detail ?? string.Empty, StringComparison.Ordinal);

        before = b.RightPosted.Count;
        s.Say("b", "Case 1 passed.");
        s.Say("b", "Case 2 passed.");
        s.Say(null, "I wait for both.");
        Assert.Empty(Contents(s, before));

        b.Click("agent-b");
        b.WaitForRightChat("Case 2 passed.");
        Assert.Contains("Case 1 passed.", string.Join('\n', Assert.IsType<ConversationMessage>(Assert.Single(Contents(s, before))).Entries.Select(e => e.Text)), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "agent-chat.command")]
    public void ABackgroundCommand_ShowsItsOutput_AsItGrows() => Run((b, s) =>
    {
        const string Path = @"C:\tasks\c.output";
        b.Outputs.Files[Path] = new CommandOutput("building", false);
        s.Command("c", "dotnet test", Path);

        b.Click("agent-c");
        b.WaitFor("agent-readonly");
        AppBench.Until(() => Shown(b).Contains("building", StringComparison.Ordinal), "The output");
        Assert.Contains("唯讀：背景指令 · dotnet test", b.Text("agent-readonly"), StringComparison.Ordinal);

        b.Outputs.Files[Path] = new CommandOutput("building\n24 passed", false);
        b.Pass(TimeSpan.FromSeconds(0.5));
        AppBench.Until(() => Shown(b).Contains("24 passed", StringComparison.Ordinal), "The new line of the output");

        b.Outputs.Files.Clear();
        b.Pass(TimeSpan.FromSeconds(0.5));
        AppBench.Until(() => Shown(b).Contains("輸出已被 Claude Code 清掉", StringComparison.Ordinal), "The word about the deleted output");

        b.Click("agent-back");
        b.WaitForRightChat(AppBench.TalkOf(AppBench.A, Id));
        Assert.Equal(new AgentLinkView("c", "看輸出"), Assert.Single(b.RightChat.Entries, e => e.Agent is not null).Agent);
    });

    [Fact]
    [Trait("AC", "roles.chat")]
    public void ARoleOfTheMeetingRoom_CanBeRead_AndANewLineIsOneEntry() => Run(
        (b, s) =>
        {
            AppBench.Until(() => b.Hub.State.ReadTranscripts.ContainsKey(Ui), "The first read");
            b.Click("agent-" + Ui);
            b.WaitForRightChat("The buttons wrap.");
            Assert.Contains("唯讀：ui-ux · mockup v5", b.Text("agent-readonly"), StringComparison.Ordinal);

            var before = b.RightPosted.Count;
            b.Transcripts.Add(Ui, Wrote(new AssistantText(Guid.Parse(Ui), "Now they do not.")));
            b.Pass(TimeSpan.FromSeconds(0.5));
            b.WaitForRightChat("Now they do not.");
            Assert.IsType<EntryMessage>(Assert.Single(Contents(s, before)));
        },
        new BenchWork(Id) { Sessions = [Listed(Ui, "ui-ux", AgentActivity.Running)] },
        before: b =>
        {
            b.Transcripts.Add(Ui, Wrote(new UserText(Guid.Parse(Ui), "mockup v5")), Wrote(new AssistantText(Guid.Parse(Ui), "The buttons wrap.")));
            b.Pass(TimeSpan.FromSeconds(5));
        });
}
