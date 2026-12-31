using System.Windows;
using System.Windows.Controls;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The six phases, with where the developer's own checks come.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StagePhaseTests
{
    private static BenchWork InVerify => new(Id, "verify") { Cases = Cases, Verify = Verified(Cases) };

    private static string[] Phases(AppBench b) => b.Text("status-phase").Split('\n');

    [Fact]
    [Trait("AC", "stage.phases")]
    public void DonePhasesHaveACheck_AndTheManualChecksComeAfterVerify() => Run(
        (b, s) =>
        {
            s.Start("v", "verifier", "驗收案例");

            Assert.Equal(["規格 ✓", "鎖定測試 ✓", "實作 ✓", "驗證", "之後你驗收 2 項", "整合", "PR/MR"], Phases(b));
            Assert.StartsWith("進行中", b.NameOf("status-text"), StringComparison.Ordinal);
            Assert.True(WeightOf(b, "驗證") > WeightOf(b, "整合"));
        },
        InVerify);

    [Fact]
    [Trait("AC", "stage.phases")]
    public void OnceTheAgentsAreDone_TheChecksWaitForTheDeveloper() => Run(
        (b, s) =>
        {
            s.Start("v", "verifier", "驗收案例");
            s.End("v");
            var later = ColorOf(b);
            Assert.Equal("之後你驗收 2 項", b.Text("status-your-turn"));

            s.EndTurn();

            Assert.Equal("你驗收 2 項", b.Text("status-your-turn"));
            Assert.Equal("需要你 有 2 項要你手動驗收", b.NameOf("status-text"));
            Assert.Equal("前往驗收", b.Text("status-go"));
            Assert.Equal(Application.Current.FindResource("App.Brush.AttentionSmallText").ToString(), ColorOf(b));
            Assert.NotEqual(later, ColorOf(b));
        },
        InVerify);

    [Fact]
    [Trait("AC", "stage.phases")]
    public void ABackgroundCommand_DoesNotHideTheChecks() => Run(
        (b, s) =>
        {
            s.Command("c", "sforge-app for the check");
            s.EndTurn();

            Assert.Equal("你驗收 2 項", b.Text("status-your-turn"));
        },
        InVerify);

    [Fact]
    [Trait("AC", "stage.phases")]
    public void WithoutManualCases_OnlyThePhases() => Run(
        (b, _) =>
        {
            Assert.Equal(["規格", "鎖定測試", "實作", "驗證", "整合", "PR/MR"], Phases(b));
            Assert.False(b.Shows("status-your-turn"));
        },
        new BenchWork(Id, "spec"));

    [Fact]
    [Trait("AC", "detail-progress.one-line")]
    public void InEnglish_ThePhasesHaveTheirEnglishNames() => Run(
        (b, _) =>
        {
            var state = b.Hub.State;
            var stage = new StageBuilder(new Localizer(AppLocale.English), b.Time, state, state.Workspaces[0], true, TimeSpan.FromMinutes(10), new HashSet<string>()).Build();
            Assert.Equal(["Spec", "Lock tests", "Build", "Verify", "Integrate", "PR/MR"], stage.Phases.Select(p => p.Text));
        },
        new BenchWork(Id, "spec"));

    [Theory]
    [Trait("AC", "stage.phase-pr-mr")]
    [InlineData(AppLocale.TraditionalChinese, "規格,鎖定測試,實作,驗證,整合,PR/MR")]
    [InlineData(AppLocale.English, "Spec,Lock tests,Build,Verify,Integrate,PR/MR")]
    public void TheLastPhase_NamesThePrAndTheMr(AppLocale locale, string phases) => Run(
        (b, _) =>
        {
            var state = b.Hub.State;
            var stage = new StageBuilder(new Localizer(locale), b.Time, state, state.Workspaces[0], true, TimeSpan.FromMinutes(10), new HashSet<string>()).Build();
            Assert.Equal(phases, string.Join(',', stage.Phases.Select(p => p.Text)));
        },
        new BenchWork(Id, "spec"));

    private static TextBlock BlockOf(AppBench b, string text) =>
        DetailLayout.Descendants(b["status-phase"]).OfType<TextBlock>().Single(t => AppBench.TextOf(t) == text);

    private static int WeightOf(AppBench b, string text) => BlockOf(b, text).FontWeight.ToOpenTypeWeight();

    private static string ColorOf(AppBench b) => DetailLayout.Descendants(b["status-your-turn"]).Prepend(b["status-your-turn"]).OfType<TextBlock>().First().Foreground.ToString();
}
