using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The read-only 驗收 tab of the workspace detail (v0.1).</summary>
public sealed class VerifyTabTests
{
    private const string OldCommit = "abc1234ffffffffffffffffffffffffffffffff0";

    private readonly DetailHarness _h = new();

    private WorkspaceDetailViewModel OpenW1(string phase)
    {
        _h.List(Ws("w1", phase, AgentActivity.Idle));
        _h.Read(
            "w1",
            Req(cases:
            [
                Case("m1", "manual", "Gm", ["look", "see"], null),
                Case("m2", "manual", "Gm2", ["look"], null),
                Case("a1", "auto", evidence: "A1Tests"),
                Case("a2", "auto", evidence: "A2Tests"),
                Case("a3", "agent", evidence: ".sforge/evidence/a3/"),
            ]),
            Verify(
                NoResult("m1", "manual"),
                Result("m2", "PASS", "manual", "developer", Now.AddMinutes(-3)),
                Result("a1", "FAIL", note: "N"),
                Result("a2", "PASS", commit: OldCommit),
                Result("a3", "INCONCLUSIVE", "agent")));
        var page = _h.Create();
        page.Open("w1");
        return page;
    }

    [Fact]
    [Trait("AC", "verify-tab.content")]
    public void Verify_ManualAboveAuto_WaitingCaseShowsGivenAndSteps()
    {
        var page = OpenW1("verify");

        Assert.Equal(["m1", "m2"], page.ManualCases.Select(c => c.Id));
        Assert.Equal(["a1", "a2", "a3"], page.AutoCases.Select(c => c.Id));
        Assert.Null(page.ChecksHint);

        var m1 = page.ManualCases[0];
        Assert.Equal(CaseResult.WaitingForYou, m1.Result);
        Assert.Equal("等你檢查", m1.ResultText);
        Assert.Equal("Gm", m1.Given);
        Assert.Equal(["1. look", "2. see"], m1.Steps);
        Assert.Null(m1.ByText);

        var m2 = page.ManualCases[1];
        Assert.Equal(CaseResult.Pass, m2.Result);
        Assert.Equal("通過", m2.ResultText);
        Assert.Equal("developer · 3 分鐘前", m2.ByText);
        Assert.Empty(m2.Steps);
    }

    [Fact]
    [Trait("AC", "verify-tab.content")]
    public void AutoCases_Failed_Old_Inconclusive_WithEvidence()
    {
        var page = OpenW1("verify");

        var a1 = page.AutoCases[0];
        Assert.Equal(CaseResult.Fail, a1.Result);
        Assert.Equal("未通過", a1.ResultText);
        Assert.Equal("N", a1.Note);
        Assert.Equal("A1Tests", a1.Evidence);

        var a2 = page.AutoCases[1];
        Assert.Equal(CaseResult.Old, a2.Result);
        Assert.Equal("舊結果 · abc1234", a2.ResultText);
        Assert.Equal("A2Tests", a2.Evidence);

        var a3 = page.AutoCases[2];
        Assert.Equal(CaseResult.Inconclusive, a3.Result);
        Assert.Equal("無法判定", a3.ResultText);
        Assert.Equal(".sforge/evidence/a3/", a3.Evidence);
    }

    [Fact]
    [Trait("AC", "verify-tab.content")]
    public void OutsideVerify_ManualCasesWaitForThePhase_AndTheHintShows()
    {
        var page = OpenW1("implement");

        var m1 = page.ManualCases[0];
        Assert.Equal(CaseResult.LaterPhase, m1.Result);
        Assert.Equal("驗證階段才檢查", m1.ResultText);
        Assert.Null(m1.Given);
        Assert.Empty(m1.Steps);
        Assert.Equal("現在是 implement 階段：自動 case 是最近一次執行的結果，手動 case 到 verify 階段才會請你檢查。", page.ChecksHint);
    }

    [Fact]
    [Trait("AC", "verify-tab.content")]
    public void AutoCaseWithoutResult_IsNotRun()
    {
        _h.List(Ws("w1", "implement"));
        _h.Read("w1", Req(cases: [Case("a1")]), Verify(NoResult("a1")));
        var page = _h.Create();
        page.Open("w1");

        var a1 = Assert.Single(page.AutoCases);
        Assert.Equal(CaseResult.NotRun, a1.Result);
        Assert.Equal("還沒執行", a1.ResultText);
    }
}
