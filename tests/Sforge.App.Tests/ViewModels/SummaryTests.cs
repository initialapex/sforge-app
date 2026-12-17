using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The 概要 tab of the workspace detail and its status banner: the banner's rules, the goal, the numbers, and Progress.</summary>
public sealed class SummaryTests
{
    private readonly DetailHarness _h = new();

    private const string Other = "2222222bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    private WorkspaceDetailViewModel OpenW1(string phase, AgentActivity activity, DateTimeOffset? updated, ReqView req, VerifyList verify)
    {
        _h.List(Ws("w1", phase, activity, updated));
        _h.Read("w1", req, verify);
        var page = _h.Create();
        page.Open("w1");
        return page;
    }

    // ---------- summary.now-card ----------

    [Fact]
    [Trait("AC", "summary.now-card")]
    public void TerminalWaiting_ComesFirst_WithTheUpdateTime_AndNoButton()
    {
        var page = OpenW1("implement", AgentActivity.Waiting, Now.AddMinutes(-5), Req(open: [Open("a")]), Verify());

        var now = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal("agent 在終端機等你回覆，請回到終端機", now.Text);
        Assert.Equal("最後更新 5 分鐘前", now.TimeText);
        Assert.Equal(BannerState.Waiting, now.State);
        Assert.Null(now.ActionText);
        Assert.Null(now.ActionTab);
    }

    [Fact]
    [Trait("AC", "summary.now-card")]
    public void OpenQuestions_NotLocked_GoToSpec()
    {
        var page = OpenW1("implement", AgentActivity.Idle, null, Req(open: [Open("a"), Open("b", after: "a")]), Verify());

        var now = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal("等你決定 1 項", now.Text);
        Assert.Equal(BannerState.Waiting, now.State);
        Assert.Equal("到規格", now.ActionText);
        Assert.Equal(DetailTab.Spec, now.ActionTab);

        page.RunBannerActionCommand.Execute(null);
        Assert.Equal(DetailTab.Spec, page.SelectedTab);
    }

    [Fact]
    [Trait("AC", "summary.now-card")]
    public void ManualCasesWithoutAResultAtHead_InPhaseVerify_StartChecks()
    {
        var page = OpenW1(
            "verify",
            AgentActivity.Idle,
            null,
            Req(cases: [Case("m1", "manual"), Case("m2", "manual"), Case("m3", "manual")]),
            Verify(NoResult("m1", "manual"), Result("m2", "FAIL", "manual", "developer"), Result("m3", "PASS", "manual", "developer", commit: Other)));
        page.SelectTabCommand.Execute(DetailTab.Summary);

        var now = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal("等你手動檢查 2 個 case", now.Text);
        Assert.Equal(BannerState.Waiting, now.State);
        Assert.Equal("開始驗收", now.ActionText);
        Assert.Equal(DetailTab.Checks, now.ActionTab);

        page.RunBannerActionCommand.Execute(null);
        Assert.Equal(DetailTab.Checks, page.SelectedTab);
    }

    [Fact]
    [Trait("AC", "summary.now-card")]
    public void Running_OutsideVerify_IsAPlainCard()
    {
        var page = OpenW1(
            "implement",
            AgentActivity.Running,
            Now,
            Req(cases: [Case("m1", "manual"), Case("m2", "manual"), Case("m3", "manual")]),
            Verify(NoResult("m1", "manual"), Result("m2", "FAIL", "manual", "developer"), Result("m3", "PASS", "manual", "developer", commit: Other)));

        var now = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal("agent 正在工作（終端機）", now.Text);
        Assert.Equal(BannerState.Running, now.State);
        Assert.Null(now.ActionText);
    }

    [Fact]
    [Trait("AC", "summary.now-card")]
    public void Idle_NothingWaits()
    {
        var page = OpenW1("implement", AgentActivity.Idle, null, Req(), Verify());

        var now = Assert.IsType<BannerViewModel>(page.Banner);
        Assert.Equal("agent 閒置中，沒有等你的事", now.Text);
        Assert.Equal(BannerState.Idle, now.State);
        Assert.Null(now.ActionText);
        Assert.Null(now.TimeText);
    }

