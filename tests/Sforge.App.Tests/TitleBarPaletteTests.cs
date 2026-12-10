using System.IO;
using System.Xml.Linq;

namespace Sforge.App.Tests;

/// <summary>The title bar is dark in both themes, so its button colors are the same in both palettes.</summary>
public sealed class TitleBarPaletteTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string[] CaptionBrushes =
    [
        "App.Brush.CaptionHover",
        "App.Brush.CaptionPressed",
        "App.Brush.CaptionCloseHover",
        "App.Brush.CaptionClosePressed",
        "App.Brush.OnCaptionClose",
    ];

    [Fact]
    [Trait("AC", "titlebar.palette")]
    public void CaptionBrushes_ExistInBothPalettesWithTheSameColor()
    {
        var light = Load("Palette.Light.xaml");
        var dark = Load("Palette.Dark.xaml");

        foreach (string brush in CaptionBrushes)
        {
            Assert.True(light.ContainsKey(brush), $"Palette.Light.xaml has no {brush}");
            Assert.True(dark.ContainsKey(brush), $"Palette.Dark.xaml has no {brush}");
            Assert.Equal(light[brush], dark[brush]);
        }
    }

    [Fact]
    [Trait("AC", "titlebar.palette")]
    public void CloseButton_IsRedWithAWhiteGlyph()
    {
        foreach (string file in new[] { "Palette.Light.xaml", "Palette.Dark.xaml" })
        {
            var palette = Load(file);
            Assert.Equal("#C42B1C", palette["App.Brush.CaptionCloseHover"], ignoreCase: true);
            Assert.Equal("#FFFFFF", palette["App.Brush.OnCaptionClose"], ignoreCase: true);
        }
    }

    // Brush key -> the color literal behind it (the brush's Color, resolved through a Color resource when it
    // references one).
    private static Dictionary<string, string> Load(string file)
    {
        string path = Path.Combine(XamlThemeRules.FindSolutionFolder(AppContext.BaseDirectory), "src", "Sforge.App", "Themes", file);
        var root = XDocument.Load(path).Root!;
        var colors = root.Elements(Presentation + "Color")
            .ToDictionary(c => (string)c.Attribute(Xaml + "Key")!, c => c.Value.Trim());
        var brushes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var brush in root.Elements(Presentation + "SolidColorBrush"))
        {
            string color = (string)brush.Attribute("Color")!;
            const string prefix = "{StaticResource ";
            if (color.StartsWith(prefix, StringComparison.Ordinal))
            {
                color = colors[color[prefix.Length..^1].Trim()];
            }

            brushes[(string)brush.Attribute(Xaml + "Key")!] = color;
        }

        return brushes;
    }
}
