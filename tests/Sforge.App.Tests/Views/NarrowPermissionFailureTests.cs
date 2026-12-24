using System.Windows;
using System.Windows.Controls;
using MaterialDesignThemes.Wpf;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using Sforge.App.Views;
using Sforge.App.Views.Web;
using static Sforge.App.Tests.Fakes.DetailHarness;
using static Sforge.App.Tests.Fakes.StopHarness;
using static Sforge.App.Tests.Views.DetailLayout;

namespace Sforge.App.Tests.Views;

/// <summary>The permission card, the failure strip and the mockup beside them in a narrow window.</summary>
public sealed class NarrowPermissionFailureTests
{
    // The height below the title bar of a window 850 high.
    private const double Height = 804;

    private static readonly string LongLine = "Error: " + string.Concat(Enumerable.Repeat("a very long last line that has to wrap or be cut in a narrow banner ", 4)).Trim();

    /// <summary>The composition control of WebView2 ends the app when it gets no height or no width.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(600, 0)]
    [InlineData(0, 400)]
    public void TheWebViewHost_NeverGivesItsBrowserNoSize(double width, double height) => AppResources.Run(() =>
    {
        var browser = new Border();
        var parent = new Grid { Children = { new MockupWebView { Content = browser } } };

        parent.Measure(new Size(width, height));
        parent.Arrange(new Rect(0, 0, width, height));
        parent.UpdateLayout();

        Assert.True(browser.ActualWidth >= 1 && browser.ActualHeight >= 1, $"The browser has {browser.RenderSize}.");
    });
}
