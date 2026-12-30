using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Sforge.App.Views.Markdown;

/// <summary>
/// A table of a markdown text, as wide as its content needs and never wider than its place: then the widest columns share
/// what the others leave and their cells wrap. A Grid either does not wrap its columns or stretches them.
/// </summary>
public sealed class MarkdownTable : Panel
{
    private readonly int _columns;
    private double[] _widths = [];
    private double[] _heights = [];

    /// <param name="cells">The texts of the cells, row by row; the first row is the header.</param>
    /// <param name="columns">How many cells a row has.</param>
    internal MarkdownTable(IEnumerable<TextBlock> cells, int columns)
    {
        _columns = columns;
        HorizontalAlignment = HorizontalAlignment.Left;
        SetResourceReference(TextElement.ForegroundProperty, "App.Brush.Muted");
        foreach (var (text, index) in cells.Select((c, i) => (c, i)))
        {
            text.FontSize = 13;
            text.TextWrapping = TextWrapping.Wrap;

            // Each line between two cells is drawn once.
            var cell = new Border
            {
                Child = text,
                Padding = new Thickness(8, 3, 8, 3),
                BorderThickness = new Thickness(index % columns == 0 ? 1 : 0, index < columns ? 1 : 0, 1, 1),
            };
            cell.SetResourceReference(Border.BorderBrushProperty, "App.Brush.Line");
            if (index < columns)
            {
                text.FontWeight = FontWeights.Bold;
                cell.SetResourceReference(Border.BackgroundProperty, "App.Brush.Sunken");
            }

            InternalChildren.Add(cell);
        }
    }

    /// <summary>The height of the first rows that fit in <paramref name="height"/> as a whole.</summary>
    internal double WholeRows(double height)
    {
        var sum = 0.0;
        foreach (var row in _heights)
        {
            if (sum + row > height)
            {
                break;
            }

            sum += row;
        }

        return sum;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var natural = new double[_columns];
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            natural[i % _columns] = Math.Max(natural[i % _columns], Math.Ceiling(InternalChildren[i].DesiredSize.Width));
        }

        _widths = Fit(natural, availableSize.Width);
        _heights = new double[(InternalChildren.Count + _columns - 1) / _columns];
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Measure(new Size(_widths[i % _columns], double.PositiveInfinity));
            _heights[i / _columns] = Math.Max(_heights[i / _columns], InternalChildren[i].DesiredSize.Height);
        }

        return new Size(_widths.Sum(), _heights.Sum());
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (left, top) = (0.0, 0.0);
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var (row, column) = (i / _columns, i % _columns);
            InternalChildren[i].Arrange(new Rect(left, top, _widths[column], _heights[row]));
            left += _widths[column];
            if (column == _columns - 1)
            {
                (left, top) = (0, top + _heights[row]);
            }
        }

        return finalSize;
    }

    // From the narrowest column on: each gets what it needs, but no more than an equal share of what is left.
    private static double[] Fit(double[] natural, double available)
    {
        var widths = new double[natural.Length];
        var left = available;
        foreach (var (column, index) in Enumerable.Range(0, natural.Length).OrderBy(c => natural[c]).Select((c, i) => (c, i)))
        {
            widths[column] = Math.Min(natural[column], left / (natural.Length - index));
            left -= widths[column];
        }

        return widths;
    }
}
