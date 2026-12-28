using System.Windows;
using System.Windows.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.StageScene;

namespace Sforge.App.Tests.Views;

/// <summary>The focus goes to the status when what had it is gone, or when what waits has no card; and the header stays whole in a small window.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class StageFocusTests
{
    private const string Sentence = "status-sentence";

    [Fact]
    public void AnAnsweredPermission_GivesItsFocusToTheSentence_AndTheNextOneIsNotAnsweredByEnter() => Run((b, s) =>
    {
        s.AskPermission("v", "p");
        b.Focus("DetailPermissionAllow-p");
        b.Pass(TimeSpan.FromSeconds(2));
        Press(Key.Enter);
        Assert.Equal(["p"], b.Answered);
        s.Resolve("p");
        Assert.Equal(Sentence, ViewHost.Focused);

        s.AskPermission("v", "r");
        Assert.Equal(Sentence, ViewHost.Focused);
        Press(Key.Enter);
        b.Pass(TimeSpan.FromSeconds(10));
        Assert.Equal(["p"], b.Answered);
        Assert.True(b.Shows("DetailWaitCard"));
    });

    [Fact]
    public void AButtonThatGoesAway_GivesItsFocusToTheSentence() => Run(
        (b, s) =>
        {
            var ask = DecisionBench.AskOf("r", new AskedQuestion("PR", "PR is open: https://github.com/o/r/pull/62. Merged?", new("已合併，結案"), new("要再改"))) with { SessionId = s.Session };
            b.Hub.Apply(new PermissionRequested(ask, AppBench.Now));
            s.Resolve("r");
            s.EndTurn();
            b.Focus("DetailMergedButton");

            b.Hub.Apply(new MessageSent(s.Session, "go", b.Time.GetUtcNow()));
            ViewHost.Drain();

            Assert.False(b.Shows("DetailMergedButton"));
            Assert.Equal(Sentence, ViewHost.Focused);
        },
        new BenchWork(Id, "pr"));

    [Fact]
    public void Next_WithoutACard_PutsTheFocusOnTheSentence() => Run((b, s) =>
    {
        s.Crash();
        b.Click("NavIssues");

        b.Shortcut(Key.F8);

        Assert.StartsWith("lead 異常結束", b.NameOf("status-text"), StringComparison.Ordinal);
        Assert.Equal(Sentence, ViewHost.Focused);
    });

    [Theory]
    [InlineData(800, 500)]
    [InlineData(1280, 500)]
    [InlineData(1280, 800)]
    public void TheHeaderAndTheStatus_ShowTheirButtons(double width, double height) => Run((b, s) =>
    {
        b.Resize(width, height);
        s.AskTwo();

        Assert.True(b.Place("DetailTitle").Height < 60, "The title is a narrow column.");
        foreach (var id in new[] { "DetailOpenFolder", "DetailOpenTerminal", "DetailAbandon", "status-go" })
        {
            var place = b.Place(id);
            Assert.True(place is { Width: > 0, Height: > 0 } && place.Left >= 0 && place.Right <= b.WindowWidth, $"{id} {place} is cut.");
        }
    });
}
