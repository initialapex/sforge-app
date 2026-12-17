using System.IO;
using System.Text.RegularExpressions;

namespace Sforge.App.Tests.Brand;

/// <summary>The wordmark is outlined Sora (SIL OFL 1.1), and the app shows it: the notices say so.</summary>
public sealed class ThirdPartyNoticesTests
{
    [Fact]
    [Trait("AC", "brand.notices")]
    public void Notices_HaveASoraSection()
    {
        string path = Path.Combine(RepoPaths.Root, "THIRD_PARTY_NOTICES.md");
        Assert.True(File.Exists(path), "THIRD_PARTY_NOTICES.md is missing at the repository root");
        string text = File.ReadAllText(path);

        var section = Regex.Match(text, @"^## Sora\b.*?(?=^## |\z)", RegexOptions.Multiline | RegexOptions.Singleline);
        Assert.True(section.Success, "No \"## Sora\" section");
        foreach (string needed in new[] { "The Sora Project Authors", "SIL Open Font License", "1.1", "assets/brand/svg/sforge-logo-on-" })
        {
            Assert.Contains(needed, section.Value, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("AC", "brand.notices")]
    public void Notices_PointToTheWebLibraries()
    {
        string text = File.ReadAllText(Path.Combine(RepoPaths.Root, "THIRD_PARTY_NOTICES.md"));
        Assert.Contains("src/Sforge.App.Web/vendor/README.md", text, StringComparison.Ordinal);
    }
}
