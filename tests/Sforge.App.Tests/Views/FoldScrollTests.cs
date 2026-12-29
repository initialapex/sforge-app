using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.PermissionCardHarness;

namespace Sforge.App.Tests.Views;

/// <summary>A folded content keeps its first lines in view, and the wheel over it scrolls the page.</summary>
public sealed class FoldScrollTests
{
    [Theory]
    [InlineData("Write")]
    [InlineData("Edit")]
    [Trait("AC", "permission-card.long-content")]
    public void TheWheel_IsLeftToThePage(string tool) => AppResources.Run(() =>
    {
        var h = new PermissionCardHarness();
        var page = h.Page();
        using var shown = new ShownPage(page);
        var lines = string.Join("\n", Enumerable.Range(1, 60).Select(i => $"line {i}"));
        object input = tool == "Write"
            ? new { file_path = @"C:\r\a.cs", content = lines }
            : new { file_path = @"C:\r\a.cs", old_string = "x", new_string = lines };
        h.Ask(Request("p", tool, input, PermissionRisk.Unchecked));
        ShownPage.Settle();
        var box = DetailLayout.Descendants(shown.View).OfType<TextBoxBase>().Single(b => b.IsVisible && b.ExtentHeight > 230);
        Assert.InRange(box.ActualHeight, 200, 230.5);

        var reachedThePage = false;
        ((UIElement)box.Parent).MouseWheel += (_, e) => reachedThePage = !e.Handled;
        // The input manager sends the bubbling event only when nobody took the preview.
        var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = UIElement.PreviewMouseWheelEvent };
        box.RaiseEvent(wheel);
        if (!wheel.Handled)
        {
            wheel.RoutedEvent = UIElement.MouseWheelEvent;
            box.RaiseEvent(wheel);
        }

        ShownPage.Settle();

        Assert.Equal((true, 0.0), (reachedThePage, box.VerticalOffset));
    });
}
