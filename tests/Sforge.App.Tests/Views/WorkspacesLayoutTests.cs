using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Review;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;

namespace Sforge.App.Tests.Views;

/// <summary>The rows of the workspaces as the view draws them: what a workspace waits for is never cut off (stop-reason-place decision).</summary>
[Collection(nameof(KeyboardFocusCollection))]
public sealed class WorkspacesLayoutTests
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
        var page = new WorkspacesViewModel(
            h.Hub, new FakeWorkspaceSource(), new Localizer(locale), h.Time, null, null, null, h.Links, null, null, null, h.Open, files: h.Files);
        using var host = new ViewHost(new WorkspacesView { DataContext = page }, 1000);

        var (state, why) = ((TextBlock)host["WorkspaceState-a-a1"], (TextBlock)host["WorkspaceReason-a-a1"]);
        Assert.Equal((waiting, reason ?? page.Rows()[0].ReasonText), (state.Text, why.Text));
        foreach (var text in (TextBlock[])[state, why])
        {
            for (DependencyObject at = text; at is not KeptItemsControl; at = VisualTreeHelper.GetParent(at))
            {
                if (at is FrameworkElement element && LayoutInformation.GetLayoutClip(element) is { } clip)
                {
                    var box = text.TransformToAncestor(element).TransformBounds(new Rect(text.RenderSize));
                    Assert.True(clip.Bounds.Contains(box), $"{text.Text} {box} is cut by {element} at {clip.Bounds}.");
                }
            }
        }

        var other = (TextBlock)host["WorkspaceState-a-a2"];
        Assert.Equal(idle, other.Text);
        Assert.Equal(state.TranslatePoint(default, host.View).X, other.TranslatePoint(default, host.View).X);
    });
}
