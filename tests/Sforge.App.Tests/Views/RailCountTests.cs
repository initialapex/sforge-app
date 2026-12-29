using System.Windows;
using System.Windows.Media;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.AppBench;

namespace Sforge.App.Tests.Views;

/// <summary>What waits is read on the rail from every page, also where the app opens.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class RailCountTests
{
    private static double OpacityOf(DependencyObject? element)
    {
        var opacity = 1.0;
        for (; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            opacity *= element is UIElement e ? e.Opacity : 1;
        }

        return opacity;
    }

    [Theory]
    [InlineData("NewTaskButton", false)]
    [InlineData("NavWorkspaces", true)]
    [Trait("AC", "home.landing")]
    public void TheCounts_HaveTheirFullColors_WhileOnlyTheirItemsAreDimmed(string page, bool isShown) => InGroup(b => b.Ask(b.Chat(A, "Which one?"), "q1"), b =>
    {
        b.WaitFor("HomePage");
        b.Click(page);

        Assert.Equal((1, 1), (OpacityOf(b["NavWorkspacesCount"]), OpacityOf(b["NavChatCount"])));
        var title = Find(b["NavWorkspaces"], "工作區");
        Assert.Equal(isShown ? 1 : 0.52, OpacityOf(title), 3);
        Assert.Equal(0.52, OpacityOf(Find(b["NavIssues"], "Issues")), 3);
        Assert.Equal(1, OpacityOf(Find(b["NewTaskButton"], "新工作")));
    });

    private static System.Windows.Controls.TextBlock? Find(DependencyObject root, string text)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child is System.Windows.Controls.TextBlock block && block.Text == text ? block : Find(child, text)) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