    // ---------- summary.goal-numbers ----------

    [Fact]
    [Trait("AC", "summary.goal-numbers")]
    public void GoalAndThreeNumbers()
    {
        var page = OpenW1(
            "implement",
            AgentActivity.Idle,
            null,
            Req(
                goal: "G",
                decisions: [.. Enumerable.Range(1, 9).Select(i => Decision("d" + i))],
                open: [Open("a"), Open("b")],
                cases: [.. Enumerable.Range(1, 6).Select(i => Case("c" + i))]),
            Verify(
                Result("c1", "PASS"),
                Result("c2", "PASS+NOTES"),
                Result("c3", "PASS"),
                Result("c4", "PASS", commit: Other),
                Result("c5", "FAIL"),
                NoResult("c6")));

        Assert.Equal("G", page.Goal);
        Assert.Equal(["decisions", "open", "passed"], page.Numbers.Select(n => n.Key));
        Assert.Equal(["9", "2", "3/6"], page.Numbers.Select(n => n.Value));
        Assert.Equal(["Decisions", "待決定", "驗收 case 通過"], page.Numbers.Select(n => n.Label));
    }

    [Fact]
    [Trait("AC", "summary.goal-numbers")]
    public void Numbers_OpenTheirTabs()
    {
        var page = OpenW1("implement", AgentActivity.Idle, null, Req(), Verify());

        var targets = new List<DetailTab>();
        foreach (var number in page.Numbers)
        {
            page.SelectTabCommand.Execute(number.Target);
            targets.Add(page.SelectedTab);
        }

        Assert.Equal([DetailTab.Spec, DetailTab.Spec, DetailTab.Checks], targets);
    }

    // ---------- summary.progress ----------

    private static readonly StepView[] Steps =
    [
        Step("1", "done"),
        Step("2", "na"),
        Step("3", "todo"),
        Step("3.1", "done"),
        Step("3.2", "doing", "等你允許加入套件"),
        Step("4", "todo"),
        Step("4.1", "todo"),
        Step("5", "todo"),
    ];

    [Fact]
    [Trait("AC", "summary.progress")]
    public void TopLevelSteps_TheCurrentOneExpanded_WithItsNote()
    {
        var page = OpenW1("implement", AgentActivity.Idle, null, Req(steps: Steps, next: "3"), Verify());

        Assert.Equal(["1", "2", "3", "3.1", "3.2", "4", "5"], page.Progress.Select(l => l.Id));
        Assert.Equal(
            [StepMark.Done, StepMark.NotApplicable, StepMark.Current, StepMark.Done, StepMark.Current, StepMark.Todo, StepMark.Todo],
            page.Progress.Select(l => l.Mark));
        Assert.Equal([null, null, null, null, "等你允許加入套件", null, null], page.Progress.Select(l => l.Note));
        Assert.Equal([0, 0, 0, 1, 1, 0, 0], page.Progress.Select(l => l.Depth));
        Assert.Equal("Step 3.2", page.Progress[4].Text);
    }

    [Fact]
    [Trait("AC", "summary.progress")]
    public void NothingDoing_TheNextStepIsCurrent()
    {
        StepView[] steps = [Step("1", "done"), Step("2", "na"), Step("3", "done"), Step("3.1", "done"), Step("3.2", "done"), Step("4", "todo"), Step("4.1", "todo"), Step("5", "todo")];

        var page = OpenW1("implement", AgentActivity.Idle, null, Req(steps: steps, next: "4"), Verify());

        Assert.Equal(["1", "2", "3", "4", "4.1", "5"], page.Progress.Select(l => l.Id));
        Assert.Equal(
            [StepMark.Done, StepMark.NotApplicable, StepMark.Done, StepMark.Current, StepMark.Todo, StepMark.Todo],
            page.Progress.Select(l => l.Mark));
    }

    [Fact]
    [Trait("AC", "summary.progress")]
    public void AllDone_TopLevelOnly_NoneCurrent()
    {
        StepView[] steps = [Step("1", "done"), Step("2", "done"), Step("2.1", "done"), Step("3", "na")];

        var page = OpenW1("implement", AgentActivity.Idle, null, Req(steps: steps, next: null), Verify());

        Assert.Equal(["1", "2", "3"], page.Progress.Select(l => l.Id));
        Assert.DoesNotContain(page.Progress, l => l.Mark == StepMark.Current);
    }

