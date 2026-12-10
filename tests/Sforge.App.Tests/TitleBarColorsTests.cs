using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace Sforge.App.Tests;

/// <summary>The subtle bar line and the small-text attention color (title bar UI review).</summary>
public sealed class TitleBarColorsTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    [Trait("AC", "titlebar.bar-colors")]
    public void OnBarSubtle_Is28PercentWhiteInBothThemes()
    {
        Assert.Equal("#47FFFFFF", Brushes("Palette.Light.xaml")["App.Brush.OnBarSubtle"], ignoreCase: true);
        Assert.Equal("#47FFFFFF", Brushes("Palette.Dark.xaml")["App.Brush.OnBarSubtle"], ignoreCase: true);
    }

    [Fact]
    [Trait("AC", "titlebar.bar-colors")]
    public void AttentionSmallText_IsDarkerOnlyInTheLightTheme()
    {
        var light = Brushes("Palette.Light.xaml");
        var dark = Brushes("Palette.Dark.xaml");

        Assert.Equal("#8A5022", light["App.Brush.AttentionSmallText"], ignoreCase: true);
        Assert.Equal("#D9A06C", dark["App.Brush.AttentionSmallText"], ignoreCase: true);
        Assert.Equal("#A8662F", light["App.Brush.Attention"], ignoreCase: true);
        Assert.Equal("#D9A06C", dark["App.Brush.Attention"], ignoreCase: true);
    }

    [Theory]
    [Trait("AC", "titlebar.bar-colors")]
    [InlineData("Palette.Light.xaml")]
    [InlineData("Palette.Dark.xaml")]
    public void AttentionSmallText_OnAttentionBackground_HasAtLeast4Point5To1(string file)
    {
        var palette = Brushes(file);

        double contrast = Contrast(palette["App.Brush.AttentionSmallText"], palette["App.Brush.AttentionBackground"]);

        Assert.True(contrast >= 4.5, $"{file}: contrast {contrast:F2}:1");
    }

    // WCAG 2 contrast ratio of two opaque #RRGGBB colors.
    private static double Contrast(string a, string b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(string hex)
    {
        double Channel(int offset)
        {
            double c = int.Parse(hex.AsSpan(offset, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(1)) + (0.7152 * Channel(3)) + (0.0722 * Channel(5));
    }

    // Brush key -> the color literal behind it, resolved through the Color resource it references.
    private static Dictionary<string, string> Brushes(string file)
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
