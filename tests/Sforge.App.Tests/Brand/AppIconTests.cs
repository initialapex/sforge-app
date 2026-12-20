using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sforge.App.Tests.Brand;

/// <summary>
/// The window icon that WPF loads from sforge-app.dll shows the brand tile with corners rounded by a quarter of its
/// side, at every size. The exe icon is the same file (Sforge.App.csproj).
/// </summary>
public sealed class AppIconTests
{
    private const string WindowIcon = "pack://application:,,,/sforge-app;component/Assets/sforge.ico";
    private const double RadiusShare = 0.25;

    [Fact]
    [Trait("AC", "brand.icon-corners")]
    public void WindowIcon_CornersFollowAQuarterSideArc() => AppResources.Run(() =>
    {
        var frames = BitmapDecoder.Create(new Uri(WindowIcon), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;

        Assert.Equal([16, 24, 32, 48, 64, 256], frames.Select(f => f.PixelWidth).Order());
        Assert.All(frames, AssertCorners);
    });

    // Pixels more than one pixel outside the arc are transparent, more than one pixel inside it opaque; the pixels on
    // the arc itself are anti-aliased and not judged.
    private static void AssertCorners(BitmapSource frame)
    {
        int side = frame.PixelWidth;
        Assert.Equal(side, frame.PixelHeight);
        var pixels = new byte[side * side * 4];
        new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, side * 4, 0);

        var r = side * RadiusShare;
        for (var y = 0; y < r; y++)
        {
            for (var x = 0; x < r; x++)
            {
                var d = Math.Sqrt(Math.Pow(r - x - 0.5, 2) + Math.Pow(r - y - 0.5, 2));
                if (Math.Abs(d - r) <= 1)
                {
                    continue;
                }

                foreach (var (px, py) in new[] { (x, y), (side - 1 - x, y), (x, side - 1 - y), (side - 1 - x, side - 1 - y) })
                {
                    int alpha = pixels[(((py * side) + px) * 4) + 3];
                    Assert.True(
                        d > r ? alpha == 0 : alpha == 255,
                        $"{side} px: pixel ({px}, {py}) has alpha {alpha}, {Math.Abs(d - r):0.0} px {(d > r ? "outside" : "inside")} the corner arc");
                }
            }
        }
    }
}
