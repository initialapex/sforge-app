using System.Windows.Automation;
using System.Windows.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The conversation of an agent and the panel of a quiet one, beyond their acceptance cases.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class AgentViewTests
{
    private static ListedSession[] Listed(params string[] ids) =>
        [.. ids.Select(id => StageScene.Listed(id, id == Term ? "lead" : "ui-ux", AgentActivity.Running))];

    private static void Began(AppBench b, string id, string task) => b.Hub.Apply(
        new TranscriptRead(id, new TranscriptPart([Wrote(new UserText(Guid.Parse(id), task))], true, false), AppBench.Now));

    private static bool IsMarked(AppBench b, string id) => AutomationProperties.GetItemStatus(b["agent-" + id]) == "目前顯示";

    private static EntryView RowOf(AppBench b, string id) => Assert.Single(b.RightChat.Entries, e => e.Agent?.Id == id);

    // ---------- the conversation ----------

    [Fact]
    public void TheOpenAgent_IsMarked_AndStaysOpenOverALookAtTheContent() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        Assert.True(IsMarked(b, "lead"));

        b.Click("agent-a");
        b.WaitFor("agent-readonly");
        Assert.True(IsMarked(b, "a") && !IsMarked(b, "lead"));

        b.Click("DetailShowContent");
        b.Shortcut(Key.Escape);
        b.Click("DetailShowChat");
        Assert.True(b.Shows("agent-readonly"));

        b.Click("agent-lead");
        Assert.False(b.Shows("agent-readonly"));
        Assert.True(IsMarked(b, "lead") && !IsMarked(b, "a"));
    });

    [Fact]
    public void WhatAnAgentWasTold_NamesWhoTold_AndItsOwnAgentsHaveRows() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Start("i", "Explore", "look", parent: "a");

        b.Click("agent-a");
        b.WaitForRightChat("Please do: one");
        Assert.Equal("lead 交辦", b.RightChat.Entries[0].SenderText);
        Assert.True(b.RightChat.Header!.Page!.IsAgent);
        b.FromRightChat(new ShowAgentMessage("i"));
        b.WaitForRightChat("Please do: look");
        Assert.Equal("implementer 交辦", b.RightChat.Entries[0].SenderText);
    });

    [Fact]
    public void TheRow_SaysHowTheAgentEnded() => Run((b, s) =>
    {
        foreach (var id in (string[])["a", "b", "c", "d"])
        {
            s.Start(id, "sforge:implementer", "task " + id);
        }

        s.Command("e", "dotnet test");
        s.ShowChat();
        Assert.Equal(("已交給 implementer：task a", EntryTone.Busy, "implementer"), (RowOf(b, "a").Text, RowOf(b, "a").Tone, RowOf(b, "a").AgentName));
        Assert.Equal("開始 背景指令：dotnet test", RowOf(b, "e").Text);

        s.Say("a", "## Report\n\nAll **done**.");
        s.End("a");
        s.End("b", "failed");
        s.End("c", "killed");
        b.Hub.Apply(new AgentStoppedByDeveloper(s.Session, "d", b.Time.GetUtcNow()));
        s.End("e");

        Assert.Equal("implementer task a 結束：「All done.」", RowOf(b, "a").Text);
        Assert.Equal(("implementer task b　失敗", EntryTone.Bad), (RowOf(b, "b").Text, RowOf(b, "b").Tone));
        Assert.Equal("implementer task c　已停止", RowOf(b, "c").Text);
        Assert.Equal("implementer task d　你停止了，做到一半的檔案還在。", RowOf(b, "d").Text);
        Assert.Equal("背景指令 dotnet test　完成", RowOf(b, "e").Text);
    });

    [Fact]
    public void ACutConversation_SaysSo_AndOneReadAgainIsShownWhole() => Run(
        (b, _) =>
        {
            var id = Guid.Parse(Ui);
            void Read(bool isFromStart, bool isCut, params string[] texts)
            {
                b.Hub.Apply(new TranscriptRead(Ui, new TranscriptPart([.. texts.Select(t => Wrote(new AssistantText(id, t)))], isFromStart, isCut), AppBench.Now));
                ViewHost.Drain();
            }

            Read(true, true, "one", "two");
            b.Click("agent-" + Ui);
            b.WaitForRightChat("two");
            Assert.Equal(["更早的內容沒有顯示", "one", "two"], b.RightChat.Entries.Select(e => e.Text));

            Read(true, false, "three");
            Assert.Equal(["three"], b.RightChat.Entries.Select(e => e.Text));
        },
        new BenchWork(Id) { Sessions = Listed(Ui) });

    [Fact]
    public void ARole_IsReadOften_OnlyWhileItsConversationShows() => Run(
        (b, _) =>
        {
            void Add(string text) => b.Transcripts.Add(Ui, Wrote(new AssistantText(Guid.Parse(Ui), text)));
            b.Click("agent-" + Ui);
            Add("while open");
            b.Pass(TimeSpan.FromSeconds(0.5));
            b.WaitForRightChat("while open");

            b.Click("DetailShowContent");
            Add("while away");
            b.Pass(TimeSpan.FromSeconds(1));
            Assert.DoesNotContain("while away", string.Join('\n', b.Hub.State.ReadTranscripts[Ui].Entries.OfType<AgentMessage>().Select(m => m.Text)), StringComparison.Ordinal);
        },
        new BenchWork(Id) { Sessions = Listed(Ui) },
        before: b =>
        {
            Began(b, Ui, "mockup v5");
            b.Transcripts.Add(Ui, Wrote(new UserText(Guid.Parse(Ui), "mockup v5")));
        });

    // ---------- the panel ----------

    [Fact]
    public void ThePanel_GivesTheFocusBack_AndGoesWhenTheAgentDoesSomething() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Pass(12);
        b.Click("agent-a");
        Assert.Equal("agent-actions-show", AppBench.Focused);

        b.Shortcut(Key.Escape);
        Assert.False(b.Shows("agent-actions"));
        Assert.Equal("agent-a", AppBench.Focused);

        b.Click("agent-a");
        s.Say("a", "Here again.");
        Assert.False(b.Shows("agent-actions"));

        s.Pass(12);
        b.Click("agent-a");
        b.Click("DetailTitle");
        Assert.False(b.Shows("agent-actions"));

        b.Click("agent-a");
        b.Click("NavIssues");
        b.Click("NavWorkspaces");
        Assert.False(b.Shows("agent-actions"));
    });

    [Fact]
    public void TheOpenConversationOfAQuietAgent_DoesNotOpenThePanel_AndTheLeadIsShownOnceItWasAsked() => Run(
        (b, s) =>
        {
            s.Start("a", "implementer", "one");
            s.Start("b", "implementer", "two");
            s.Pass(12);
            b.Click("agent-a");
            b.Click("agent-actions-show");
            b.Click("agent-a");
            Assert.False(b.Shows("agent-actions"));

            b.Click("agent-b");
            b.Click("agent-actions-lead");
            AppBench.Until(() => b.Claudes[0].Sent.Count == 2, "The message to the lead");
            Assert.False(b.Shows("agent-readonly"));
        },
        hasClaude: true);

    // As quiet.panel and quiet.stop-role, whose bench sends its first message beside a running session: the app asks then.
    [Fact]
    public void ATerminalsLead_AndARole_WhileTheAppsLeadWorks() => Run(
        (b, s) =>
        {
            s.Put(new BenchWork(Id) { Sessions = Listed(Ui, Term) });
            Began(b, Ui, "mockup v5");
            Began(b, Term, "更新操作手冊");
            s.Pass(12);

            b.Click("agent-" + Term);
            Assert.Equal((true, false, false), (b.Shows("agent-actions-show"), b.Shows("agent-actions-lead"), b.Shows("agent-actions-stop")));
            Assert.Contains("要停止，請回到那個終端機。", b.Text("agent-actions"), StringComparison.Ordinal);
            b.Shortcut(Key.Escape);

            b.Click("agent-" + Ui);
            Assert.Equal((true, true, true), (b.Shows("agent-actions-show"), b.Shows("agent-actions-lead"), b.Shows("agent-actions-stop")));
            b.Click("agent-actions-stop");
            Assert.Contains("app 會告訴 lead 是你停的。", b.Text("agent-actions"), StringComparison.Ordinal);
            Assert.DoesNotContain("終端機", b.Text("agent-actions"), StringComparison.Ordinal);

            b.Click("agent-stop-yes");
            AppBench.Until(() => b.Claudes[0].Sent.Count == 2, "The message to the lead");
            Assert.Equal([Ui], b.Roles.Stopped);
            Assert.Contains("ui-ux", b.Claudes[0].Sent[1], StringComparison.Ordinal);
            Assert.False(b.Shows("agent-" + Ui));
            Assert.False(b.Shows("agent-actions"));
        },
        hasClaude: true);

    // ---------- 停止 ----------

    // As chat.stop-turn, whose chats page still shows the new chat: the row of the chat opens it.
    [Fact]
    public void TheChatsPage_KeepsStopInItsHead() => Run((b, s) =>
    {
        s.ShowChat();
        var chat = b.Chat(AppBench.A, "Hello");
        b.Click("NavChat");
        b.Click($"ChatRow-{chat:D}");

        AppBench.Until(() => b.ChatsPage.Header is { CanStop: true }, "停止 in the head of the chats page");
        Assert.False(b.Shows("chat-stop"));
    });
}
