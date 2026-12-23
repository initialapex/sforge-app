using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;

namespace Sforge.App.Tests.Views;

/// <summary>The workspace rows of 總覽 as the view draws them: what a workspace waits for is never cut off (stop-reason-place decision).</summary>
public sealed class OverviewLayoutTests
{
    [Theory]
    [InlineData(AppLocale.TraditionalChinese, "等你", "等你審查 mockup v2", "閒置")]
    [InlineData(AppLocale.English, "Waiting for you", null, "Idle")]
    public void TheState_IsDrawnWhole_AndTheStatesOfAllRowsStartInLine(AppLocale locale, string waiting, string? reason, string idle) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        using var h = new GroupHarness();
        h.Open.Open(GroupHarness.Group);
        h.Open.Enter(GroupHarness.A);
        h.Hub.Apply(new RepositoryOpened(GroupHarness.A, GroupHarness.Now));
        h.Hub.Apply(new WorkspacesListed([GroupHarness.Ws(GroupHarness.A, "a1", "spec"), GroupHarness.Ws(GroupHarness.A, "a2")], GroupHarness.Now));
        var stop = new ReviewStop("mockup-v2", ReviewStopKind.Mockup, 2, "x.html", null, GroupHarness.Now);
        h.Hub.Apply(new DetailsRead("a1", GroupHarness.Asks("a1", 0).Req, null, GroupHarness.Now) { Stops = [stop] });
        var view = new OverviewView { DataContext = new OverviewViewModel(h.Hub, h.Open, h.Issues, h.Files, new Localizer(locale), h.Time) };

        var size = new Size(1000, 900);
        view.Measure(size);
        view.Arrange(new Rect(size));
        view.UpdateLayout();

        var texts = Descendants(view).OfType<TextBlock>().ToList();
        var state = Assert.Single(texts, t => t.Text == waiting);
        reason ??= Assert.IsAssignableFrom<OverviewViewModel>(view.DataContext).Workspaces[0].ReasonText;
        var why = Assert.Single(texts, t => t.Text == reason);
        foreach (var text in (TextBlock[])[state, why])
        {
            for (DependencyObject at = text; at is not RowList; at = VisualTreeHelper.GetParent(at))
            {
                Assert.Null(at is FrameworkElement element ? System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(element) : null);
            }
        }

        Assert.Equal(Left(state, view), Left(Assert.Single(texts, t => t.Text == idle), view));
    });

    private static double Left(TextBlock text, UIElement view) => text.TranslatePoint(default, view).X;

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
