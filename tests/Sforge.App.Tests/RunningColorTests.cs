using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace Sforge.App.Tests;

/// <summary>The blue of a running agent: the status banner, the running Progress row, the phase segment and the state dot.</summary>
public sealed class RunningColorTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Theory]
    [Trait("AC", "theme.running-color")]
    [InlineData("Palette.Light.xaml", "#2F5E93", "#E4ECF6")]
    [InlineData("Palette.Dark.xaml", "#8FB4E0", "#172131")]
    public void RunningColors_AreDefinedInBothThemes(string file, string running, string background)
    {
        var palette = Brushes(file);

        Assert.Equal(running, palette["App.Brush.Running"], ignoreCase: true);
        Assert.Equal(background, palette["App.Brush.RunningBackground"], ignoreCase: true);
    }

    [Theory]
    [Trait("AC", "theme.running-color")]
    [InlineData("Palette.Light.xaml")]
    [InlineData("Palette.Dark.xaml")]
    public void Running_HasAtLeast4Point5To1_OnItsBackgroundAndOnSurface(string file)
    {
        var palette = Brushes(file);

        double onBackground = Contrast(palette["App.Brush.Running"], palette["App.Brush.RunningBackground"]);
        double onSurface = Contrast(palette["App.Brush.Running"], palette["App.Brush.Surface"]);

        Assert.True(onBackground >= 4.5, $"{file}: on RunningBackground {onBackground:F2}:1");
        Assert.True(onSurface >= 4.5, $"{file}: on Surface {onSurface:F2}:1");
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
