using System.Windows;
using System.Windows.Media;
using Sforge.App.Core.Sketches;

namespace Sforge.App.Views.Sketch;

/// <summary>The shape of a pen stroke or an arrow, in sketch units, for the canvas and for the sent PNG alike.</summary>
public static class SketchGeometry
{
    /// <summary>The font size of a box's label, in sketch units: readable when a 1280-unit canvas is scaled to the tab.</summary>
    public const double LabelSize = 20;

    /// <summary>The length of an arrow's head, in sketch units.</summary>
    public const double HeadLength = 14;

    // Half the opening angle of an arrow's head.
    private const double HeadAngle = 28 * Math.PI / 180;

    /// <summary>A polyline through the points; an arrow gets an open head at its last point.</summary>
    public static Geometry Of(string kind, IReadOnlyList<SketchPoint> points)
    {
        var geometry = new StreamGeometry();
        if (points.Count >= 2)
        {
            using var context = geometry.Open();
            context.BeginFigure(At(points[0]), isFilled: false, isClosed: false);
            context.PolyLineTo([.. points.Skip(1).Select(At)], isStroked: true, isSmoothJoin: true);
            if (kind == SketchStroke.ArrowKind)
            {
                var (from, to) = (At(points[^2]), At(points[^1]));
                var angle = Math.Atan2(to.Y - from.Y, to.X - from.X);
                context.BeginFigure(Back(to, angle + HeadAngle), isFilled: false, isClosed: false);
                context.PolyLineTo([to, Back(to, angle - HeadAngle)], isStroked: true, isSmoothJoin: true);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    private static Point At(SketchPoint p) => new(p.X, p.Y);

    private static Point Back(Point tip, double angle) => new(tip.X - (HeadLength * Math.Cos(angle)), tip.Y - (HeadLength * Math.Sin(angle)));
}
