using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sforge.App.Tests.Brand;

/// <summary>
/// The brand drawings as sforge-app.dll has them, rendered at the sizes the screens use, on the colors behind them,
/// at 100, 125 and 150 % (96, 120, 144 DPI). Each device pixel is judged against the SVG's own geometry:
/// a pixel wholly inside the S may only mix its ink and ember (a seam lets the background show), a pixel wholly inside
/// the wordmark is the ink, and a pixel wholly outside both is exactly the background (no fringe). Pixels an edge
/// passes through are anti-aliased and not judged.
/// </summary>
public sealed class BrandRenderTests
{
    // Title bar: the mark 20 DIP tall, 16 from the left and 13 from the top of the 46 DIP bar.
    private const double MarkHeight = 20;
    private static readonly Vector MarkOffset = new(16, 13);

    // Start screen: the logo 192 DIP wide, 24 into its card.
    private const double LogoWidth = 192;
    private static readonly Vector LogoOffset = new(24, 24);

    public static TheoryData<string, double> BarCases() => new()
    {
        { "#232323", 96 }, { "#232323", 120 }, { "#232323", 144 },
        { "#000000", 96 }, { "#000000", 120 }, { "#000000", 144 },
    };

    public static TheoryData<string, double> CardCases() => new()
    {
        { "light", 96 }, { "light", 120 }, { "light", 144 },
        { "dark", 96 }, { "dark", 120 }, { "dark", 144 },
    };

    [Theory]
    [MemberData(nameof(BarCases))]
    [Trait("AC", "brand.render-no-seams")]
    public void MarkOnTheBar_HasNoSeamAndNoFringe(string bar, double dpi)
    {
        var svg = BrandSvg.Load("sforge-mark-on-dark.svg");
        double width = MarkHeight * svg.ViewBox.Width / svg.ViewBox.Height;
        AppResources.Run(() => Check(
            AppResources.Get<DrawingImage>(AppResources.Brand, "Brand.Image.MarkOnDark"),
            svg, Parse(bar), new Rect((Point)MarkOffset, new Size(width, MarkHeight)), dpi));
    }

    [Theory]
    [MemberData(nameof(CardCases))]
    [Trait("AC", "brand.render-no-seams")]
    public void LogoOnTheCard_HasNoSeamAndNoFringe(string theme, double dpi)
    {
        bool light = theme == "light";
        var svg = BrandSvg.Load(light ? "sforge-logo-on-light.svg" : "sforge-logo-on-dark.svg");

        // The start card is the palette's Surface.
        var surface = Parse(light ? "#FFFFFF" : "#171717");
        double height = LogoWidth * svg.ViewBox.Height / svg.ViewBox.Width;
        AppResources.Run(() => Check(
            AppResources.Get<DrawingImage>(light ? AppResources.LightPalette : AppResources.DarkPalette, "Brand.Image.Logo"),
            svg, surface, new Rect((Point)LogoOffset, new Size(LogoWidth, height)), dpi));
    }

    private static void Check(DrawingImage image, BrandSvg svg, Color background, Rect place, double dpi)
    {
        double scale = dpi / 96;
        int pixelWidth = (int)Math.Ceiling((place.Right + 16) * scale);
        int pixelHeight = (int)Math.Ceiling((place.Bottom + 16) * scale);

        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(new SolidColorBrush(background), null, new Rect(0, 0, pixelWidth / scale, pixelHeight / scale));
            context.DrawImage(image, place);
        }

        var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new byte[pixelWidth * pixelHeight * 4];
        bitmap.CopyPixels(pixels, pixelWidth * 4, 0);

        var outline = svg.Outline();
        var wordmark = svg.Wordmark();

        // Device point -> SVG units.
        Point ToSvg(double x, double y) => new(
            svg.ViewBox.X + ((x / scale) - place.X) * svg.ViewBox.Width / place.Width,
            svg.ViewBox.Y + ((y / scale) - place.Y) * svg.ViewBox.Height / place.Height);

