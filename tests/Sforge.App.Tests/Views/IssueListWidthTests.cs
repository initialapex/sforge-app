using System.Windows;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.AppBench;

namespace Sforge.App.Tests.Views;

/// <summary>The list of issues gets narrower with the window, and every row with it.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class IssueListWidthTests
{
    [Fact]
    [Trait("AC", "issues.group-list")]
    public void ANarrowerWindow_KeepsTheButtonsOfTheRowsInSight() => InGroup(
        b => b.Issues.Set(A, [.. Enumerable.Range(1, 40).Select(n => (n, $"Issue {n} with a title that takes all of the row", Now.AddHours(-n)))]),
        b =>
        {
            var window = Window.GetWindow(b["NavIssues"])!;
            window.Width = 1280;
            b.Click("NavIssues");
            b.WaitFor("IssueStart-app-1");
            ViewHost.Drain();
            var wide = b.Place("IssuesList").Width;

            window.Width = 800;
            ViewHost.Drain();

            Assert.True(b.Place("IssuesList").Width < wide);
            Assert.InRange(b.Place("IssueStart-app-1").Right, 0, b.Place("IssuesList").Right);
        });
}
