using System.Windows;
using System.Windows.Controls;

namespace Sforge.App.Views;

/// <summary>
/// A row whose children stand side by side, the one with a <see cref="LeastWidthProperty"/> taking what the others leave.
/// When that is less than its least width, the row folds into two lines: the children with
/// <see cref="IsOnSecondLineProperty"/> go below, and on each line the first child takes what the others leave.
/// </summary>
public sealed class FoldingRowPanel : Panel
{
    private const double LineGap = 6;

    /// <summary>The least width of the child that stretches while the row is one line.</summary>
    public static readonly DependencyProperty LeastWidthProperty =
        DependencyProperty.RegisterAttached("LeastWidth", typeof(double), typeof(FoldingRowPanel), new PropertyMetadata(0d));

    /// <summary>True for a child that goes to the second line when the row folds.</summary>
    public static readonly DependencyProperty IsOnSecondLineProperty =
        DependencyProperty.RegisterAttached("IsOnSecondLine", typeof(bool), typeof(FoldingRowPanel), new PropertyMetadata(false));

    private bool _isFolded;

    public static double GetLeastWidth(UIElement element) => (double)element.GetValue(LeastWidthProperty);

    public static void SetLeastWidth(UIElement element, double value) => element.SetValue(LeastWidthProperty, value);

    public static bool GetIsOnSecondLine(UIElement element) => (bool)element.GetValue(IsOnSecondLineProperty);

    public static void SetIsOnSecondLine(UIElement element, bool value) => element.SetValue(IsOnSecondLineProperty, value);

    protected override Size MeasureOverride(Size availableSize)
    {
        var all = InternalChildren.Cast<UIElement>().ToList();
        var stretching = all.First(c => GetLeastWidth(c) > 0);
        _isFolded = false;
        var size = MeasureLine(all, stretching, availableSize.Width);
        if (availableSize.Width - Others(all, stretching) >= GetLeastWidth(stretching))
        {
            return size;
        }

        _isFolded = true;
        var (first, second) = Lines();
        var (top, bottom) = (MeasureLine(first, first[0], availableSize.Width), MeasureLine(second, second[0], availableSize.Width));
        return new Size(Math.Max(top.Width, bottom.Width), top.Height + LineGap + bottom.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (!_isFolded)
        {
            var all = InternalChildren.Cast<UIElement>().ToList();
            ArrangeLine(all, all.First(c => GetLeastWidth(c) > 0), 0, finalSize.Height, finalSize.Width);
            return finalSize;
        }

        var (first, second) = Lines();
        var height = first.Max(c => c.DesiredSize.Height);
        ArrangeLine(first, first[0], 0, height, finalSize.Width);
        ArrangeLine(second, second[0], height + LineGap, second.Max(c => c.DesiredSize.Height), finalSize.Width);
        return finalSize;
    }

    private (List<UIElement> First, List<UIElement> Second) Lines()
    {
        var lines = InternalChildren.Cast<UIElement>().ToLookup(GetIsOnSecondLine);
        return ([.. lines[false]], [.. lines[true]]);
    }

    // The left margin of a line's first child, which keeps it from its neighbor on one line, is not an indent of the second.
    private static double Indent(List<UIElement> line) => (line[0] as FrameworkElement)?.Margin.Left ?? 0;

    private static double Others(List<UIElement> line, UIElement stretching) => line.Where(c => c != stretching).Sum(c => c.DesiredSize.Width);

    private static Size MeasureLine(List<UIElement> line, UIElement stretching, double width)
    {
        foreach (var child in line.Where(c => c != stretching))
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        }

        var others = Others(line, stretching);
        stretching.Measure(new Size(Math.Max(0, width - others + Indent(line)), double.PositiveInfinity));
        return new Size(stretching.DesiredSize.Width + others - Indent(line), line.Max(c => c.DesiredSize.Height));
    }

    private static void ArrangeLine(List<UIElement> line, UIElement stretching, double top, double height, double width)
    {
        var rest = Math.Max(0, width - Others(line, stretching) + Indent(line));
        var left = -Indent(line);
        foreach (var child in line)
        {
            var taken = child == stretching ? rest : child.DesiredSize.Width;
            child.Arrange(new Rect(left, top, taken, height));
            left += taken;
        }
    }
}
