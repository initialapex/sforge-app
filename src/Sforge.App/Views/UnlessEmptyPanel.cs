using System.Windows;
using System.Windows.Controls;

namespace Sforge.App.Views;

/// <summary>A border that takes no room and draws nothing while nothing in it shows, whatever its margin and padding are.</summary>
public sealed class UnlessEmptyPanel : Panel
{
    public UnlessEmptyPanel() => ClipToBounds = true;

    protected override Size MeasureOverride(Size availableSize)
    {
        var border = (Border)InternalChildren[0];
        border.Measure(availableSize);
        return border.Child.DesiredSize.Height > 0 ? border.DesiredSize : default;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        InternalChildren[0].Arrange(new Rect(finalSize));
        return finalSize;
    }
}
