using System.IO;
using System.Text.RegularExpressions;

namespace Sforge.App.Tests.Brand;

/// <summary>The README opens with the sforge logo, switched by the reader's GitHub theme, as the sforge README does.</summary>
public sealed partial class ReadmeLogoTests
{
    // The block of the sforge README (and of its brand guide, "README header").
    private const string Picture =
        "<picture>\n" +
        "  <source media=\"(prefers-color-scheme: dark)\" srcset=\"assets/brand/svg/sforge-logo-on-dark.svg\">\n" +
        "  <img alt=\"sforge\" src=\"assets/brand/svg/sforge-logo-on-light.svg\" height=\"56\">\n" +
        "</picture>\n" +
        "\n" +
        "# sforge-app\n";

    [Fact]
    [Trait("AC", "readme.logo")]
    public void Readme_StartsWithThePictureThenTheTitle()
    {
        string readme = File.ReadAllText(Path.Combine(RepoPaths.Root, "README.md")).Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.StartsWith(Picture, readme, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "readme.logo")]
    public void Readme_LogoFilesAreInThisRepository()
    {
        foreach (Match file in LogoPath().Matches(Picture))
        {
            string path = Path.Combine(RepoPaths.Root, file.Value.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(path), $"README points to {file.Value}, which is not in the repository");
        }
    }

    [GeneratedRegex("assets/brand/svg/[\\w.-]+\\.svg")]
    private static partial Regex LogoPath();
}
