namespace Sforge.App.Core.Notes;

/// <summary>A rectangle on the desktop in device-independent pixels.</summary>
public readonly record struct ScreenRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;

    /// <summary>True when <paramref name="other"/> lies fully inside this rectangle.</summary>
    public bool Contains(ScreenRect other) => other.X >= X && other.Y >= Y && other.Right <= Right && other.Bottom <= Bottom;
}

/// <summary>Where the floating icon and the note box go (floating.place).</summary>
public static class FloatingPlacement
{
    /// <summary>The gap between the icon and the note box.</summary>
    public const double Gap = 8;

    /// <summary>The icon's distance from the right and bottom edges of the primary work area when it has no place yet.</summary>
    public const double Margin = 24;

    /// <summary>
    /// The icon's place at start: the remembered one if it lies fully inside one of <paramref name="workAreas"/>,
    /// otherwise the bottom right of <paramref name="primary"/>, <see cref="Margin"/> from its edges.
    /// </summary>
    public static ScreenRect Start(ScreenRect? remembered, double size, IReadOnlyList<ScreenRect> workAreas, ScreenRect primary)
    {
        ArgumentNullException.ThrowIfNull(workAreas);
        if (remembered is { } place)
        {
            var icon = place with { Width = size, Height = size };
            if (workAreas.Any(area => area.Contains(icon)))
            {
                return icon;
            }
        }

        return new ScreenRect(primary.Right - Margin - size, primary.Bottom - Margin - size, size, size);
    }

    /// <summary>The icon after a drop: moved the least to lie fully inside <paramref name="workArea"/>.</summary>
    public static ScreenRect Clamp(ScreenRect icon, ScreenRect workArea) =>
        icon with { X = Inside(icon.X, icon.Width, workArea.X, workArea.Right), Y = Inside(icon.Y, icon.Height, workArea.Y, workArea.Bottom) };

    /// <summary>
    /// The note box's top-left corner: left of the icon when the icon is on the right half of the work area, otherwise
    /// right of it, <see cref="Gap"/> apart, kept inside the work area. The box is centered on the icon vertically.
    /// </summary>
    public static (double X, double Y) NoteBox(ScreenRect icon, double boxWidth, double boxHeight, ScreenRect workArea)
    {
        var onRightHalf = icon.X + (icon.Width / 2) > workArea.X + (workArea.Width / 2);
        var x = onRightHalf ? icon.X - Gap - boxWidth : icon.Right + Gap;
        var y = icon.Y + (icon.Height / 2) - (boxHeight / 2);
        return (Inside(x, boxWidth, workArea.X, workArea.Right), Inside(y, boxHeight, workArea.Y, workArea.Bottom));
    }

    // The start of a span of `length` moved the least to lie within [low, high]; the low edge wins when it does not fit.
    private static double Inside(double start, double length, double low, double high) => Math.Max(low, Math.Min(start, high - length));
}
