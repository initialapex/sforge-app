using System.Windows;
using System.Windows.Controls;

namespace Sforge.App.Views.Chrome;

/// <summary>
/// The left part of the title bar, four children side by side: the app name, the version, the divider, and the repository
/// button. When they do not fit, <see cref="VersionRoom"/> says who gives way; a DockPanel would always cut the last one.
/// </summary>
public sealed class TitleBarPanel : Panel
{
    private const double VersionGap = 8;

    // What the version was given, which can be a little more than its cut text needs; 0 while it is hidden.
    private double _versionWidth;

    /// <summary>The text in the repository button: what the button can give up. Its padding and chevron keep their width.</summary>
    internal FrameworkElement? RepositoryName { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        var free = new Size(double.PositiveInfinity, availableSize.Height);
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(free);
        }

        var (name, version, divider, repository) = (InternalChildren[0], InternalChildren[1], InternalChildren[2], InternalChildren[3]);
        double? repositoryName = repository.Visibility == Visibility.Collapsed ? null : RepositoryName?.DesiredSize.Width ?? 0;
        var repositoryRest = repository.DesiredSize.Width - (repositoryName ?? 0);
        var room = availableSize.Width - name.DesiredSize.Width - divider.DesiredSize.Width - repositoryRest;
        var widths = VersionRoom.Share(room, version.DesiredSize.Width, VersionGap, repositoryName);

        _versionWidth = widths.Version;

        // Hidden, not collapsed: a hidden version is still measured, so it comes back when there is room again.
        version.SetCurrentValue(VisibilityProperty, _versionWidth > 0 ? Visibility.Visible : Visibility.Hidden);
        version.Measure(new Size(_versionWidth, availableSize.Height));
        repository.Measure(new Size(repositoryRest + widths.RepositoryName, availableSize.Height));

        return new Size(
            name.DesiredSize.Width + VersionWithGap + divider.DesiredSize.Width + repository.DesiredSize.Width,
            InternalChildren.Cast<UIElement>().Max(c => c.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var left = 0d;
        foreach (UIElement child in InternalChildren)
        {
            var (width, taken) = child == InternalChildren[1]
                ? (_versionWidth, VersionWithGap)
                : (child.DesiredSize.Width, child.DesiredSize.Width);
            left += taken;
            child.Arrange(new Rect(left - width, 0, width, finalSize.Height));
        }

        return finalSize;
    }

    private double VersionWithGap => _versionWidth > 0 ? VersionGap + _versionWidth : 0;
}
