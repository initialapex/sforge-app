using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.Views;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.Views;

/// <summary>
/// The shared decision card as the 規格 tab draws it (long-options-wrap): a long option wraps inside the card and
/// shows in full, a short one stays one line.
/// </summary>
public sealed class DecisionCardLayoutTests
{
    private static readonly string LongOption = string.Concat(Enumerable.Repeat("a long option that keeps going ", 7)).Trim();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALongOption_WrapsInsideTheCard_AShortOneStaysOneLine(bool answerable) => AppResources.Run(() =>
    {
        ViewLoadTests.EnsureAppResources();
        var h = new DetailHarness();
        h.List(Ws("w1", "spec"));
        h.Read("w1", Req(open: [Open("a", "Which one?", [LongOption + " | short"])]), Verify());
        if (answerable)
        {
            h.Hub.Apply(new AgentSessionOpened(Guid.NewGuid(), "w1", "w1-lead", Now));
        }

        var page = h.Create();
        page.Open("w1");
        var view = new WorkspaceDetailView { DataContext = page };
        view.Measure(new Size(700, 4000));
        view.Arrange(new Rect(0, 0, 700, 4000));
        view.UpdateLayout();

        var card = Element(view, "InboxCard-w1-a");
        var longOption = Element(view, "InboxCardOption-w1-a-0");
        var shortOption = Element(view, "InboxCardOption-w1-a-1");

        var cardBox = Bounds(card, view);
        var longBox = Bounds(longOption, view);
        Assert.True(cardBox.Contains(longBox), $"The long option {longBox} lies outside its card {cardBox}.");
        // A one-line pill is 36 high (its minimum), a read-only line about 19: several lines are clearly more.
        Assert.True(longBox.Height > 1.4 * Bounds(shortOption, view).Height, $"The long option is {longBox.Height} high: it does not wrap.");
        Assert.True(Bounds(shortOption, view).Height < 45, "The short option is more than one line.");
    });

    private static FrameworkElement Element(DependencyObject root, string automationId) =>
        Assert.Single(Descendants(root).OfType<FrameworkElement>(), e => AutomationProperties.GetAutomationId(e) == automationId && e.ActualHeight > 0);

    private static Rect Bounds(FrameworkElement element, Visual root) =>
        element.TransformToAncestor(root).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));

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
