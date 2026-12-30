using System.Windows.Controls;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views.Stage;

namespace Sforge.App.Tests.Views;

/// <summary>The stage of a new task before its workspace is there: the lead builds a house (building-scene decision).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class BuildingSceneTests
{
    private const double LowStage = 142;

    private static void Says(string expected, AppBench b) => Assert.Equal(expected, b.NameOf("status-text"));

    // Five parts stand, and the others are not there.
    private static void IsHalfBuilt(HouseState? house)
    {
        Assert.NotNull(house);
        Assert.Equal([0.0, 0.0, 0.0, 0.0, 0.0, null, null, null, null], house.Parts);
        Assert.False(house.IsLit);
        Assert.Null(house.Flag);
    }

    private static int InASecond(AppBench b)
    {
        var before = b.Frames;
        for (var i = 0; i < 40; i++)
        {
            b.Pass(TimeSpan.FromMilliseconds(25));
        }

        return b.Frames - before;
    }

    // ---------- while it builds ----------

    [Fact]
    [Trait("AC", "building.shows")]
    public void TheLeadBuilds_AndTheWordsSaySo() => BuildingScene.Run((b, s) =>
    {
        Assert.NotNull(s.House);
        Assert.Contains("建立工作區中", b.Text("agent-lead"), StringComparison.Ordinal);
        Assert.Equal("收起小人", b.Text("status-figures"));
        Says("進行中 lead 正在建立工作區", b);

        b.Pass(TimeSpan.FromMinutes(2));
        Says("進行中 lead 正在建立工作區 已 2 分鐘", b);
    });

    [Fact]
    [Trait("AC", "building.shows")]
    public void ThePhasesAreThere_AndNoneIsTheCurrentOne() => BuildingScene.Run((b, _) =>
    {
        var phases = DetailLayout.Descendants(b["status-phase"]).OfType<TextBlock>().ToList();

        Assert.Equal(["規格", "鎖定測試", "實作", "驗證", "整合", "PR/MR"], phases.Select(AppBench.TextOf));
        Assert.Single(phases.Select(p => (p.FontWeight, p.Foreground.ToString())).Distinct());
    });

    [Fact]
    [Trait("AC", "building.shows")]
    public void AnAgentOfItsOwn_StandsBesideIt_AndTheSentenceStays() => BuildingScene.Run((b, s) =>
    {
        s.Talk.Start("a", "Explore", "找用法", background: true);
        b.Pass(TimeSpan.FromSeconds(1));

        Says("進行中 lead 正在建立工作區", b);
        Assert.NotNull(s.House);
        Assert.True(b.Place("agent-a").Left > b.Place("agent-lead").Left);
    });

    [Fact]
    [Trait("AC", "building.shows")]
    public void AnOrdinaryChat_BuildsNothing() => AppBench.Alone(_ => { }, b =>
    {
        var chat = b.Chat(AppBench.A, "Look at the logs");
        b.Ask(chat, "q");
        b.Click("NavWorkspaces");
        b.Click($"WorkspaceChatRow-{chat:D}");
        b.Hub.Apply(new PermissionResolved("q", b.Time.GetUtcNow()));
        ViewHost.Drain();

        Says("進行中 lead 接著處理中", b);
        Assert.True(b.Shows("agent-lead"));
        Assert.Null(BuildingScene.HouseOf(b));
        Assert.False(b.Shows("status-phase"));
    });

    // ---------- the other states ----------

    [Fact]
    [Trait("AC", "building.states")]
    public void WhileItAsks_TheHouseStaysHalfBuilt_AndThenItBeginsAgain() => BuildingScene.Run((b, s) =>
    {
        b.Pass(TimeSpan.FromSeconds(10));
        s.AskPermission("p");
        IsHalfBuilt(s.House);
        Assert.Contains("◆ 等你允許", b.Text("agent-lead"), StringComparison.Ordinal);
        Says("需要你 lead 要執行指令，等你允許", b);

        s.Resolve("p");
        b.Pass(TimeSpan.FromSeconds(.2));
        Assert.Single(Assert.IsType<HouseState>(s.House).Parts, p => p is not null);

        b.Ask(s.Session, "q");
        IsHalfBuilt(s.House);
        Assert.Contains("◆ 等你回答", b.Text("agent-lead"), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "building.states")]
    public void ALeadThatStopped_LeavesTheHouse_OnTheLowStage() => BuildingScene.Run((b, s) =>
    {
        b.EndTurn(s.Session, "Which one?");

        IsHalfBuilt(s.House);
        Assert.Contains("‖ 停下來了", b.Text("agent-lead"), StringComparison.Ordinal);
        Says("lead 停下來了 「Which one?」", b);
        Assert.Equal(LowStage, b.Place("status-stage").Height, 1.0);
    });

    [Fact]
    [Trait("AC", "building.states")]
    public void AtTheUsageLimit_TheHouseStaysHalfBuilt() => BuildingScene.Run((b, s) =>
    {
        s.Hear(new UsageLimitReached(s.Session, "five_hour", new DateTimeOffset(2026, 12, 20, 13, 30, 0, TimeSpan.Zero)));
        s.Hear(new TurnCompleted(s.Session, "success", true, "limit", 0.1m, 0.1m));

        IsHalfBuilt(s.House);
        Assert.Contains("‖ 13:30 重置", b.Text("agent-lead"), StringComparison.Ordinal);
        Assert.Equal(LowStage, b.Place("status-stage").Height, 1.0);
    });

    [Fact]
    [Trait("AC", "building.states")]
    public void ACrash_SaysThatThereIsNoWorkspace() => BuildingScene.Run((b, s) =>
    {
        b.Hub.Apply(new AgentSessionEnded(s.Session, false, 1, "Error: connect ETIMEDOUT", b.Time.GetUtcNow()));
        ViewHost.Drain();

        IsHalfBuilt(s.House);
        Says("lead 異常結束 工作區還沒建好，結束代碼 1", b);
        Assert.Equal("看原因", b.Text("status-go"));
        Assert.Contains("✕ 異常結束", b.Text("agent-lead"), StringComparison.Ordinal);
    });

    [Fact]
    [Trait("AC", "building.states")]
    public void ATurnThatWasStopped_LeavesItIdle() => BuildingScene.Run((b, s) =>
    {
        s.Hear(new TurnCompleted(s.Session, "error_during_execution", true, null, 0.1m, 0.1m) { Interrupted = true });

        IsHalfBuilt(s.House);
        Says("閒置 還沒有建立工作區", b);
    });

    [Fact]
    [Trait("AC", "building.states")]
    public void AQuietLead_StandsStillBesideTheHouse() => BuildingScene.Run((b, s) =>
    {
        b.Pass(TimeSpan.FromMinutes(12));

        IsHalfBuilt(s.House);
        Assert.Contains("◷ 沒動靜 12 分", b.Text("agent-lead"), StringComparison.Ordinal);
        Says("進行中 lead 正在建立工作區 12 分鐘沒有新動作", b);
    });

    // ---------- the frames ----------

    [Fact]
    [Trait("AC", "building.motion")]
    public void ItMoves15TimesASecond_ButOnlyWhereSomebodySeesIt() => BuildingScene.Run((b, _) =>
    {
        Assert.Equal(15, InASecond(b));

        b.Click("status-figures");
        Assert.Equal(0, InASecond(b));
        b.Click("status-figures");
        Assert.Equal(15, InASecond(b));

        b.Click("NavNotes");
        Assert.Equal(0, InASecond(b));
        b.Click("NavWorkspaces");
        Assert.Equal(15, InASecond(b));

        b.Minimize(true);
        Assert.Equal(0, InASecond(b));
    });

    [Fact]
    [Trait("AC", "building.motion")]
    public void WithoutWindowsAnimations_TheHouseIsHalfBuilt_AndGoneAtOnce() => BuildingScene.Run(
        (b, s) =>
        {
            Assert.Equal(0, InASecond(b));
            IsHalfBuilt(s.House);

            s.Finish();
            Assert.Null(s.House);
            Assert.Equal(0, InASecond(b));
        },
        isMotionOn: false);
}
