using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The status sentence above 內容 and 對話, with the words of the accepted mockup.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageSentenceTests
{
    private static void Is(string expected, AppBench b) => Assert.Equal(expected, b.NameOf("status-text"));

    [Fact]
    [Trait("AC", "stage.sentence")]
    public void TheLeadAlone_ThenOneAgent_WithItsTime() => Run((b, s) =>
    {
        Is("進行中 lead 接著處理中", b);

        s.Start("i2", "implementer", "共用訊息框");
        s.EndTurn();
        s.Pass(9);
        s.Say("i2", "訊息框的高度改成跟著內容。");
        Is("進行中 implementer 正在做共用訊息框 已 9 分鐘", b);

        s.Pass(9);
        s.Say("i2", "still at it");
        s.Pass(48);
        s.Say("i2", "nearly");
        Is("進行中 implementer 正在做共用訊息框 已 1 小時 6 分鐘", b);

        s.End("i2");
        Is("進行中 lead 接著處理中", b);
    });

    [Theory]
    [Trait("AC", "stage.sentence")]
    [InlineData("sforge:verifier", "驗收案例", "verifier 正在驗收案例")]
    [InlineData("Explore", "找輸入框的用法", "Explore 正在找輸入框的用法")]
    [InlineData("sforge:implementer", "message-box.live", "implementer 正在做 message-box.live")]
    public void AnAgentsWork_ReadsAsASentence(string name, string task, string expected) => Run((b, s) =>
    {
        s.Start("a", name, task);
        s.EndTurn();
        s.Pass(4);

        Is($"進行中 {expected} 已 4 分鐘", b);
    });

    [Fact]
    [Trait("AC", "stage.sentence")]
    public void SeveralAgents_AreCounted_AndTheQuietOnesNamed() => Run((b, s) =>
    {
        s.Start("a", "implementer", "one");
        s.Start("b", "implementer", "two");
        Is("進行中 2 個 agent 正在執行", b);

        s.Command("c", "dotnet test");
        Is("進行中 2 個 agent、1 個背景指令正在執行", b);

        s.Pass(9);
        s.Say("b", "here");
        s.Pass(3);
        Is("進行中 2 個 agent、1 個背景指令正在執行 1 個很久沒動靜", b);
    });

    [Fact]
    [Trait("AC", "stage.sentence")]
    public void ABackgroundCommand_AloneOrBehindAnAgentThatWaits() => Run((b, s) =>
    {
        s.Start("v", "verifier", "驗收案例");
        s.EndTurn();
        s.Pass(9);
        s.Wait("v", "dotnet test");
        s.Pass(3);
        Is("進行中 verifier 在等背景指令 已 12 分鐘", b);

        s.End("v");
        s.Command("c", "dotnet test");
        s.EndTurn();
        Is("進行中 背景指令 dotnet test 執行中 已 0 分鐘", b);
    });

    [Fact]
    [Trait("AC", "stage.sentence")]
    public void OneQuietAgent_SaysHowLong() => Run((b, s) =>
    {
        s.Start("a", "implementer", "匯出設定");
        s.EndTurn();
        s.Pass(12);

        Is("進行中 implementer 正在做匯出設定 12 分鐘沒有新動作", b);
    });

    [Fact]
    [Trait("AC", "stage.sentence")]
    public void ATerminalsLead_SaysThatItIsOne() => Run(
        (b, _) => Is("進行中 lead（終端機） 正在做更新操作手冊 已 0 分鐘", b),
        new BenchWork(Id) { Sessions = [Listed(Term, "lead", AgentActivity.Running)] },
        before: b => b.Hub.Apply(new TranscriptRead(Term, new TranscriptPart([Wrote(new UserText(Guid.Parse(Term), "更新操作手冊"))], true, false), AppBench.Now)));

    [Fact]
    [Trait("AC", "stage.sentence")]
    public void WhatWaitsForTheDeveloper_IsNamed() => Run((b, s) =>
    {
        s.AskTwo();
        Is("需要你 lead 問了 2 題", b);
        Assert.Equal("前往回答", b.Text("status-go"));

        s.Resolve("q");
        s.Start("v", "verifier", "驗收案例");
        s.AskPermission("v");
        Is("需要你 verifier 要執行指令，等你允許", b);
        Assert.Equal("前往處理", b.Text("status-go"));

        s.Resolve("p");
        b.Hub.Apply(new ReviewStopsRead(Id, [new ReviewStop("s1", ReviewStopKind.Mockup, 4, "mockup-v4.html", null, AppBench.Now)], [], AppBench.Now));
        ViewHost.Drain();
        Is("需要你 審查 mockup v4", b);
        Assert.Equal("前往審查", b.Text("status-go"));
    });

    [Fact]
    [Trait("AC", "stage.sentence")]
    public void TheLeadStopped_AndSaidWhy() => Run((b, s) =>
    {
        s.Stop("要等另一個 PR 合併。");

        Is("lead 停下來了 「要等另一個 PR 合併。」", b);
        Assert.False(b.Shows("status-go"));
    });

    [Fact]
    [Trait("AC", "stage.sentence")]
    public void TheUsageLimit_SaysWhenItResets() => Run((b, s) =>
    {
        s.Limit();

        Is("用量上限 13:30 重置", b);
    });

    [Fact]
    [Trait("AC", "stage.sentence")]
    public void ACrash_SaysTheExitCode_AndLeadsToTheReason() => Run((b, s) =>
    {
        s.Crash();

        Is("lead 異常結束 結束代碼 1", b);
        Assert.Equal("看原因", b.Text("status-go"));
    });

    [Fact]
    [Trait("AC", "stage.sentence")]
    public void AMergedWorkspace_IsClosed() => Run((b, s) =>
    {
        s.EndTurn();
        s.Put(new BenchWork(Id, "pr") { IsMerged = true });

        Is("已結案 PR/MR 已合併進 develop", b);
    });
}
