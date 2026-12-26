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

    private static void Open(InPlaceBench b, string button)
    {
        b.Click(button);
        InPlaceBench.Until(() => ReferenceEquals(b.H.Shell.CurrentViewModel, b.H.Detail), "The detail page");
    }

    private static void ThreeWait(InPlaceBench b)
    {
        b.H.Put(A, new Shop("a1"), new Shop("a2"), new Shop("a3"));
        b.AskCommand(A, "a1", "p1");
        b.AskCommand(A, "a2", "p2");
        b.AskCommand(A, "a3", "p3");
    }

    [Fact]
    public void AfterAnAnswer_NextIsTheRowThatStoodBelow() => InPlaceBench.Run(ThreeWait, b =>
    {
        Open(b, "OverviewOpen-app-a2");

        // Answered, the row goes below those that wait.
        b.Click("DetailPermissionAllow-p2");

        Assert.Contains("Title a3", b.Text(NextButton), StringComparison.Ordinal);
    });

    [Fact]
    public void AStoppedAgent_IsNotNext() => InPlaceBench.Run(
        b =>
        {
            b.H.Put(A, new Shop("a1"), new Shop("a2"));
            b.AskCommand(A, "a1", "p1");
            b.Stop(A, "a2");
        },
        b =>
        {
            Open(b, "OverviewOpen-app-a1");

            Assert.False(b.Shows(NextButton));
            Assert.True(b.Shows("DetailNextNoneText"));
        });

    [Fact]
    public void WhenTheLastOneGoes_TheFocusLeavesTheButton() => InPlaceBench.Run(ThreeWait, b =>
    {
        Open(b, "OverviewOpen-app-a1");
        b.Withdraw("p2");
        b.Focus(NextButton);

        b.Withdraw("p3");

        Assert.False(b.Shows(NextButton));
        Assert.True(Keyboard.FocusedElement is System.Windows.FrameworkElement { IsVisible: true } focused && b["DetailWaitCard"].IsAncestorOf(focused));
    });

    [Fact]
    public void Next_AsksForTheFocusOnTheTitleOfWhatWaitsThere() => InPlaceBench.Run(ThreeWait, b =>
    {
        Open(b, "OverviewOpen-app-a1");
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
    public void Next_WithoutACard_PutsTheFocusOnTheBanner(string next, bool isDeferred) => InPlaceBench.Run(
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
            Open(b, "OverviewOpen-app-a1");
            b.H.Window.TitleFocusRequested += (_, matter) => 
                b["DetailTitle"].Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => TitleFocus.Move(PresentationSource.FromVisual(b["DetailTitle"])!.RootVisual, matter));

            b.Next();

            Assert.Equal("a2", b.H.Detail.WorkspaceId);
            Assert.Equal("NowText", ViewHost.Focused);
        });

    [Fact]
    public void Next_HasAGapToTheButtonsBelow_ThatStaysWhenNothingWaits() => InPlaceBench.Run(ThreeWait, b =>
    {
        Open(b, "OverviewOpen-app-a1");
        var buttons = b.Top("DetailOpenFolder");
        var gap = buttons - b.Top(NextButton) - b[NextButton].ActualHeight;
        Assert.True(gap >= 8, $"The gap is {gap}.");
        Assert.Equal(b.Top(NextButton), b.Top("DetailBack"));

        b.Withdraw("p2");
        b.Withdraw("p3");

        Assert.Equal(buttons, b.Top("DetailOpenFolder"));
    });

    [Fact]
    public void AfterBack_ALaterVisitOfTheList_OpensAsAlways() => InPlaceBench.Run(ThreeWait, b =>
    {
        Open(b, "OverviewOpen-app-a3");
        b.Click("DetailBack");
        Assert.Equal("OverviewWorkspace-app-a3", ViewHost.Focused);

        b.ShowList();
        b.ShowOverview();

        Assert.Equal("OverviewWorkspace-app-a1", ViewHost.Focused);
    });

    [Fact]
    public void BackToTheOverview_SelectsItInTheRail() => InPlaceBench.Run(ThreeWait, b =>
    {
        Open(b, "OverviewOpen-app-a1");
        Assert.Same(b.H.Rail("NavWorkspaces"), b.H.Shell.SelectedNavigationItem);

        b.Click("DetailBack");

        Assert.Same(b.H.Rail("NavOverview"), b.H.Shell.SelectedNavigationItem);
    });
}
