using System.Windows.Input;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.DecisionBench;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>返回 of the detail page goes where the developer came from, at the same place (back-to-origin, back-key decisions).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class DetailBackTests
{
    private const string Back = "DetailBack";

    // Fourteen rows that wait, more than the window shows; b10 is among those below its edge.
    private static void ManyRows(InPlaceBench b)
    {
        b.H.Put(A, new Shop("a1"));
        b.H.Put(B, [.. Enumerable.Range(1, 14).Select(i => new Shop("b" + i))]);
        for (var i = 1; i <= 14; i++)
        {
            b.AskCommand(B, "b" + i, "p" + i);
        }

        b.AskCommand(A, "a1", "pa");
    }

    // Opens a row from a list that is scrolled to it, and returns how far.
    private static double OpenScrolled(InPlaceBench b, string open)
    {
        b.Focus(open);
        var offset = b.Scroller.VerticalOffset;
        Assert.True(offset > 0, "The list is not scrolled.");
        ViewHost.Press(Key.Enter);
        InPlaceBench.Until(() => ReferenceEquals(b.H.Shell.CurrentViewModel, b.H.Detail), "The detail page");
        return offset;
    }

    // ---------- detail-back.origin ----------

    [Fact]
    [Trait("AC", "detail-back.origin")]
    public void FromTheOverview_BackIsTheOverview_AtTheSamePlace() => InPlaceBench.Run(
        ManyRows,
        b =>
        {
            var offset = OpenScrolled(b, "OverviewOpen-tools-b10");
            Assert.Equal("‹ 回總覽", b.Text(Back));

            b.Click(Back);

            Assert.Same(b.H.Overview, b.H.Shell.CurrentViewModel);
            Assert.Equal(offset, b.Scroller.VerticalOffset, 1.0);
            Assert.Equal("OverviewWorkspace-tools-b10", ViewHost.Focused);
        },
        height: 500);

    [Fact]
    [Trait("AC", "detail-back.origin")]
    public void FromTheWorkspaceList_BackIsTheList_AtTheSamePlace() => InPlaceBench.Run(
        ManyRows,
        b =>
        {
            b.ShowList();
            var offset = OpenScrolled(b, "WorkspaceOpen-tools-b10");
            Assert.Equal("‹ 回工作區", b.Text(Back));

            b.Click(Back);

            Assert.Same(b.H.Workspaces, b.H.Shell.CurrentViewModel);
            Assert.Equal(offset, b.Scroller.VerticalOffset, 1.0);
            Assert.Equal("WorkspaceToggle-tools-b10", ViewHost.Focused);
        },
        height: 500);

    [Fact]
    [Trait("AC", "detail-back.origin")]
    public void AfterTwoTimesNext_BackIsTheFirstPlace() => InPlaceBench.Run(
        ManyRows,
        b =>
        {
            var offset = OpenScrolled(b, "OverviewOpen-tools-b13");
            b.Next();
            InPlaceBench.Until(() => b.H.Detail.WorkspaceId == "b14", "The next workspace");
            b.Next();
            InPlaceBench.Until(() => b.H.Detail.WorkspaceId == "a1" && b.H.Window.RepositoryPath == A, "The workspace of app");

            b.Click(Back);

            Assert.Same(b.H.Overview, b.H.Shell.CurrentViewModel);
            Assert.Equal(offset, b.Scroller.VerticalOffset, 1.0);
            Assert.Equal("OverviewWorkspace-tools-b13", ViewHost.Focused);
        },
        height: 500);

    [Fact]
    [Trait("AC", "detail-back.origin")]
    public void WhenTheRowIsGone_TheRowInItsPlaceTakesTheFocus() => InPlaceBench.Run(
        b =>
        {
            b.H.Put(B, new Shop("b1"), new Shop("b2"), new Shop("b3"));
            b.AskCommand(B, "b1", "p1");
            b.AskCommand(B, "b2", "p2");
            b.AskCommand(B, "b3", "p3");
        },
        b =>
        {
            b.Click("OverviewOpen-tools-b2");
            InPlaceBench.Until(() => ReferenceEquals(b.H.Shell.CurrentViewModel, b.H.Detail), "The detail page");
            b.Next();
            InPlaceBench.Until(() => b.H.Detail.WorkspaceId == "b3", "The next workspace");
            b.Withdraw("p2");
            b.H.Put(B, new Shop("b1"), new Shop("b3"));

            b.Click(Back);

            Assert.Same(b.H.Overview, b.H.Shell.CurrentViewModel);
            Assert.Equal("OverviewWorkspace-tools-b3", ViewHost.Focused);
        });

    [Fact]
    [Trait("AC", "detail-back.origin")]
    public void FromAnotherPage_BackIsTheWorkspaceList() => InPlaceBench.Run(b => b.H.Put(A, new Shop("a1")), b =>
    {
        b.H.Shell.Show("NavChat");
        b.H.Shell.ShowUnder("NavWorkspaces", () => b.H.Detail.Open("a1"));
        ViewHost.Drain();
        Assert.Equal("‹ 回工作區", b.Text(Back));

        b.Click(Back);

        Assert.Same(b.H.Workspaces, b.H.Shell.CurrentViewModel);
    });

    // ---------- detail-back.alt-left ----------

    private static void OneQuestion(InPlaceBench b)
    {
        b.H.Put(A, new Shop("a1"));
        b.Ask(A, "a1", "q", Scope);
    }

    private static void Open(InPlaceBench b)
    {
        b.H.Shell.ShowUnder("NavWorkspaces", () => b.H.Detail.Open("a1"));
        ViewHost.Drain();
    }

    [Theory]
    [Trait("AC", "detail-back.alt-left")]
    [InlineData("DetailOpenFolder")]
    [InlineData("DetailTab-Spec")]
    public void AltLeft_OnAButtonOrATab_GoesBack(string focused) => InPlaceBench.Run(OneQuestion, b =>
    {
        Open(b);
        b.Focus(focused);

        ViewHost.Press(Key.Left, ModifierKeys.Alt);

        Assert.Same(b.H.Workspaces, b.H.Shell.CurrentViewModel);
    });

    [Fact]
    [Trait("AC", "detail-back.alt-left")]
    public void AltLeft_InATextBox_StaysThere() => InPlaceBench.Run(OneQuestion, b =>
    {
        const string Box = "DetailQuestionOtherText-q-0";
        Open(b);
        b.Click("DetailQuestionOther-q-0");
        b.Type(Box, "都不要");
        b.Focus(Box);

        ViewHost.Press(Key.Left, ModifierKeys.Alt);

        Assert.Same(b.H.Detail, b.H.Shell.CurrentViewModel);
        Assert.Equal("都不要", b.Typed(Box));
    });
}
