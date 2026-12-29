using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The words of the stage for what only real agents do (real-agent-texts and stage-without-app-lead decisions).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageRealAgentTests
{
    private static string OneLine(AppBench b, string id) => string.Join(' ', b.Text(id).Split('\n'));

    private static StageFigureViewModel Figure(AppBench b, string id) => Assert.Single(b.Figures, f => f.Id == id);

    [Fact]
    [Trait("AC", "stage.behind-need")]
    public void ACommandThatRunsAlone_SaysForHowLong() => Run((b, s) =>
    {
        s.Command("c", "dotnet test");
        s.AskTwo();
        s.Pass(3);

        Assert.Equal("進行中 背景指令 dotnet test 執行中 已 3 分鐘 看輸出", OneLine(b, "status-also"));
    });

    [Fact]
    [Trait("AC", "stage.list")]
    public void WhatAnAgentHandedBack_IsInItsBubble_ItsRow_AndTheChat() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Say("a", "First I look around.");
        s.Hear(new ToolCalled(s.Session, "h", "SubagentHandback", AgentTalk.Json(new { message = "All three fixed." })) { ParentToolUseId = "a" });
        Assert.Equal("All three fixed.", Figure(b, "a").Speech);
        Assert.Contains("最後說：All three fixed", Figure(b, "a").SpokenName, StringComparison.Ordinal);

        s.End("a");
        s.ShowChat();
        Assert.Equal("implementer one 結束：「All three fixed.」", Assert.Single(b.RightChat.Entries, e => e.Agent?.Id == "a").Text);
        b.Click("DetailShowContent");
        s.Start("b", "implementer", "two");
        b.Click("status-agents");
        Assert.Contains("「All three fixed.」", b.Text("agent-a"), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "stage.list")]
    public void TheResultOfAnEndedAgent_IsItsFirstSentence_AndABubbleItsLast() => Run((b, s) =>
    {
        const string text = "# Report\n\nAll three fixed.\n\nNote: one file was left out.";
        s.Start("a", "implementer", "one");
        s.Say("a", text);
        Assert.Equal("Note: one file was left out.", Figure(b, "a").Speech);

        s.End("a");
        s.ShowChat();
        Assert.Equal("implementer one 結束：「All three fixed.」", Assert.Single(b.RightChat.Entries, e => e.Agent?.Id == "a").Text);
        s.Start("b", "implementer", "two");
        b.Click("status-agents");
        Assert.Contains("「All three fixed.」", b.Text("agent-a"), StringComparison.Ordinal);
        Assert.Contains("最後說：All three fixed，", b.NameOf("agent-a"), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "stage.list")]
    public void AnEndedRowWithoutAText_SaysThatItIsDone() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Command("c", "dotnet test");
        s.End("a");
        s.End("c");
        b.Click("status-agents");

        Assert.All((string[])["agent-a", "agent-c"], id => Assert.Contains("完成", b.Text(id), StringComparison.Ordinal));
    });

    [Fact]
    [Trait("AC", "stage.result")]
    public void TheResultOfAFailedAgent_HasASpaceAfterALatinTask() => Run((b, s) =>
    {
        s.Start("f", "general-purpose", "Nest inner");
        s.End("f", "failed");

        Assert.Contains("general-purpose Nest inner 失敗", b.Text("status-result"), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "stage.figure-looks")]
    public void TheLead_BehindAForegroundAgent_WaitsForIt() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one", background: false);
        Assert.Equal((FigureLook.Idle, "等 agent"), (Figure(b, "lead").Look, Figure(b, "lead").Sub));

        s.End("a");
        Assert.Equal((FigureLook.Work, "處理中"), (Figure(b, "lead").Look, Figure(b, "lead").Sub));
    });

    // ---------- without a lead of the app ----------

    private static void WithoutLead(Action<AppBench> test, params ListedSession[] sessions) => AppBench.Alone(
        b => b.Put(AppBench.A, new BenchWork(Id) { Sessions = sessions }),
        b =>
        {
            b.Click("NavWorkspaces");
            b.Click("WorkspaceOpen-" + Id);
            b.WaitFor("DetailHeader");
            test(b);
        });

    private static void List(AppBench b, params ListedSession[] sessions) => b.Put(AppBench.A, new BenchWork(Id) { Sessions = sessions });

    [Fact]
    [Trait("AC", "stage.appears")]
    public void WhenAllAgentsEnded_TheTerminalsLeadStaysOnTheStage() => WithoutLead(
        b =>
        {
            Assert.True(b.Shows("agent-" + Ui));

            List(b, Listed(Ui, "ui-ux", AgentActivity.Idle), Listed(Term, "lead", AgentActivity.Idle));

            Assert.True(b.Shows("status-stage"));
            Assert.True(b.Shows("status-figures"));
            Assert.False(b.Shows("agent-" + Ui));
            var lead = Figure(b, Term);
            Assert.Equal((FigureLook.Idle, "閒置", "終端機"), (lead.Look, lead.Sub, lead.Source));
        },
        Listed(Ui, "ui-ux", AgentActivity.Running),
        Listed(Term, "lead", AgentActivity.Running));

    [Fact]
    [Trait("AC", "stage.appears")]
    public void WhenAllAgentsEnded_AndNoLeadIsThere_TheStageStaysEmpty() => WithoutLead(
        b =>
        {
            List(b, Listed(Ui, "ui-ux", AgentActivity.Idle));

            Assert.True(b.Shows("status-stage"));
            Assert.Empty(b.Figures);
        },
        Listed(Ui, "ui-ux", AgentActivity.Running));
}
