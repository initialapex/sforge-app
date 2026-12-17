using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.Views;

/// <summary>The 驗收 tab as WorkspaceDetailView draws it, with the app's resources.</summary>
public sealed class VerifyTabViewTests
{
    [Fact]
    [Trait("AC", "verify-tab.passed-note-muted")]
    public void PassedNote_IsMuted_FailedNote_StaysRed() => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var h = new DetailHarness();
        h.List(Ws("w1", "verify"));
        h.Read(
            "w1",
            Req(cases: [Case("a"), Case("b")]),
            Verify(Result("a", "PASS+NOTES", note: "Works, with a note"), Result("b", "FAIL", note: "Broken")));
        var page = h.Create();
        page.Open("w1");

        var view = new WorkspaceDetailView { DataContext = page };
        view.Measure(new Size(1200, 4000));
        view.Arrange(new Rect(0, 0, 1200, 4000));
        view.UpdateLayout();

        Assert.Equal(BrushColor("App.Brush.Muted"), ForegroundOf(view, "CheckNote-a"));
        Assert.Equal(BrushColor("App.Brush.Failed"), ForegroundOf(view, "CheckNote-b"));
    });

    private static Color BrushColor(string key) => ((SolidColorBrush)Application.Current.FindResource(key)).Color;

    private static Color ForegroundOf(DependencyObject root, string automationId)
    {
        var block = Assert.Single(Descendants(root).OfType<TextBlock>(), t => AutomationProperties.GetAutomationId(t) == automationId);
        return Assert.IsType<SolidColorBrush>(block.Foreground).Color;
    }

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
