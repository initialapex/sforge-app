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

    private static void AssertGoesToTheCard(WorkspaceDetailViewModel page, StageBeside stage)
    {
        var asked = 0;
        page.WaitCard.FocusRequested += (_, _) => asked++;
        stage.Go();
        Assert.Equal(1, asked);
    }

    // ---------- banner.states ----------

    [Fact]
    [Trait("AC", "banner.states")]
    [Trait("AC", "stage.go-targets")]
    [Trait("AC", "stage.says-what-waits")]
    public void Permission_IsWaiting_AndGoesToItsCard()
    {
        var page = OpenW1(AgentActivity.Waiting, Req(open: [Open("a")]));
        StartTurn();
        AskPermission();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Waiting, banner.State);
        var stage = _h.Stage(page, _chat);
        Assert.Equal(("需要你", "lead 要執行指令，等你允許", "前往處理"), stage.Says);
        AssertGoesToTheCard(page, stage);
        Assert.Empty(_chat.Shown);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    [Trait("AC", "stage.go-targets")]
    [Trait("AC", "stage.says-what-waits")]
    public void FailedAppAgent_IsFailed_WithItsTime_AndShowsTheLog()
    {
        var page = OpenW1(req: Req(open: [Open("a")]));
        StartTurn();
        FailAppAgent();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Failed, banner.State);
        var stage = _h.Stage(page, _chat);
        Assert.Equal(("lead 異常結束", "結束代碼 1", "看原因"), stage.Says);
        Assert.NotNull(_h.Row().TimeText);

        stage.Go();
        Assert.Equal([("w1", ChatFocus.End)], _chat.Shown);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    [Trait("AC", "stage.says-what-waits")]
    public void TerminalWaiting_IsWaiting_WithTheTime_AndNoButton()
    {
        var page = OpenW1(AgentActivity.Waiting, Req(open: [Open("a")]), updated: Now.AddMinutes(-5));

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Waiting, banner.State);
        Assert.Equal(("需要你", "agent 在終端機等你回覆，請回到終端機", null), _h.Stage(page).Says);
        _h.Read("w1", Req(), Verify());
        _h.List(InTerminal(Ws("w1", activity: AgentActivity.Waiting, updated: Now.AddMinutes(-5))));
        Assert.Equal("已等 5 分鐘", _h.Row().TimeText);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    [Trait("AC", "stage.go-targets")]
    [Trait("AC", "stage.says-what-waits")]
    public void OpenQuestions_WinOverAWorkingAgent_AndGoToSpec()
    {
        var page = OpenW1(AgentActivity.Running, Req(open: [Open("a"), Open("b"), Open("c", after: "a")]));

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Waiting, banner.State);
        var stage = _h.Stage(page);
        Assert.Equal(("需要你", "有 2 項等你決定", "前往回答"), stage.Says);

        stage.Go();
        Assert.Equal(DetailTab.Spec, page.SelectedTab);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    [Trait("AC", "stage.go-targets")]
    [Trait("AC", "stage.says-what-waits")]
    public void ManualCasesInVerify_AreWaiting_AndStartChecks()
    {
        var page = OpenW1(
            phase: "verify",
            req: Req(cases: [Case("m1", "manual")]),
            verify: Verify(NoResult("m1", "manual")));
        page.SelectTabCommand.Execute(DetailTab.Summary);

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Waiting, banner.State);
        var stage = _h.Stage(page);
        Assert.Equal(("需要你", "有 1 項要你手動驗收", "前往驗收"), stage.Says);

        stage.Go();
        Assert.Equal(DetailTab.Checks, page.SelectedTab);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    [Trait("AC", "stage.says-what-waits")]
    [Trait("AC", "detail.last-line-opens")]
    public void WorkingAppAgent_IsRunning_AndShowsTheConversation()
    {
        var page = OpenW1(AgentActivity.Waiting);
        StartTurn();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Running, banner.State);
        Assert.Equal(("進行中", "lead 接著處理中", null), _h.Stage(page).Says);

        page.OpenLastLineCommand.Execute(null);
        Assert.Equal([("w1", ChatFocus.None)], _chat.Shown);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    [Trait("AC", "stage.says-what-waits")]
    public void WorkingTerminalAgent_IsRunning_WithoutAButton()
    {
        var page = OpenW1(AgentActivity.Running);

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Running, banner.State);
        Assert.Equal(("進行中", "agent 正在工作（終端機）", null), _h.Stage(page).Says);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    [Trait("AC", "stage.says-what-waits")]
    public void MergedWorkspace_IsReadyToClose_WithoutAJump()
    {
        var page = OpenW1(phase: "pr");
        Merge();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Finished, banner.State);
        Assert.Equal(("已結案", "PR/MR 已合併進 基礎分支", null), _h.Stage(page).Says);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    [Trait("AC", "stage.says-what-waits")]
    public void Idle_WithoutAnAppSession_HasNoButton()
    {
        var page = OpenW1();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Idle, banner.State);
        Assert.Equal(("閒置", "沒有等你的事", null), _h.Stage(page).Says);
    }

    [Fact]
    [Trait("AC", "banner.states")]
    [Trait("AC", "detail.last-line-opens")]
    public void Idle_WithAnAppSession_ShowsTheConversation()
    {
        var page = OpenW1();
        OpenAppSession();

        var banner = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal(BannerState.Idle, banner.State);
        Assert.Null(_h.Stage(page).Says.Go);

        page.OpenLastLineCommand.Execute(null);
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
