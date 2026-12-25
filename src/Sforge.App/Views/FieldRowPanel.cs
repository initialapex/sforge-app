using System.Windows;
using System.Windows.Controls;

namespace Sforge.App.Views;

/// <summary>A field's name and value: side by side, with the names of all rows in one column, or the value below in a narrow card.</summary>
public sealed class FieldRowPanel : Panel
{
    private const double NameWidth = 132;
    private const double LeastWidth = 440;

    protected override Size MeasureOverride(Size availableSize)
    {
        var (name, value) = (InternalChildren[0], InternalChildren[1]);
        var isWide = availableSize.Width >= LeastWidth;
        name.Measure(new Size(isWide ? NameWidth : availableSize.Width, double.PositiveInfinity));
        value.Measure(new Size(isWide ? availableSize.Width - NameWidth : availableSize.Width, double.PositiveInfinity));
        return isWide
            ? new Size(NameWidth + value.DesiredSize.Width, Math.Max(name.DesiredSize.Height, value.DesiredSize.Height))
            : new Size(Math.Max(name.DesiredSize.Width, value.DesiredSize.Width), name.DesiredSize.Height + value.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (name, value) = (InternalChildren[0], InternalChildren[1]);
        if (finalSize.Width >= LeastWidth)
        {
            name.Arrange(new Rect(0, 0, NameWidth, finalSize.Height));
            value.Arrange(new Rect(NameWidth, 0, finalSize.Width - NameWidth, finalSize.Height));
        }
        else
        {
            name.Arrange(new Rect(0, 0, finalSize.Width, name.DesiredSize.Height));
            value.Arrange(new Rect(0, name.DesiredSize.Height, finalSize.Width, value.DesiredSize.Height));
        }

        return finalSize;
    }
}
