using System.Windows;
using System.Windows.Controls;
using Sforge.App.Tests.Brand;
using Sforge.App.Views.Chrome;

namespace Sforge.App.Tests.Views;

/// <summary>The left part of the title bar lays its children out by <see cref="VersionRoom"/> while the window changes its width.</summary>
public sealed class TitleBarPanelTests
{
    // The parts: a name of 50, a version of 170, a divider of 25, and a button of 30 around a repository name of 100.
    private readonly record struct Parts(TitleBarPanel Panel, Button Version, Border Divider, Button Repository);

    [Fact]
    public void ANarrowPanel_HidesTheVersion_AndAWideOneBringsItBack() => AppResources.Run(() =>
    {
        var parts = Create();

        // 50 + 8 + 170 + 25 + 130: everything fits.
        Layout(parts, 383);
        Assert.Equal((Visibility.Visible, 58d, 170d), (parts.Version.Visibility, Left(parts, parts.Version), parts.Version.ActualWidth));
        Assert.Equal((253d, 130d), (Left(parts, parts.Repository), parts.Repository.ActualWidth));

        // 100 less: the version gives them.
        Layout(parts, 283);
        Assert.Equal((Visibility.Visible, 70d), (parts.Version.Visibility, parts.Version.ActualWidth));
        Assert.Equal((153d, 130d), (Left(parts, parts.Repository), parts.Repository.ActualWidth));

        // Too narrow for both: no version, and no gap in its place.
        Layout(parts, 200);
        Assert.Equal(Visibility.Hidden, parts.Version.Visibility);
        Assert.Equal((75d, 125d), (Left(parts, parts.Repository), parts.Repository.ActualWidth));

        Layout(parts, 383);
        Assert.Equal((Visibility.Visible, 170d), (parts.Version.Visibility, parts.Version.ActualWidth));
    });

    [Fact]
    public void WithoutARepository_TheVersionHasTheRoom() => AppResources.Run(() =>
    {
        var parts = Create();
        parts.Divider.Visibility = parts.Repository.Visibility = Visibility.Collapsed;

        Layout(parts, 228);

        Assert.Equal((Visibility.Visible, 58d, 170d), (parts.Version.Visibility, Left(parts, parts.Version), parts.Version.ActualWidth));
    });

    private static Parts Create()
    {
        var repositoryName = Shrinking(100);
        var parts = new Parts(new TitleBarPanel { RepositoryName = repositoryName }, Plain(Shrinking(170)), new Border { Width = 25 }, Plain(new Border
        {
            Padding = new Thickness(10, 0, 20, 0),
            Child = repositoryName,
        }));
        foreach (var child in new UIElement[] { new Border { Width = 50 }, parts.Version, parts.Divider, parts.Repository })
        {
            parts.Panel.Children.Add(child);
        }

        return parts;
    }

    // As wide as it may be up to its own width, like a text that is trimmed.
    private static Border Shrinking(double width) => new() { Child = new Grid { ColumnDefinitions = { new ColumnDefinition { MaxWidth = width } }, Children = { new Border { Width = width } } } };

    private static Button Plain(UIElement content) => new()
    {
        Content = content,
        Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) },
    };

    private static void Layout(Parts parts, double width)
    {
        parts.Panel.Measure(new Size(width, 46));
        parts.Panel.Arrange(new Rect(0, 0, width, 46));
    }

    private static double Left(Parts parts, UIElement child) => child.TranslatePoint(default, parts.Panel).X;
}
