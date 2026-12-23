using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Sforge.App.Views;

/// <summary>A border whose round corners also cut its content, so that a colored row does not stick out of them.</summary>
public sealed class RoundedBorder : Border
{
    protected override Geometry GetLayoutClip(Size layoutSlotSize) =>
        new RectangleGeometry(new Rect(RenderSize), CornerRadius.TopLeft, CornerRadius.TopLeft);
}
