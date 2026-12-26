using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DecisionBench;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.Views;

/// <summary>概要 without the long Progress and the numbers: one line, the steps on request, and what must not be missed (progress-off-summary, exceptions-visible, tiles-removed).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class DetailProgressTests
{
    private const string Stall = "DetailStallText";

    /// <summary>17 steps: <paramref name="done"/> of them done, the next one at work unless all are.</summary>
    internal static ReqView Steps(int done) => Req(
        steps: [.. Enumerable.Range(1, 17).Select(n => Step(n.ToString(System.Globalization.CultureInfo.InvariantCulture), n <= done ? "done" : n == done + 1 ? "doing" : "todo"))],
        next: done < 17 ? (done + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : null);

    // ---------- detail-progress.one-line ----------

    [Theory]
    [Trait("AC", "detail-progress.one-line")]
    [InlineData(AppLocale.TraditionalChinese, "規格,鎖定測試,實作,驗證,整合,PR")]
    [InlineData(AppLocale.English, "Spec,Lock tests,Build,Verify,Integrate,PR")]
    public void ThePhases_HaveTheirNamesInTheLanguageOfTheApp(AppLocale locale, string names) =>
        OneCardBench.Run(() => new OneCardBench(locale: locale, req: Steps(10)), null, b =>
            Assert.Equal(names, b.Text("DetailPhaseBar").Replace('\n', ',')));

    [Fact]
    [Trait("AC", "detail-progress.one-line")]
    public void 概要_HasOneLineOfProgress_NoSteps_AndNoNumbers() => OneCardBench.Run(() => new OneCardBench(req: Steps(10)), null, b =>
    {
        Assert.Equal("第 11 步，共 17 步", b.Text("DetailProgressText"));
        Assert.False(b.Shows("ProgressLine-11"));
        Assert.All(["Number-decisions", "Number-open", "Number-passed"], id => Assert.False(b.Shows(id)));
    });

    [Fact]
    [Trait("AC", "detail-progress.one-line")]
    public void TheToggle_ShowsEveryStepAsWritten_AndAnotherWorkspaceFoldsThem() => OneCardBench.Run(() => new OneCardBench(req: Steps(10)), null, b =>
    {
        b.Click("DetailStepsToggle");
        Assert.All(["1", "11", "17"], id => Assert.Contains("Step " + id, b.Text("ProgressLine-" + id), StringComparison.Ordinal));

        b.Page.Open("w2");
        ViewHost.Drain();
        Assert.False(b.Shows("ProgressLine-1"));
    });

    // ---------- detail-progress.exceptions ----------

    [Fact]
    [Trait("AC", "detail-progress.exceptions")]
    public void AFailedCheckAndASkippedStep_AreAtTheTopOf概要() => OneCardBench.Run(
        () => new OneCardBench(
            req: Req(cases: [Case("x.one"), Case("x.two")], steps: [Step("1", "done"), Step("2", "na", "沒有畫面變更"), Step("3", "doing")], next: "3"),
            verify: Verify(Result("x.one", "FAIL"), Result("x.two", "PASS"))),
        null,
        b =>
        {
            Assert.Contains("1 個驗收沒有通過", b.Text("DetailException-Checks"), StringComparison.Ordinal);
            var skipped = b.Text("DetailException-Step-2");
            Assert.Contains("不適用：", skipped, StringComparison.Ordinal);
            Assert.Contains("Step 2", skipped, StringComparison.Ordinal);
            Assert.Contains("沒有畫面變更", skipped, StringComparison.Ordinal);
            Assert.True(b.Top("DetailExceptions") < b.Top("SummaryGoal"));

            Assert.Equal("看驗收", b.Text("DetailExceptionChecksButton"));
            b.Click("DetailExceptionChecksButton");
            Assert.Equal(DetailTab.Checks, b.Page.SelectedTab);
        });

    [Fact]
    [Trait("AC", "detail-progress.exceptions")]
    public void WithoutExceptions_NothingTakesTheirPlace() => OneCardBench.Run(
        () => new OneCardBench(req: Req(cases: [Case("x.one")]), verify: Verify(Result("x.one", "FAIL"))),
        null,
        b =>
        {
            Assert.True(b.Shows("DetailExceptions"));

            b.Read(Req(cases: [Case("x.one")]), Verify(Result("x.one", "PASS")));
            ViewHost.Drain();

            Assert.False(b.Shows("DetailExceptions"));
        });

    // ---------- detail-progress.stall ----------

    [Fact]
    [Trait("AC", "detail-progress.stall")]
    public void TenMinutesWithoutActivity_ShowOnEveryTab_CountAsNoWait_AndEndWithATool() => OneCardBench.Run(() => new OneCardBench(), null, b =>
    {
        b.Work();
        b.Pass(9 * 60);
        Assert.False(b.Shows(Stall));

        b.Pass(60);
        foreach (var tab in new[] { DetailTab.Summary, DetailTab.Spec, DetailTab.Checks, DetailTab.Sketch })
        {
            b.Select(tab);
            Assert.Equal("10 分鐘沒有動靜", b.Text(Stall));
        }

        Assert.Equal(SessionActivity.Working, WorkspaceAttention.Of(b.Hub.State, b.Hub.State.Workspaces[0], null).Activity);

        b.UseTool("t1");
        b.Pass(0);
        Assert.False(b.Shows(Stall));
    });

    [Theory]
    [Trait("AC", "detail-progress.stall")]
    [InlineData(true)]
    [InlineData(false)]
    public void AnAgentThatWaitsOrIsIdle_DoesNotStall(bool waits) => OneCardBench.Run(() => new OneCardBench(), null, b =>
    {
        b.Work();
        b.Pass(11 * 60);
        Assert.True(b.Shows(Stall));

        if (waits)
        {
            b.Ask("q", Scope);
        }
        else
        {
            b.EndTurn(interrupted: true);
        }

        b.Pass(11 * 60);
        Assert.False(b.Shows(Stall));
    });

    // ---------- detail-progress.checks-count ----------

    [Fact]
    [Trait("AC", "detail-progress.checks-count")]
    public void TheChecksTab_HasTheNumberThatPassed_BesideItsMarks() => OneCardBench.Run(
        () => new OneCardBench(
            "verify",
            req: Req(cases: [.. Enumerable.Range(1, 7).Select(n => Case("x.c" + n)), Case("x.c8", "manual")]),
            verify: Verify(
                Result("x.c1", "PASS"), Result("x.c2", "PASS"), Result("x.c3", "PASS+NOTES"), Result("x.c4", "FAIL"), Result("x.c5", "PASS", commit: "old"),
                NoResult("x.c6"), NoResult("x.c7"), NoResult("x.c8", "manual"))),
        null,
        b =>
        {
            Assert.Equal("3/8", b.Text("DetailChecksCountText"));
            Assert.True(b.Shows("DetailBadge-ChecksWaiting"));
            Assert.True(b.Shows("DetailBadge-ChecksFailed"));

            b.Read(Req());
            ViewHost.Drain();
            Assert.False(b.Shows("DetailChecksCountText"));
        });
}
