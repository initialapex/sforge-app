namespace Sforge.App.Core.Notes;

/// <summary>A rectangle on the desktop in device-independent pixels.</summary>
public readonly record struct ScreenRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;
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
    public static ScreenRect Start(ScreenRect? remembered, double size, IReadOnlyList<ScreenRect> workAreas, ScreenRect primary) =>
        throw new NotImplementedException();

    /// <summary>The icon after a drop: moved the least to lie fully inside <paramref name="workArea"/>.</summary>
    public static ScreenRect Clamp(ScreenRect icon, ScreenRect workArea) => throw new NotImplementedException();

    /// <summary>
    /// The note box's top-left corner: left of the icon when the icon is on the right half of the work area, otherwise
    /// right of it, <see cref="Gap"/> apart, kept inside the work area.
    /// </summary>
    public static (double X, double Y) NoteBox(ScreenRect icon, double boxWidth, double boxHeight, ScreenRect workArea) =>
        throw new NotImplementedException();
}
