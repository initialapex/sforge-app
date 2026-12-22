using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.Views;

/// <summary>總覽 as it is drawn: one list, with the reason in the row.</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class OneListViewTests
{
    [Fact]
    [Trait("AC", "overview.one-row")]
    public void TheOverview_DrawsNoSeparateWaitingList_AndTheReasonInTheRow() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new OneListHarness();
        h.Open.Open(OneListHarness.Group);
        h.Open.Enter(A);
        h.Hub.Apply(new Sforge.App.Core.Hub.RepositoryOpened(A, Now));
        h.Put(A, new Shop("a-idle"));
        h.Put(B, new Shop("b-both") { Questions = 2 });
        h.Put(C);
        h.AskPermission(h.Agent(B, "b-both"));
        var view = new OverviewView { DataContext = h.Overview };
        view.Measure(new Size(1100, 6000));
        view.Arrange(new Rect(0, 0, 1100, 6000));
        view.UpdateLayout();
        var ids = Descendants(view).OfType<FrameworkElement>()
            .Where(e => e.ActualHeight > 0)
            .Select(AutomationProperties.GetAutomationId)
            .Where(id => id.Length > 0)
            .ToList();

        Assert.DoesNotContain(ids, id => id.StartsWith("OverviewWaiting-", StringComparison.Ordinal) || id is "OverviewWaitingTitle" or "OverviewWaitingList");
        Assert.Contains("OverviewWorkspacesList", ids);
        Assert.Contains("OverviewWorkspace-tools-b-both", ids);
        Assert.Contains("OverviewWorkspaceReason-tools-b-both", ids);
        Assert.Contains("OverviewWorkspaceOther-tools-b-both", ids);
        Assert.DoesNotContain("OverviewWorkspaceReason-app-a-idle", ids);
    });

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in Descendants(child))
            {
                yield return below;
            }
        }
    }
}
