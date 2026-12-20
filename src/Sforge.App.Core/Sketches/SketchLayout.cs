namespace Sforge.App.Core.Sketches;

/// <summary>The geometry rules of the canvas: the 16 px grid and the hierarchy from position (box-features).</summary>
public static class SketchLayout
{
    /// <summary>The grid size in sketch units.</summary>
    public const double GridSize = 16;

    /// <summary>The value on the nearest grid line.</summary>
    public static double Snap(double value) => Math.Round(value / GridSize, MidpointRounding.AwayFromZero) * GridSize;

    /// <summary>The boxes with each <see cref="SketchBox.Parent"/> set from position: the smallest box that holds it fully, or null.</summary>
    public static IReadOnlyList<SketchBox> WithParents(IReadOnlyList<SketchBox> boxes)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        return [.. boxes.Select((box, k) => box with { Parent = ParentOf(boxes, k) })];
    }

    /// <summary>The boxes after moving box <paramref name="id"/> and every box inside it by (dx, dy), parents inferred again.</summary>
    public static IReadOnlyList<SketchBox> Move(IReadOnlyList<SketchBox> boxes, string id, double dx, double dy)
    {
        var placed = WithParents(boxes);
        var moving = new HashSet<string>(StringComparer.Ordinal) { id };

        // Children, grandchildren and so on: repeat until no box joins (the hierarchy has no cycles).
        for (var grown = true; grown;)
        {
            grown = false;
            foreach (var box in placed)
            {
                if (box.Parent is { } parent && moving.Contains(parent) && moving.Add(box.Id))
                {
                    grown = true;
                }
            }
        }

        return WithParents([.. placed.Select(b => moving.Contains(b.Id) ? b with { X = b.X + dx, Y = b.Y + dy } : b)]);
    }

    /// <summary>The id of the box under <paramref name="point"/>: the smallest that holds it, so a child wins over its parent; null for none.</summary>
    public static string? BoxAt(IReadOnlyList<SketchBox> boxes, SketchPoint point)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        return boxes.Where(b => point.X >= b.X && point.X <= b.X + b.W && point.Y >= b.Y && point.Y <= b.Y + b.H)
            .MinBy(b => b.W * b.H)?.Id;
    }

    /// <summary>The id of the last drawn stroke that passes within <paramref name="tolerance"/> of <paramref name="point"/>; null for none.</summary>
    public static string? StrokeAt(IReadOnlyList<SketchStroke> strokes, SketchPoint point, double tolerance)
    {
        ArgumentNullException.ThrowIfNull(strokes);
        return strokes.LastOrDefault(s => s.Points.Zip(s.Points.Skip(1), (a, b) => Distance(point, a, b)).DefaultIfEmpty(double.MaxValue).Min() <= tolerance)?.Id;
    }

    // The parent of boxes[k]: the smallest other box that holds it fully. Of two equal boxes the earlier one is the
    // parent, so two boxes never hold each other.
    private static string? ParentOf(IReadOnlyList<SketchBox> boxes, int k)
    {
        var child = boxes[k];
        var area = child.W * child.H;
        return boxes.Where((holder, j) => j != k && Holds(holder, child) && (holder.W * holder.H > area || (holder.W * holder.H == area && j < k)))
            .MinBy(holder => holder.W * holder.H)?.Id;
    }

    private static bool Holds(SketchBox outer, SketchBox inner) =>
        inner.X >= outer.X && inner.Y >= outer.Y && inner.X + inner.W <= outer.X + outer.W && inner.Y + inner.H <= outer.Y + outer.H;

    // The distance from p to the segment a-b.
    private static double Distance(SketchPoint p, SketchPoint a, SketchPoint b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        var length = (dx * dx) + (dy * dy);
        var t = length == 0 ? 0 : Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / length, 0, 1);
        double x = a.X + (t * dx) - p.X, y = a.Y + (t * dy) - p.Y;
        return Math.Sqrt((x * x) + (y * y));
    }
}
