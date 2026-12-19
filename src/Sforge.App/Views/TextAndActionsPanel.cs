using System.Windows;
using System.Windows.Controls;

namespace Sforge.App.Views;

/// <summary>
/// Two children, a text and its buttons: side by side while the text keeps <see cref="MinTextWidth"/>, otherwise the
/// buttons below the text with the whole width. A DockPanel would give the buttons their width first and leave the
/// text a column of one character.
/// </summary>
public sealed class TextAndActionsPanel : Panel
{
    private const double ColumnGap = 12;
    private const double RowGap = 8;

    private bool _isBelow;

    /// <summary>
    /// The least width of the text beside the buttons. When it is not set, the whole text on one line; its own right margin
    /// then is the gap to the buttons.
    /// </summary>
    public double MinTextWidth { get; set; } = double.PositiveInfinity;

    protected override Size MeasureOverride(Size availableSize)
    {
        var (text, actions) = (InternalChildren[0], InternalChildren[1]);
        actions.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var taken = Taken(actions);
        _isBelow = taken > 0 && availableSize.Width - taken < LeastTextWidth(text);
        if (_isBelow)
        {
            actions.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            text.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            return new Size(
                Math.Max(text.DesiredSize.Width, actions.DesiredSize.Width),
                text.DesiredSize.Height + RowGap + actions.DesiredSize.Height);
        }

        text.Measure(new Size(Math.Max(0, availableSize.Width - taken), double.PositiveInfinity));
        return new Size(text.DesiredSize.Width + taken, Math.Max(text.DesiredSize.Height, actions.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (text, actions) = (InternalChildren[0], InternalChildren[1]);
        if (_isBelow)
        {
            var top = text.DesiredSize.Height + RowGap;
            text.Arrange(new Rect(0, 0, finalSize.Width, text.DesiredSize.Height));
            actions.Arrange(new Rect(0, top, finalSize.Width, actions.DesiredSize.Height));
        }
        else
        {
            var width = actions.DesiredSize.Width;
            text.Arrange(new Rect(0, 0, Math.Max(0, finalSize.Width - Taken(actions)), finalSize.Height));
            actions.Arrange(new Rect(Math.Max(0, finalSize.Width - width), 0, width, finalSize.Height));
        }

        return finalSize;
    }

    private double LeastTextWidth(UIElement text)
    {
        if (double.IsFinite(MinTextWidth))
        {
            return MinTextWidth;
        }

        text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return text.DesiredSize.Width;
    }

    // The width the buttons take beside the text; nothing when there are none.
    private double Taken(UIElement actions) =>
        actions.DesiredSize.Width > 0 ? actions.DesiredSize.Width + (double.IsFinite(MinTextWidth) ? ColumnGap : 0) : 0;
}