    // ---------- progress.short ----------

    // 1-5 done (3 n/a), 6 holds 6.1-6.6 with 6.1-6.3 done and 6.4 doing, 7-10 todo.
    private static readonly StepView[] LongSteps =
    [
        Step("1", "done"),
        Step("2", "done"),
        Step("3", "na"),
        Step("4", "done"),
        Step("5", "done"),
        Step("6", "todo"),
        Step("6.1", "done"),
        Step("6.2", "done"),
        Step("6.3", "done"),
        Step("6.4", "doing"),
        Step("6.5", "todo"),
        Step("6.6", "todo"),
        Step("7", "todo"),
        Step("8", "todo"),
        Step("9", "todo"),
        Step("10", "todo"),
    ];

    [Fact]
    [Trait("AC", "progress.short")]
    public void LatestThreeBefore_TheCurrent_AndTwoAfter_TheRestFolded()
    {
        var page = OpenW1("implement", AgentActivity.Idle, null, Req(steps: LongSteps, next: "6.4"), Verify());

        Assert.Equal(["6", "6.1", "6.2", "6.3", "6.4", "6.5", "6.6"], page.Progress.Select(l => l.Id));
        Assert.Equal("前面 5 步已完成", page.ProgressFoldText);
        Assert.Equal("後面還有 4 步", page.ProgressTodoText);
    }

    [Fact]
    [Trait("AC", "progress.short")]
    public void FoldToggle_ShowsAndHidesTheEarlierLines()
    {
        var page = OpenW1("implement", AgentActivity.Idle, null, Req(steps: LongSteps, next: "6.4"), Verify());

        page.ToggleProgressFoldCommand.Execute(null);
        Assert.Equal(["1", "2", "3", "4", "5", "6", "6.1", "6.2", "6.3", "6.4", "6.5", "6.6"], page.Progress.Select(l => l.Id));
        Assert.Equal("收起較早的步驟", page.ProgressFoldText);

        page.ToggleProgressFoldCommand.Execute(null);
        Assert.Equal(["6", "6.1", "6.2", "6.3", "6.4", "6.5", "6.6"], page.Progress.Select(l => l.Id));
        Assert.Equal("前面 5 步已完成", page.ProgressFoldText);
    }

    [Fact]
    [Trait("AC", "progress.short")]
    public void TodoToggle_ShowsTheLaterLines()
    {
        var page = OpenW1("implement", AgentActivity.Idle, null, Req(steps: LongSteps, next: "6.4"), Verify());

        page.ToggleProgressTodoCommand.Execute(null);

        Assert.Equal(["6", "6.1", "6.2", "6.3", "6.4", "6.5", "6.6", "7", "8", "9", "10"], page.Progress.Select(l => l.Id));
        Assert.Equal("收起後面的步驟", page.ProgressTodoText);
    }

    [Fact]
    [Trait("AC", "progress.short")]
    public void AllDone_TheLastThreeLines()
    {
        StepView[] steps = [.. Enumerable.Range(1, 10).Select(i => Step(i.ToString(System.Globalization.CultureInfo.InvariantCulture), "done"))];

        var page = OpenW1("implement", AgentActivity.Idle, null, Req(steps: steps, next: null), Verify());

        Assert.Equal(["8", "9", "10"], page.Progress.Select(l => l.Id));
        Assert.Equal("前面 7 步已完成", page.ProgressFoldText);
        Assert.Null(page.ProgressTodoText);
    }

    [Fact]
    [Trait("AC", "progress.short")]
    public void ShortProgress_NoToggle()
    {
        var page = OpenW1("implement", AgentActivity.Idle, null, Req(steps: Steps, next: "3"), Verify());

        Assert.Equal(["1", "2", "3", "3.1", "3.2", "4", "5"], page.Progress.Select(l => l.Id));
        Assert.Null(page.ProgressFoldText);
        Assert.Null(page.ProgressTodoText);
    }
}
