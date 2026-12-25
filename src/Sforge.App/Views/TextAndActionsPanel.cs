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

    /// <summary>True for what is in a panel narrower than its <see cref="CompactBelow"/>: the buttons drop what they can do without.</summary>
    public static readonly DependencyProperty IsCompactProperty = DependencyProperty.RegisterAttached(
        "IsCompact", typeof(bool), typeof(TextAndActionsPanel),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static readonly DependencyProperty HoldsHeightProperty = DependencyProperty.Register(
        nameof(HoldsHeight), typeof(bool), typeof(TextAndActionsPanel),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private bool _isBelow;

    // The size before the hold: it counts for the same width only.
    private double _heldWidth;
    private double _heldHeight;

    /// <summary>
    /// The least width of the text beside the buttons. When it is not set, the whole text on one line; its own right margin
    /// then is the gap to the buttons.
    /// </summary>
    public double MinTextWidth { get; set; } = double.PositiveInfinity;

    /// <summary>The gap between the text and the buttons below it.</summary>
    public double RowGap { get; set; } = 8;

    /// <summary>When it is set, the panel is always one row, and below this width a compact one.</summary>
    public double? CompactBelow { get; set; }

    /// <summary>While it is true the panel does not get lower than it was: what goes from it moves nothing around it.</summary>
    public bool HoldsHeight
    {
        get => (bool)GetValue(HoldsHeightProperty);
        set => SetValue(HoldsHeightProperty, value);
    }

    public static bool GetIsCompact(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (bool)element.GetValue(IsCompactProperty);
    }

    public static void SetIsCompact(DependencyObject element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(IsCompactProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (CompactBelow is { } least)
        {
            SetIsCompact(this, availableSize.Width < least);
        }

        var size = MeasureChildren(availableSize);
        if (!HoldsHeight)
        {
            (_heldWidth, _heldHeight) = (availableSize.Width, size.Height);
        }
        else if (_heldWidth == availableSize.Width)
        {
            size.Height = Math.Max(size.Height, _heldHeight);
        }

        return size;
    }

    private Size MeasureChildren(Size availableSize)
    {
        var (text, actions) = (InternalChildren[0], InternalChildren[1]);
        actions.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var taken = Taken(actions);
        _isBelow = CompactBelow is null && taken > 0 && availableSize.Width - taken < LeastTextWidth(text);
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
            var height = HoldsHeight ? Math.Max(text.DesiredSize.Height, finalSize.Height - RowGap - actions.DesiredSize.Height) : text.DesiredSize.Height;
            var top = height + RowGap;
            text.Arrange(new Rect(0, 0, finalSize.Width, height));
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
