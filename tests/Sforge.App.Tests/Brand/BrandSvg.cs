using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace Sforge.App.Tests.Brand;

/// <summary>
/// What a brand SVG of assets/brand/svg says, read from the file the generator wrote: the viewBox, the S outline
/// (the mask path), the field under it (the mask's rect), the heat (the ember path), and for a logo the wordmark
/// with its transform. These are the expected values of the brand tests; nothing here comes from the app.
/// </summary>
internal sealed partial class BrandSvg
{
    private BrandSvg(string file, string text)
    {
        File = file;
        ViewBox = ParseRect(Match(ViewBoxPattern(), text, file).Groups[1].Value, ' ');

        var mask = Match(MaskPattern(), text, file).Groups[1].Value;
        OutlineData = Match(PathDataPattern(), mask, file + " mask").Groups[1].Value;

        var group = Match(MaskedGroupPattern(), text, file).Groups[1].Value;
        var rect = Match(RectPattern(), group, file + " rect");
        Field = new Rect(Number(rect.Groups[1].Value), Number(rect.Groups[2].Value), Number(rect.Groups[3].Value), Number(rect.Groups[4].Value));
        Ink = ParseColor(rect.Groups[5].Value);
        var heat = Match(FilledPathPattern(), group, file + " heat");
        HeatData = heat.Groups[1].Value;
        Ember = ParseColor(heat.Groups[2].Value);

        var wordmark = WordmarkPattern().Match(text);
        if (wordmark.Success)
        {
            WordmarkTransform = new Matrix(
                Number(wordmark.Groups[3].Value), 0, 0, Number(wordmark.Groups[3].Value),
                Number(wordmark.Groups[1].Value), Number(wordmark.Groups[2].Value));
            WordmarkData = wordmark.Groups[4].Value;
            WordmarkInk = ParseColor(wordmark.Groups[5].Value);
        }
    }

    public string File { get; }

    public Rect ViewBox { get; }

    public string OutlineData { get; }

    public Rect Field { get; }

    /// <summary>The color of the S (ink on light, paper on dark).</summary>
    public Color Ink { get; }

    public string HeatData { get; }

    public Color Ember { get; }

    public string? WordmarkData { get; }

    public Matrix WordmarkTransform { get; }

    public Color WordmarkInk { get; }

    public static BrandSvg Load(string name)
    {
        string path = Path.Combine(RepoPaths.Root, "assets", "brand", "svg", name);
        Assert.True(System.IO.File.Exists(path), $"Brand file missing: {path}");
        return new BrandSvg(name, System.IO.File.ReadAllText(path));
    }

    // SVG fills with the nonzero rule unless it says otherwise; "F1" is that rule in the WPF path syntax.
    public Geometry Outline() => Freeze(Geometry.Parse("F1 " + OutlineData));

    public Geometry Heat() => Freeze(Geometry.Parse("F1 " + HeatData));

    public Geometry FieldGeometry() => Freeze(new RectangleGeometry(Field));

    public Geometry? Wordmark()
    {
        if (WordmarkData is null)
        {
            return null;
        }

        var geometry = Geometry.Parse("F1 " + WordmarkData).Clone();
        geometry.Transform = new MatrixTransform(WordmarkTransform);
        return Freeze(geometry);
    }

    private static Geometry Freeze(Geometry geometry)
    {
        geometry.Freeze();
        return geometry;
    }

    private static System.Text.RegularExpressions.Match Match(Regex pattern, string text, string where)
    {
        var match = pattern.Match(text);
        Assert.True(match.Success, $"{where}: no match for {pattern}");
        return match;
    }

    private static double Number(string value) => double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static Rect ParseRect(string value, char separator)
    {
        var parts = value.Split(separator, StringSplitOptions.RemoveEmptyEntries).Select(Number).ToArray();
        return new Rect(parts[0], parts[1], parts[2], parts[3]);
    }

    private static Color ParseColor(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    [GeneratedRegex("viewBox=\"([^\"]+)\"")]
    private static partial Regex ViewBoxPattern();

    [GeneratedRegex("<mask[^>]*>(.*?)</mask>", RegexOptions.Singleline)]
    private static partial Regex MaskPattern();

    [GeneratedRegex("<g mask=\"[^\"]+\">(.*?)</g>", RegexOptions.Singleline)]
    private static partial Regex MaskedGroupPattern();

    [GeneratedRegex("<path d=\"([^\"]+)\"")]
    private static partial Regex PathDataPattern();

    [GeneratedRegex("<rect x=\"([-\\d.]+)\" y=\"([-\\d.]+)\" width=\"([-\\d.]+)\" height=\"([-\\d.]+)\" fill=\"(#[0-9A-Fa-f]{6})\"")]
    private static partial Regex RectPattern();

    [GeneratedRegex("<path d=\"([^\"]+)\" fill=\"(#[0-9A-Fa-f]{6})\"")]
    private static partial Regex FilledPathPattern();

    [GeneratedRegex("<path transform=\"translate\\(([-\\d.]+) ([-\\d.]+)\\) scale\\(([-\\d.]+)\\)\" d=\"([^\"]+)\" fill=\"(#[0-9A-Fa-f]{6})\"")]
    private static partial Regex WordmarkPattern();
}

/// <summary>Paths of the repository the tests run in.</summary>
internal static class RepoPaths
{
    public static string Root { get; } = XamlThemeRules.FindSolutionFolder(AppContext.BaseDirectory);
}
