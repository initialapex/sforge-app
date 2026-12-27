using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>How every figure looks and what it says, as figures() of the accepted mockup has it (figure-states).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageFigureTests
{
    private static StageFigureViewModel Figure(AppBench b, string id) => Assert.Single(b.Figures, f => f.Id == id);

    private static void Looks(AppBench b, string id, FigureLook look, string? chip) =>
        Assert.Equal((id, look, chip), (id, Figure(b, id).Look, Figure(b, id).Chip));

    [Fact]
    [Trait("AC", "stage.figure-looks")]
    public void Agents_Work_Wait_GoQuiet_AndAsk() => Run((b, s) =>
    {
        s.Start("a", "sforge:implementer", "核心訊息");
        s.Start("w", "implementer", "共用訊息框");
        s.Command("c", "dotnet test");
        Looks(b, "a", FigureLook.Work, null);
        Looks(b, "c", FigureLook.Command, null);
        Assert.Equal(("implementer", "核心訊息"), (Figure(b, "a").Name, Figure(b, "a").Sub));
        Assert.Equal(("背景指令", "dotnet test"), (Figure(b, "c").Name, Figure(b, "c").Sub));

        s.Pass(9);
        s.Wait("w", "dotnet test");
        s.Pass(3);
        Looks(b, "w", FigureLook.Wait, "⧗ 等指令 3 分");
        Looks(b, "a", FigureLook.Stale, "◷ 沒動靜 12 分");
        Looks(b, "c", FigureLook.Command, null);
        Assert.Contains("◷ 沒動靜 12 分", b.Text("agent-a"), StringComparison.Ordinal);

        s.AskPermission("a");
        Looks(b, "a", FigureLook.Need, "◆ 等你允許");
    });

    [Fact]
    [Trait("AC", "stage.figure-looks")]
    public void TheLead_WorksItself_WaitsForAnswers_AndAsks() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.End("a");
        Looks(b, "lead", FigureLook.Work, null);
        Assert.Equal("處理中", Figure(b, "lead").Sub);

        s.Start("b", "implementer", "two");
        s.EndTurn();
        Looks(b, "lead", FigureLook.Idle, null);
        Assert.Equal("等 agent", Figure(b, "lead").Sub);

        s.End("b");
        s.Command("c", "dotnet test");
        s.EndTurn();
        s.Pass(3);
        Looks(b, "lead", FigureLook.Wait, "⧗ 等指令 3 分");

        s.AskTwo();
        Looks(b, "lead", FigureLook.Need, "◆ 等你回答");
    });

    [Fact]
    [Trait("AC", "stage.figure-looks")]
    public void TheLead_StoppedOrGone() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.End("a");
        s.Stop("Not yet.");
        Looks(b, "lead", FigureLook.Stopped, "‖ 停下來了");

        s.Crash();
        Looks(b, "lead", FigureLook.Gone, "✕ 異常結束");
    });

    [Fact]
    [Trait("AC", "stage.figure-looks")]
    public void TheLead_SleepsAtTheLimit_AndHasTeaWhenItIsDone() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.End("a");
        s.Limit();
        Looks(b, "lead", FigureLook.Sit | FigureLook.Sleep | FigureLook.Shut, "‖ 13:30 重置");

        b.Hub.Apply(new MessageSent(s.Session, "go on", b.Time.GetUtcNow()));
        s.EndTurn();
        s.Put(new BenchWork(Id, "pr") { IsMerged = true });
        Looks(b, "lead", FigureLook.Sit | FigureLook.Tea | FigureLook.Shut, "✓ 已結案");
    });

    [Fact]
    [Trait("AC", "stage.figure-looks")]
    public void WhatAnAgentSays_IsInItsBubble() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        Assert.Null(Figure(b, "a").Speech);

        s.Say("a", "The height follows the text.");
        Assert.Equal("The height follows the text.", Figure(b, "a").Speech);
        Assert.Contains("The height follows the text.", b.Text("agent-a"), StringComparison.Ordinal);

        s.Say("a", "Two tests fail.");
        Assert.Equal("Two tests fail.", Figure(b, "a").Speech);
        Assert.DoesNotContain("The height", b.Text("agent-a"), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "roles.status")]
    public void ARoleAndATerminal_SayWhereTheyAre_AndWithoutATranscriptOnlyThatTheyWork() => Run(
        (b, _) =>
        {
            var ui = Figure(b, Ui);
            Assert.Equal(("ui-ux", "會議室", FigureLook.Work, "The buttons wrap."), (ui.Name, ui.Source, ui.Look, ui.Speech));
            Assert.Contains("會議室", b.Text("agent-" + Ui), StringComparison.Ordinal);
            Assert.Equal(("lead", "終端機"), (Figure(b, Term).Name, Figure(b, Term).Source));
            Assert.DoesNotContain(b.Figures, f => f.Id == Art);

            b.Put(AppBench.A, new BenchWork(Id) { Sessions = [Listed(Term, "ui-ux", AgentActivity.Running)] });
            Assert.Equal("進行中 ui-ux 正在工作", b.NameOf("status-text"));
        },
        new BenchWork(Id) { Sessions = [Listed(Ui, "ui-ux", AgentActivity.Running), Listed(Art, "art-designer", AgentActivity.Idle), Listed(Term, "lead", AgentActivity.Running)] },
        before: b => b.Hub.Apply(new TranscriptRead(
            Ui,
            new TranscriptPart([Wrote(new UserText(Guid.Parse(Ui), "mockup v5")), Wrote(new AssistantText(Guid.Parse(Ui), "The buttons wrap."))], true, false),
            AppBench.Now)));
}
