using Sforge.App.Core.Cli;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.Views;

/// <summary>A finished workspace has the same parts as a live one (finished-same-parts).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class DetailFinishedTests
{
    private static void Run(string status, ReqView req, VerifyList verify, Action<OneCardBench> test) => OneCardBench.Run(() => new OneCardBench(), null, b =>
    {
        var task = new ArchivedTask("20261201-old", "Old", "feat", status, Now.AddDays(-2), Now.AddDays(-1), null, status == "abandoned" ? "reason" : null, "feat/old");
        var phase = status == "abandoned" ? "implement" : "pr";
        b.Archive.Details[task.Id] = new ArchivedTaskDetail(task, req with { Frontmatter = new Dictionary<string, string> { ["phase"] = phase } }, verify);
        b.Page.OpenFinishedAsync(task.Id).GetAwaiter().GetResult();
        ViewHost.Drain();
        test(b);
    });

    [Theory]
    [Trait("AC", "detail-finished.same-parts")]
    [InlineData(17, "17 步都已完成")]
    [InlineData(15, "2 步")]
    public void AMergedOne_HasThePhases_OneLineOfProgress_AndTheChecksCount(int done, string progress) => Run(
        "merged",
        DetailProgressTests.Steps(done) with { Acceptance = [Case("x.one"), Case("x.two")] },
        Verify(Result("x.one", "PASS"), Result("x.two", "PASS")),
        b =>
        {
            Assert.Equal("規格,鎖定測試,實作,驗證,整合,PR/MR", b.Text("DetailPhaseBar").Replace('\n', ','));
            Assert.Contains(progress, b.Text("DetailProgressText"), StringComparison.Ordinal);
            Assert.Equal("2/2", b.Text("DetailChecksCountText"));
            Assert.False(b.Shows("ProgressLine-17"));
            Assert.All(["Number-decisions", "Number-open", "Number-passed"], id => Assert.False(b.Shows(id)));
            Assert.True(b.Page.IsFinished);

            b.Click("DetailStepsToggle");
            Assert.Contains("Step 17", b.Text("ProgressLine-17"), StringComparison.Ordinal);
        });

    [Theory]
    [Trait("AC", "detail.finished-mr-link")]
    [InlineData("https://github.com/o/r/pull/29", "開啟 PR #29 ↗")]
    [InlineData("https://gitlab.example.com/g/p/-/merge_requests/17", "開啟 MR !17 ↗")]
    [InlineData("https://example.com/changes/latest", "開啟 PR/MR ↗")]
    public void TheLinkButton_NamesItAsItsPlatformDoes(string url, string button) => OneCardBench.Run(() => new OneCardBench(), null, b =>
    {
        var task = new ArchivedTask("20261201-old", "Old", "feat", "merged", Now.AddDays(-2), Now.AddDays(-1), url, null, "feat/old");
        var req = DetailProgressTests.Steps(17) with { Frontmatter = new Dictionary<string, string> { ["phase"] = "pr" } };
        b.Archive.Details[task.Id] = new ArchivedTaskDetail(task, req, Verify());
        b.Page.OpenFinishedAsync(task.Id).GetAwaiter().GetResult();
        ViewHost.Drain();

        Assert.Equal(button, b.Page.OpenPrText);
    });

    [Fact]
    [Trait("AC", "detail-finished.same-parts")]
    public void AnAbandonedOne_SaysWhereItStopped_AndItsFailedCheckIsAtTheTop() => Run(
        "abandoned",
        DetailProgressTests.Steps(10) with { Acceptance = [Case("x.one")] },
        Verify(Result("x.one", "FAIL")),
        b =>
        {
            Assert.Equal("停在第 11 步，共 17 步", b.Text("DetailProgressText"));
            Assert.Contains("1 個驗收沒有通過", b.Text("DetailException-Checks"), StringComparison.Ordinal);
            Assert.True(b.Top("DetailExceptions") < b.Top("SummaryGoal"));
        });
}
