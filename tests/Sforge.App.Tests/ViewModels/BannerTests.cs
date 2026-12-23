using Sforge.App.Core.Bridge;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The status banner at the top of the workspace detail (workshop-banner-v1): state, message, button, content.</summary>
public sealed class BannerTests
{
    private static readonly Guid S = Guid.Parse("aaaaaaaa-1111-1111-1111-111111111111");

    private readonly DetailHarness _h = new();
    private readonly FakeChatPanel _chat = new();

    private WorkspaceDetailViewModel OpenW1(
        AgentActivity activity = AgentActivity.Idle,
        ReqView? req = null,
        VerifyList? verify = null,
        string phase = "implement",
        DateTimeOffset? updated = null)
    {
        _h.List(Ws("w1", phase, activity, updated ?? (activity == AgentActivity.Idle ? null : Now)));
        _h.Read("w1", req ?? Req(), verify ?? Verify());
        var page = _h.Create(chat: _chat);
        page.Open("w1");
        return page;
    }

    private void OpenAppSession() => _h.Hub.Apply(new AgentSessionOpened(S, "w1", "w1-lead", Now));

    private void StartTurn()
    {
        OpenAppSession();
        _h.Hub.Apply(new MessageSent(S, "go", Now));
    }

    private void AskPermission() => _h.Hub.Apply(new PermissionRequested(InboxHub.Ask(S, "p", "git push", PermissionRisk.Normal), Now));

    private void FailAppAgent() => _h.Hub.Apply(new AgentSessionEnded(S, false, 1, "boom", Now));

    private void Merge() => _h.Hub.Apply(new MergesChecked(["w1"], Now));

    // ---------- banner.states ----------

    [Fact]
    [Trait("AC", "banner.states")]
    public void Permission_IsWaiting_AndGoesToItsCard()
    {
        var page = OpenW1(AgentActivity.Waiting, Req(open: [Open("a")]));
        StartTurn();
        AskPermission();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Waiting, banner.State);
        Assert.Equal("等你", banner.StateText);
        Assert.Equal("agent 等你允許：Bash", banner.Text);
        Assert.Equal("到卡片", banner.ActionText);

        // workshop-answer-design: the card waits on 概要, not in the chat.
        page.RunBannerActionCommand.Execute(null);
        Assert.Equal(DetailTab.Summary, page.SelectedTab);
        Assert.Empty(_chat.Shown);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    public void FailedAppAgent_IsFailed_WithItsTime_AndShowsTheLog()
    {
        var page = OpenW1(req: Req(open: [Open("a")]));
        StartTurn();
        FailAppAgent();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Failed, banner.State);
        Assert.Equal("agent 意外結束了，等你處理", banner.Text);
        Assert.NotNull(banner.TimeText);
        Assert.Equal("看記錄", banner.ActionText);

        page.RunBannerActionCommand.Execute(null);
        Assert.Equal([("w1", ChatFocus.End)], _chat.Shown);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    public void TerminalWaiting_IsWaiting_WithTheTime_AndNoButton()
    {
        var page = OpenW1(AgentActivity.Waiting, Req(open: [Open("a")]), updated: Now.AddMinutes(-5));

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Waiting, banner.State);
        Assert.Equal("agent 在終端機等你回覆，請回到終端機", banner.Text);
        Assert.Equal("最後更新 5 分鐘前", banner.TimeText);
        Assert.Null(banner.ActionText);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    public void OpenQuestions_WinOverAWorkingAgent_AndGoToSpec()
    {
        var page = OpenW1(AgentActivity.Running, Req(open: [Open("a"), Open("b"), Open("c", after: "a")]));

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Waiting, banner.State);
        Assert.Equal("等你決定 2 項", banner.Text);
        Assert.Equal("到規格", banner.ActionText);

        page.RunBannerActionCommand.Execute(null);
        Assert.Equal(DetailTab.Spec, page.SelectedTab);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    public void ManualCasesInVerify_AreWaiting_AndStartChecks()
    {
        var page = OpenW1(
            phase: "verify",
            req: Req(cases: [Case("m1", "manual")]),
            verify: Verify(NoResult("m1", "manual")));
        page.SelectTabCommand.Execute(DetailTab.Summary);

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Waiting, banner.State);
        Assert.Equal("等你手動檢查 1 個 case", banner.Text);
        Assert.Equal("開始驗收", banner.ActionText);

