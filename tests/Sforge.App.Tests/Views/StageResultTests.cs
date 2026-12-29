using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>What the last verification found, by sforge's own records (result-line).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageResultTests
{
    private static BenchWork After(params string[] failed) => new(Id, "verify") { Cases = Cases, Verify = Verified(Cases, failed) };

    private static string Result(AppBench b) => b.Text("status-result");

    [Fact]
    [Trait("AC", "stage.result")]
    public void AFailedCase_StaysUntilTheDeveloperLooked_AndAllPassedUntilTheNextAgent() => Run(
        (b, s) =>
        {
            s.Start("v", "sforge:verifier", "驗收案例");
            s.Say("v", "Case 3 fails.");
            Assert.False(b.Shows("status-result"));
            s.End("v");
            s.Put(After("box.case3"));

            Assert.Contains("agent 驗收 13 項過 12 項", Result(b), StringComparison.Ordinal);
            Assert.Contains("沒過：box.case3", Result(b), StringComparison.Ordinal);
            Assert.Equal("看對話", b.Text("status-result-show"));

            b.Click("status-result-show");
            b.WaitForRightChat("Case 3 fails.");
            Assert.False(b.Shows("status-result"));

            b.Click("agent-back");
            s.Start("fix", "sforge:implementer", "修正 box.case3");
            s.End("fix");
            s.Start("v2", "sforge:verifier", "再次驗收");
            s.End("v2");
            s.Put(After());
            Assert.Contains("agent 驗收 13 項全過", Result(b), StringComparison.Ordinal);
            Assert.False(b.Shows("status-result-show"));

            s.Start("i", "sforge:implementer", "整合");
            Assert.False(b.Shows("status-result"));
        },
        new BenchWork(Id, "verify") { Cases = Cases });

    [Fact]
    [Trait("AC", "stage.result")]
    public void AnAgentThatFailed_IsNamed() => Run((b, s) =>
    {
        s.Start("f", "implementer", "匯出設定");
        s.End("f", "failed");

        Assert.Contains("implementer 匯出設定失敗", Result(b), StringComparison.Ordinal);
        Assert.Equal("看對話", b.Text("status-result-show"));
    });
}
