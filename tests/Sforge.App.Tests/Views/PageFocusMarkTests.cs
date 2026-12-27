using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.AppBench;

namespace Sforge.App.Tests.Views;

/// <summary>
/// The dotted mark of the keyboard focus: it says which control the keys go to, so nothing draws it around a whole page, and
/// around a title it is as wide as the title.
/// </summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class PageFocusMarkTests
{
    [Theory]
    [InlineData("chat", "DetailShowChat")]
    [InlineData("content", "DetailShowContent")]
    [InlineData("close", "DetailCloseConfirm")]
    public void A_page_that_the_focus_falls_back_to_has_no_mark(string way, string button) => InGroup(
        b => b.Put(A, new BenchWork("w1"), new BenchWork("done", "pr") { IsMerged = true }),
        b =>
        {
            b.Click("NavWorkspaces");
            b.Click(way == "close" ? "WorkspaceOpen-app-done" : "WorkspaceOpen-app-w1");
            if (way == "content")
            {
                b.Click("DetailShowChat");
            }
            else if (way == "close")
            {
                b.Click("DetailClose");
            }

            b.WaitFor(button);
            b.Click(button);

            Until(() => (Keyboard.FocusedElement as FrameworkElement)?.IsAncestorOf(b["WorkspacesPageTitle"]) == true, "The focus on what is around the page");
            var focused = Assert.IsAssignableFrom<FrameworkElement>(Keyboard.FocusedElement);
            Assert.Null(focused.FocusVisualStyle);
        });

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 500)]
    public void The_mark_of_the_banner_title_is_as_wide_as_its_text(double width, double height) => InGroup(
        b =>
        {
            b.Put(A, new BenchWork("w1"));
            b.AskIn(A, "w1", "q1");
        },
        b =>
        {
            b.Shortcut(Key.F8);
            b.Resize(width, height);

            Assert.Equal("DetailWaitCardTitleText", Focused);
            AssertHugsItsText();
        });

    [Theory]
    [InlineData("WorkspaceOpen-app-w1")]
    [InlineData("WorkspaceChat-app-w1")]
    public void The_mark_of_the_page_title_is_as_wide_as_its_text(string open) => InGroup(
        b => b.Put(A, new BenchWork("w1")),
        b =>
        {
            b.Click("NavWorkspaces");
            b.Click(open);
            TitleFocus.Move(Window.GetWindow(b["DetailTitle"]), null);

            Assert.Equal("DetailTitle", Focused);
            AssertHugsItsText();
        });

    private static void AssertHugsItsText()
    {
        var title = Assert.IsType<TextBlock>(Keyboard.FocusedElement);
        Assert.InRange(title.ActualWidth, 1, title.DesiredSize.Width - title.Margin.Left - title.Margin.Right + 1);
    }
}
