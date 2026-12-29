using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>When an agent counts as quiet for long (quiet-agent, quiet-source, quiet-option).</summary>
public sealed class QuietAgentTests
{
    private const string Ui = "7e5a0000-1111-2222-3333-444455556666";

    [Fact]
    [Trait("AC", "quiet.mark")]
    public void TenMinutesAfterItsLastAction_ItIsQuiet_AndANewActionEndsThat()
    {
        var f = new StageFixture();
        f.Start("a", "implementer", "匯出設定", background: true);
        f.Pass(5);
        f.Tool("a", "t1", "dotnet build");
        f.Pass(9.9);
        Assert.Equal(StageAgentState.Working, f["a"].State);

        f.Pass(0.1);
        Assert.Equal((StageAgentState.Quiet, true, Now.AddMinutes(5)), (f["a"].State, f["a"].IsRunning, f["a"].LastActionAt));

        f.Result("a", "t1", "ok");
        Assert.Equal(StageAgentState.Working, f["a"].State);
    }

    [Fact]
    [Trait("AC", "quiet.mark")]
    public void WhatItsOwnAgentDoes_IsNoActionOfIt()
    {
        var f = new StageFixture();
        f.Start("OUTER", "general-purpose", "outer");
        f.Start("INNER", "Explore", "inner", parent: "OUTER");
        f.Pass(9);
        f.Say("INNER", "still here");
        f.Pass(1);

        Assert.Equal(StageAgentState.Working, f["INNER"].State);
        Assert.Equal(Now, f["OUTER"].LastActionAt);
    }

    [Fact]
    [Trait("AC", "quiet.mark")]
    public void OneThatWaitsForACommand_ACommandItself_AndAnIdleRole_AreNeverQuiet()
    {
        var f = new StageFixture([new ListedSession(Ui, AgentActivity.Idle, Now) { Role = "ui-ux" }]);
        f.Start("a", "implementer", "work", background: true);
        f.Command("c", "server");
        f.Pass(2);
        f.Wait("a", "dotnet test");
        f.Pass(60);

        Assert.Equal((StageAgentState.WaitsForCommand, Now.AddMinutes(2)), (f["a"].State, f["a"].WaitsSince));
        Assert.Equal(StageAgentState.Working, f["c"].State);
        Assert.Equal(StageAgentState.Idle, f[Ui].State);
    }

    [Fact]
    [Trait("AC", "quiet.mark")]
    public void ARoleIsQuiet_ByItsTranscript()
    {
        var f = new StageFixture([new ListedSession(Ui, AgentActivity.Running, Now) { Role = "ui-ux" }]);
        f.Hub.Apply(new TranscriptRead(Ui, new TranscriptPart([new TimedEvent(new UserText(S2, "v5"), Now), new TimedEvent(new AssistantText(S2, "ok"), Now.AddMinutes(1))], true, false), Now));
        f.Pass(10.5);
        Assert.Equal(StageAgentState.Working, f[Ui].State);

        f.Pass(0.5);
        Assert.Equal(StageAgentState.Quiet, f[Ui].State);
    }

    [Fact]
    [Trait("AC", "quiet.mark")]
    public void TheLiveChecks_CanSetAShorterTime()
    {
        Assert.Equal(TimeSpan.FromMinutes(10), AppOptions.Parse([], @"C:\Users\dev").QuietAfter);
        var short30 = AppOptions.Parse(["--quiet-after", "30"], @"C:\Users\dev").QuietAfter;
        Assert.Equal(TimeSpan.FromSeconds(30), short30);
        Assert.Throws<ArgumentException>(() => AppOptions.Parse(["--quiet-after", "soon"], @"C:\Users\dev"));

        var f = new StageFixture();
        f.Start("a", "implementer", "work");
        f.Pass(0.5);
        Assert.Equal(StageAgentState.Quiet, Assert.Single(f.StageAfter(short30).Agents).State);
    }
}