        page.RunBannerActionCommand.Execute(null);
        Assert.Equal(DetailTab.Checks, page.SelectedTab);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    public void WorkingAppAgent_IsRunning_AndShowsTheConversation()
    {
        var page = OpenW1(AgentActivity.Waiting);
        StartTurn();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Running, banner.State);
        Assert.Equal("執行中", banner.StateText);
        Assert.Equal("agent 正在工作", banner.Text);
        Assert.Equal("看對話", banner.ActionText);

        page.RunBannerActionCommand.Execute(null);
        Assert.Equal([("w1", ChatFocus.None)], _chat.Shown);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    public void WorkingTerminalAgent_IsRunning_WithoutAButton()
    {
        var page = OpenW1(AgentActivity.Running);

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Running, banner.State);
        Assert.Equal("agent 正在工作（終端機）", banner.Text);
        Assert.Null(banner.ActionText);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    public void MergedWorkspace_IsReadyToClose_WithoutAJump()
    {
        var page = OpenW1(phase: "pr");
        Merge();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Finished, banner.State);
        Assert.Equal("可以收尾", banner.StateText);
        Assert.Equal("PR 已合併進 基礎分支", banner.Text);
        Assert.Null(banner.ActionText);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    public void Idle_WithoutAnAppSession_HasNoButton()
    {
        var page = OpenW1();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Idle, banner.State);
        Assert.Equal("閒置", banner.StateText);
        Assert.Equal("agent 閒置中，沒有等你的事", banner.Text);
        Assert.Null(banner.ActionText);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    public void Idle_WithAnAppSession_ShowsTheConversation()
    {
        var page = OpenW1();
        OpenAppSession();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Idle, banner.State);
        Assert.Equal("看對話", banner.ActionText);

        page.RunBannerActionCommand.Execute(null);
        Assert.Equal([("w1", ChatFocus.None)], _chat.Shown);
    }

    // ---------- banner.content ----------

    private static readonly StepView[] DoingSteps =
    [
        Step("5", "done"),
        Step("6", "todo"),
        Step("6.3", "done"),
        Step("6.4", "doing"),
        Step("7", "todo"),
    ];

    [Fact]
    [Trait("AC", "banner.content")]
    public void PhaseAndCurrentStep()
    {
        var page = OpenW1(req: Req(steps: DoingSteps, next: "6.4"));

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal("implement", banner.Phase);
        Assert.Equal("6.4 Step 6.4", banner.StepText);
    }

    [Fact]
    [Trait("AC", "banner.content")]
    public void AnotherWaitWins_WhileOpenEntriesWait_TheChipOpensSpec()
    {
        var page = OpenW1(AgentActivity.Waiting, Req(open: [Open("a"), Open("b")]));
        StartTurn();
        AskPermission();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal("另有 2 項待決定", banner.OpenCountText);

        page.ShowOpenCommand.Execute(null);
        Assert.Equal(DetailTab.Spec, page.SelectedTab);
    }

    [Fact]
    [Trait("AC", "banner.content")]
    public void OnlyOpenEntriesWait_NoChip()
    {
        var page = OpenW1(req: Req(open: [Open("a"), Open("b")]));

        Assert.Null(page.Banner!.OpenCountText);
    }

    [Fact]
    [Trait("AC", "banner.content")]
    public void NoCurrentStep_EmptyStepText()
    {
        var page = OpenW1(req: Req(steps: [Step("1", "done"), Step("2", "done")], next: null));

        Assert.Equal(string.Empty, page.Banner!.StepText);
    }

    // ---------- progress.pulse ----------

    [Fact]
    [Trait("AC", "progress.pulse")]
    public void Running_AnimationsOn_Pulses()
    {
        _h.Motion.AnimationsEnabled = true;
        var page = OpenW1(AgentActivity.Running, Req(steps: DoingSteps, next: "6.4"));

        Assert.True(page.IsPulseEnabled);
    }

    [Fact]
    [Trait("AC", "progress.pulse")]
    public void Running_AnimationsOff_DoesNotPulse()
    {
        _h.Motion.AnimationsEnabled = false;
        var page = OpenW1(AgentActivity.Running, Req(steps: DoingSteps, next: "6.4"));

        Assert.False(page.IsPulseEnabled);
    }

    [Theory]
    [Trait("AC", "progress.pulse")]
    [InlineData(AgentActivity.Idle)]
    [InlineData(AgentActivity.Waiting)]
    public void NotRunning_DoesNotPulse(AgentActivity activity)
    {
        _h.Motion.AnimationsEnabled = true;
        var page = OpenW1(activity, Req(steps: DoingSteps, next: "6.4"));

        Assert.False(page.IsPulseEnabled);
    }
}
