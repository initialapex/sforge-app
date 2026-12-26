using System.Windows;
using System.Windows.Input;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.DecisionBench;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>到下一件 of a row that has another matter: the focus goes to the title of that one, also over a hub that applies later.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class NextMatterFocusTests
{
    private const string Row1 = "OverviewWorkspace-tools-b1";
    private const string Next1 = "OverviewHandledNext-tools-b1";
    private const string Title = "DetailWaitCardTitleText";

    [Fact]
    public void AfterItEndedElsewhere_TabGoesToTheButton() => InPlaceBench.Run(
        b =>
        {
            b.H.Put(B, new Shop("b1"));
            b.AskCommand(B, "b1", "p1");
            b.AskCommand(B, "b1", "p2");
        },
        b =>
        {
            b.Click(Row1);
            b.Focus("DetailPermissionDeny-p1");
            b.Withdraw("p1");
            Assert.Equal("OverviewHandled-tools-b1", ViewHost.Focused);

            ((UIElement)Keyboard.FocusedElement).MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));

            Assert.Equal(Next1, ViewHost.Focused);
        });

    [Theory]
    [InlineData("command", false, false, Title)]
    [InlineData("command", true, false, Title)]
    [InlineData("command", true, true, Title)]
    [InlineData("question", true, true, Title)]
    [InlineData("open", true, true, Title)]
    [InlineData("manual", true, true, Title)]
    [InlineData("failure", true, true, "DetailFailureExitCode")]
    [InlineData("failure", false, false, "DetailFailureExitCode")]
    [InlineData("stopped", true, true, "DetailPausedText")]
    public void TheFocus_GoesToTheTitleOfTheNextMatter(string next, bool isDeferred, bool isWithdrawnWhileFocused, string expected) => InPlaceBench.Run(
        b =>
        {
            if (isDeferred)
            {
                AppHub.Defer(b.Hub);
            }

            b.H.Put(B, new Shop("b1", next == "manual" ? "verify" : "implement") { Questions = next == "open" ? 1 : 0, ManualCases = next == "manual" ? 1 : 0 }, new Shop("b2"));
            b.AskCommand(B, "b1", "p1");
            b.AskCommand(B, "b2", "p9");
        },
        b =>
        {
            b.Click(Row1);
            if (isWithdrawnWhileFocused)
            {
                b.Focus("DetailPermissionDeny-p1");
            }

            switch (next)
            {
                case "command": b.AskCommand(B, "b1", "p2"); break;
                case "question": b.Ask(B, "b1", "q", Scope); break;
                case "failure": b.H.Fail(b.SessionOf(B, "b1")); break;
                case "stopped": b.Stop(B, "b1"); break;
            }

            ViewHost.Drain();
            b.Withdraw("p1");
            ViewHost.Drain();
            Assert.True(b.Shows(Next1), "到下一件 does not show.");

            b.Enter(Next1);
            if (b.Shows(Next1))
            {
                b.Click(Next1);
            }

            Assert.Equal(expected, ViewHost.Focused);
        });
}
