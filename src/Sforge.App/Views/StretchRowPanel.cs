using System.Windows;
using System.Windows.Controls;

namespace Sforge.App.Views;

/// <summary>A line of parts side by side; the one at <see cref="Stretch"/> gives way when there is too little room for all.</summary>
public sealed class StretchRowPanel : Panel
{
    /// <summary>The index of the part that is cut, with an ellipsis of its own.</summary>
    public int Stretch { get; set; }

    /// <summary>The index of the part that is cut once <see cref="Stretch"/> has no room at all; -1 for none.</summary>
    public int Yield { get; set; } = -1;

    protected override Size MeasureOverride(Size availableSize)
    {
        var others = 0d;
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            if (i != Stretch)
            {
                InternalChildren[i].Measure(new Size(double.PositiveInfinity, availableSize.Height));
                others += InternalChildren[i].DesiredSize.Width;
            }
        }

        if (Yield >= 0 && others > availableSize.Width)
        {
            var yields = InternalChildren[Yield];
            others -= yields.DesiredSize.Width;
            yields.Measure(new Size(Math.Max(0, availableSize.Width - others), availableSize.Height));
            others += yields.DesiredSize.Width;
        }

        InternalChildren[Stretch].Measure(new Size(Math.Max(0, availableSize.Width - others), availableSize.Height));
        return new Size(others + InternalChildren[Stretch].DesiredSize.Width, InternalChildren.Cast<UIElement>().Max(c => c.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var left = 0d;
        foreach (UIElement child in InternalChildren)
        {
            child.Arrange(new Rect(left, 0, child.DesiredSize.Width, finalSize.Height));
            left += child.DesiredSize.Width;
        }

        return finalSize;
    }
}
