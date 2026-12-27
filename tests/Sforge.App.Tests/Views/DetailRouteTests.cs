using System.Windows;
using System.Windows.Input;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>The way through the detail page where the lists change behind it (next-order, back-to-origin decisions).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class DetailRouteTests
{
    private const string NextButton = "DetailNextWaiting";

    private static void ThreeWait(PagesBench b)
    {
        b.H.Put(A, new Shop("a1"), new Shop("a2"), new Shop("a3"));
        b.AskCommand(A, "a1", "p1");
        b.AskCommand(A, "a2", "p2");
        b.AskCommand(A, "a3", "p3");
    }

    [Fact]
    public void AfterAnAnswer_NextIsTheRowThatStoodBelow() => PagesBench.Run(ThreeWait, b =>
    {
        b.Open("WorkspaceOpen-app-a2");

        // Answered, the row goes below those that wait.
        b.Click("DetailPermissionAllow-p2");

        Assert.Contains("Title a3", b.Text(NextButton), StringComparison.Ordinal);
    });

    [Fact]
    public void AStoppedAgent_IsNotNext() => PagesBench.Run(
        b =>
        {
            b.H.Put(A, new Shop("a1"), new Shop("a2"));
            b.AskCommand(A, "a1", "p1");
            b.Stop(A, "a2");
        },
        b =>
        {
            b.Open("WorkspaceOpen-app-a1");

            Assert.False(b.Shows(NextButton));
            Assert.True(b.Shows("DetailNextNoneText"));
        });

    [Fact]
    public void WhenTheLastOneGoes_TheFocusLeavesTheButton() => PagesBench.Run(ThreeWait, b =>
    {
        b.Open("WorkspaceOpen-app-a1");
        b.Withdraw("p2");
        b.Focus(NextButton);

        b.Withdraw("p3");

        Assert.False(b.Shows(NextButton));
        Assert.True(Keyboard.FocusedElement is System.Windows.FrameworkElement { IsVisible: true } focused && b["DetailWaitCard"].IsAncestorOf(focused));
    });

    [Fact]
    public void Next_AsksForTheFocusOnTheTitleOfWhatWaitsThere() => PagesBench.Run(ThreeWait, b =>
    {
        b.Open("WorkspaceOpen-app-a1");
        List<string?> asked = [];
        b.H.Window.TitleFocusRequested += (_, matter) => asked.Add(matter);

        b.Next();

        Assert.Equal("a2", b.H.Detail.WorkspaceId);
        Assert.Equal([b.H.Detail.WaitCard.Item!.Matter], asked);
    });

    // What waits there has no card: the banner says it.
    [Theory]
    [InlineData("failed", false)]
    [InlineData("failed", true)]
    [InlineData("manual", false)]
    [InlineData("manual", true)]
    public void Next_WithoutACard_PutsTheFocusOnTheBanner(string next, bool isDeferred) => PagesBench.Run(
        b =>
        {
            if (isDeferred)
            {
                AppHub.Defer(b.Hub);
            }

            b.H.Put(A, new Shop("a1"), next == "manual" ? new Shop("a2", "verify") { ManualCases = 1 } : new Shop("a2"));
            b.AskCommand(A, "a1", "p1");
            if (next == "failed")
            {
                b.H.Fail(b.SessionOf(A, "a2"));
            }
        },
        b =>
        {
            b.Open("WorkspaceOpen-app-a1");
            b.H.Window.TitleFocusRequested += (_, matter) => 
                b["DetailTitle"].Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => TitleFocus.Move(PresentationSource.FromVisual(b["DetailTitle"])!.RootVisual, matter));

            b.Next();

            Assert.Equal("a2", b.H.Detail.WorkspaceId);
            Assert.Equal("NowText", ViewHost.Focused);
        });

    [Fact]
    public void Next_HasAGapToTheButtonsBelow_ThatStaysWhenNothingWaits() => PagesBench.Run(ThreeWait, b =>
    {
        b.Open("WorkspaceOpen-app-a1");
        var buttons = b.Top("DetailOpenFolder");
        var gap = buttons - b.Top(NextButton) - b[NextButton].ActualHeight;
        Assert.True(gap >= 8, $"The gap is {gap}.");
        Assert.Equal(b.Top(NextButton), b.Top("DetailBack"));

        b.Withdraw("p2");
        b.Withdraw("p3");

        Assert.Equal(buttons, b.Top("DetailOpenFolder"));
    });

    [Fact]
    public void AfterBack_ALaterVisitOfTheList_OpensAsAlways() => PagesBench.Run(ThreeWait, b =>
    {
        b.Open("WorkspaceOpen-app-a3");
        b.Click("DetailBack");
        Assert.Equal("WorkspaceSurface-app-a3", ViewHost.Focused);

        b.H.Shell.Show("NavChat");
        ViewHost.Drain();
        b.ShowList();

        Assert.Equal("NewTaskBox", ViewHost.Focused);
    });
}
