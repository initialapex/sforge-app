using System.Windows;
using System.Windows.Media;

namespace Sforge.App.Tests.Brand;

/// <summary>
/// The brand drawings of the app are the generated SVGs, copied: the same S outline cutting one field and one heat
/// shape (no colors stitched edge to edge), the same wordmark, the same colors, the same box. Compared on what WPF
/// loads from sforge-app.dll, by area (FillContains on a grid), so the XAML may be written any way that draws the
/// same thing. Contract: Themes/Brand.xaml has Brand.Image.MarkOnDark; each palette has Brand.Image.Logo; the
/// wordmark's geometry carries the SVG's transform itself.
/// </summary>
public sealed class BrandDrawingTests
{
    [Fact]
    [Trait("AC", "brand.drawings-match-svg")]
    public void MarkOnDark_IsTheMarkOnDarkSvg()
    {
        var svg = BrandSvg.Load("sforge-mark-on-dark.svg");
        AppResources.Run(() => AssertDrawing(AppResources.Get<DrawingImage>(AppResources.Brand, "Brand.Image.MarkOnDark"), svg));
    }

    [Fact]
    [Trait("AC", "brand.drawings-match-svg")]
    public void LightPaletteLogo_IsTheLogoOnLightSvg()
    {
        var svg = BrandSvg.Load("sforge-logo-on-light.svg");
        AppResources.Run(() => AssertDrawing(AppResources.Get<DrawingImage>(AppResources.LightPalette, "Brand.Image.Logo"), svg));
    }

    [Fact]
    [Trait("AC", "brand.drawings-match-svg")]
    public void DarkPaletteLogo_IsTheLogoOnDarkSvg()
    {
        var svg = BrandSvg.Load("sforge-logo-on-dark.svg");
        AppResources.Run(() => AssertDrawing(AppResources.Get<DrawingImage>(AppResources.DarkPalette, "Brand.Image.Logo"), svg));
    }

    private static void AssertDrawing(DrawingImage image, BrandSvg svg)
    {
        var parts = new List<Part>();
        Collect(image.Drawing, null, parts);
        var painted = parts.Where(p => !IsInvisible(p.Drawing.Brush)).ToList();

        // One clip, the S outline; the field and then the heat under it.
        var clipped = painted.Where(p => p.Clip is not null).ToList();
        Assert.True(clipped.Count == 2, $"{svg.File}: expected 2 shapes under the S outline (field, heat), found {clipped.Count}");
        Assert.True(ReferenceEquals(clipped[0].Clip, clipped[1].Clip), $"{svg.File}: field and heat must share one clip (one layer, one outline)");
        AssertSameArea(svg.Outline(), clipped[0].Clip!, svg.File + " S outline (clip)", 160, 180);
        AssertSameArea(svg.FieldGeometry(), clipped[0].Drawing.Geometry, svg.File + " field", 60, 60);
        AssertColor(svg.Ink, clipped[0].Drawing.Brush, svg.File + " field color");
        AssertSameArea(svg.Heat(), clipped[1].Drawing.Geometry, svg.File + " heat", 160, 180, clipTo: svg.ViewBox);
        AssertColor(svg.Ember, clipped[1].Drawing.Brush, svg.File + " heat color");

        // Outside the clip: the wordmark of a logo, nothing for the mark.
        var free = painted.Where(p => p.Clip is null).ToList();
        if (svg.Wordmark() is { } wordmark)
        {
            Assert.True(free.Count == 1, $"{svg.File}: expected the wordmark as the one shape outside the clip, found {free.Count}");
            AssertSameArea(wordmark, free[0].Drawing.Geometry, svg.File + " wordmark", 500, 120);
            AssertColor(svg.WordmarkInk, free[0].Drawing.Brush, svg.File + " wordmark color");
        }
        else
        {
            Assert.True(free.Count == 0, $"{svg.File}: the mark has nothing outside the S outline, found {free.Count} shapes");
        }

        // The image is the SVG's box, so it sizes and aligns like the SVG.
        AssertClose(svg.ViewBox, image.Drawing.Bounds, svg.File + " bounds");
    }

    private sealed record Part(GeometryDrawing Drawing, Geometry? Clip);

    private static void Collect(Drawing drawing, Geometry? clip, List<Part> parts)
    {
        switch (drawing)
        {
            case GeometryDrawing geometry:
                parts.Add(new Part(geometry, clip));
                break;
            case DrawingGroup group:
                Assert.True(group.Transform is null || group.Transform.Value.IsIdentity,
                    "A DrawingGroup has a Transform: put the SVG's transform on the geometry instead");
                Assert.True(group.ClipGeometry is null || clip is null, "Nested clips: the SVG has one");
                foreach (var child in group.Children)
                {
                    Collect(child, group.ClipGeometry ?? clip, parts);
                }

                break;
            default:
                Assert.Fail($"Unexpected drawing {drawing.GetType().Name}: the brand is drawn with geometry only");
                break;
        }
    }

    private static bool IsInvisible(Brush? brush) =>
        brush is null || (brush is SolidColorBrush solid && solid.Color.A == 0) || brush.Opacity == 0;

    private static void AssertColor(Color expected, Brush? actual, string what)
    {
        var solid = Assert.IsType<SolidColorBrush>(actual);
        Assert.True(solid.Opacity == 1, $"{what}: opacity {solid.Opacity}");
        Assert.True(expected == solid.Color, $"{what}: expected {expected}, was {solid.Color}");
    }

    private static void AssertClose(Rect expected, Rect actual, string what)
    {
        const double tolerance = 0.01;
        bool close = Math.Abs(expected.X - actual.X) <= tolerance && Math.Abs(expected.Y - actual.Y) <= tolerance
            && Math.Abs(expected.Width - actual.Width) <= tolerance && Math.Abs(expected.Height - actual.Height) <= tolerance;
        Assert.True(close, $"{what}: expected {expected}, was {actual}");
    }

    // Same filled area: every point of a grid over the expected bounds (plus a margin) is inside both or neither.
    // clipTo limits the grid for shapes that reach far outside the box (the heat polygons are cut by the S).
    private static void AssertSameArea(Geometry expected, Geometry actual, string what, int columns, int rows, Rect? clipTo = null)
    {
        var area = expected.Bounds;
        area.Inflate(1, 1);
        if (clipTo is { } box)
        {
            area.Intersect(box);
        }

        int mismatches = 0;
        Point first = default;
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                // Offset by an odd fraction, so no point sits exactly on an axis-aligned edge.
                var point = new Point(
                    area.X + (column + 0.437) * area.Width / columns,
                    area.Y + (row + 0.613) * area.Height / rows);
                if (expected.FillContains(point) != actual.FillContains(point))
                {
                    if (mismatches++ == 0)
                    {
                        first = point;
                    }
                }
            }
        }

        Assert.True(mismatches == 0,
            $"{what}: {mismatches} of {columns * rows} grid points differ from the SVG, first at {first} (fill rule, transform, or path data)");
    }
}