        // A pixel is judged only when the whole pixel is clear of every edge (anti-aliasing covers a pixel by its own
        // area): its center is at least half its diagonal, plus 0.1 px, from the outline, measured on the outline
        // itself, so thin features of the design (the notch between the r's stem and arm) count as edges.
        double unitsPerPixel = svg.ViewBox.Width / place.Width / scale;
        var clearance = new Pen(Brushes.Black, 2 * ((0.5 * Math.Sqrt(2)) + 0.1) * unitsPerPixel);
        clearance.Freeze();
        var nearS = outline.GetWidenedPathGeometry(clearance);
        var nearWordmark = wordmark?.GetWidenedPathGeometry(clearance);
        var reachS = nearS.Bounds;
        reachS.Union(outline.Bounds);
        var reachWordmark = nearWordmark?.Bounds ?? Rect.Empty;
        if (wordmark is not null)
        {
            reachWordmark.Union(wordmark.Bounds);
        }

        var failures = new List<string>();
        int insideS = 0, insideWordmark = 0, outside = 0;
        string where = $"{svg.File} on {background} at {dpi} DPI";
        for (int y = 0; y < pixelHeight; y++)
        {
            for (int x = 0; x < pixelWidth; x++)
            {
                var center = ToSvg(x + 0.5, y + 0.5);
                bool closeToS = reachS.Contains(center), closeToWordmark = reachWordmark.Contains(center);
                bool edgeS = closeToS && nearS.FillContains(center);
                bool edgeWordmark = closeToWordmark && nearWordmark!.FillContains(center);
                bool allS = !edgeS && closeToS && outline.FillContains(center);
                bool allWordmark = !edgeWordmark && closeToWordmark && wordmark!.FillContains(center);
                bool none = !edgeS && !edgeWordmark && !allS && !allWordmark;

                int k = ((y * pixelWidth) + x) * 4;
                var color = Color.FromRgb(pixels[k + 2], pixels[k + 1], pixels[k]);
                if (allS)
                {
                    insideS++;
                    double off = DistanceToMix(color, svg.Ink, svg.Ember);
                    if (off > 8)
                    {
                        failures.Add($"seam: pixel ({x},{y}) inside the S is {color}, {off:F0} off any mix of {svg.Ink} and {svg.Ember}");
                    }
                }
                else if (allWordmark && wordmark is not null)
                {
                    insideWordmark++;
                    if (Distance(color, svg.WordmarkInk) > 3)
                    {
                        failures.Add($"wordmark: pixel ({x},{y}) is {color}, not {svg.WordmarkInk}");
                    }
                }
                else if (none)
                {
                    outside++;
                    if (Distance(color, background) > 1)
                    {
                        failures.Add($"fringe: pixel ({x},{y}) outside the logo is {color}, not the background {background}");
                    }
                }
            }
        }

        Assert.True(insideS > 0, $"{where}: no pixel lies well inside the S; the check would prove nothing");
        Assert.True(wordmark is null || insideWordmark > 0, $"{where}: no pixel lies well inside the wordmark");
        Assert.True(outside > 0, $"{where}: no pixel lies well outside the logo");
        Assert.True(failures.Count == 0, $"{where}: {failures.Count} pixels wrong:{Environment.NewLine}  " + string.Join(Environment.NewLine + "  ", failures.Take(10)));
    }

    // How far a color is from the nearest blend of a and b (anti-aliasing between ink and ember), per channel.
    private static double DistanceToMix(Color color, Color a, Color b)
    {
        double[] c = [color.R, color.G, color.B], p = [a.R, a.G, a.B], q = [b.R, b.G, b.B];
        double dot = 0, length = 0;
        for (int k = 0; k < 3; k++)
        {
            dot += (c[k] - p[k]) * (q[k] - p[k]);
            length += (q[k] - p[k]) * (q[k] - p[k]);
        }

        double t = Math.Clamp(dot / length, 0, 1);
        return Enumerable.Range(0, 3).Max(k => Math.Abs(c[k] - (p[k] + (t * (q[k] - p[k])))));
    }

    private static double Distance(Color a, Color b) =>
        Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}
