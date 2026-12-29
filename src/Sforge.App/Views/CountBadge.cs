using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sforge.App.Views;

/// <summary>
/// The number of what waits as a small picture, in the attention color of the current palette: on the tray icon, and as the
/// overlay of the taskbar button.
/// </summary>
internal static class CountBadge
{
    private const double Dpi = 96;

    // The palette of an app that has not applied a theme yet.
    private static readonly Uri LightPalette = new("pack://application:,,,/sforge-app;component/Themes/Palette.Light.xaml");
    private static readonly Typeface Face = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    /// <summary><paramref name="icon"/> with the badge over its lower right corner.</summary>
    public static BitmapSource On(BitmapSource icon, string badge)
    {
        ArgumentNullException.ThrowIfNull(icon);
        var side = icon.PixelWidth;

        // Two thirds of the icon keep a digit readable at 16 px; "9+" needs more width.
        var height = Math.Round(side * 0.69);
        var width = badge.Length > 1 ? Math.Round(side * 0.88) : height;
        return Render(side, drawing =>
        {
            drawing.DrawImage(icon, new Rect(0, 0, side, side));
            Draw(drawing, new Rect(side - width, side - height, width, height), badge, side / 8.0);
        });
    }

    /// <summary>The badge alone, which fills the picture.</summary>
    public static BitmapSource Alone(int side, string badge) =>
        Render(side, drawing => Draw(drawing, new Rect(0, 0, side, side), badge, side / 2.0));

    private static RenderTargetBitmap Render(int side, Action<DrawingContext> draw)
    {
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            draw(drawing);
        }

        var picture = new RenderTargetBitmap(side, side, Dpi, Dpi, PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        return picture;
    }

    private static void Draw(DrawingContext drawing, Rect at, string badge, double radius)
    {
        drawing.DrawRoundedRectangle(Brush("App.Color.Attention"), null, at, radius, radius);

        // The digits' own outline, centered: a line of text has room above and below that would cost a small icon a third.
        var text = new FormattedText(badge, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 100, Brushes.Black, 1);
        var digits = text.BuildGeometry(default);
        var box = digits.Bounds;
        var room = Rect.Inflate(at, -at.Width * (badge.Length > 1 ? 0.08 : 0.2), -at.Height * 0.14);
        var scale = Math.Min(room.Width / box.Width, room.Height / box.Height);
        var place = new Matrix();
        place.Translate(-box.X - (box.Width / 2), -box.Y - (box.Height / 2));
        place.Scale(scale, scale);
        place.Translate(at.X + (at.Width / 2), at.Y + (at.Height / 2));
        drawing.PushTransform(new MatrixTransform(place));
        drawing.DrawGeometry(Brush("App.Color.Surface"), null, digits);
        drawing.Pop();
    }

    private static SolidColorBrush Brush(string color)
    {
        var value = Application.Current?.TryFindResource(color) ?? new ResourceDictionary { Source = LightPalette }[color];
        var brush = new SolidColorBrush((Color)value);
        brush.Freeze();
        return brush;
    }
}
