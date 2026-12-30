using System.Text.RegularExpressions;
using Sforge.App.Core.Localization;

namespace Sforge.App.Core.Tests.Localization;

/// <summary>Texts shown without knowing the platform name both a PR and an MR, for GitLab users too.</summary>
public sealed class PrMrTextsTests
{
    [Theory]
    [Trait("AC", "stage.generic-pr-mr")]
    [InlineData("wsBanner.merged")]
    [InlineData("prWait.unknown")]
    [InlineData("why.host-login")]
    [InlineData("check.setupExplain")]
    [InlineData("detailCard.confirmNote.after")]
    public void ATextWithoutAPlatform_SaysPrAndMr(string key) => Assert.All(
        [AppLocale.TraditionalChinese, AppLocale.English],
        locale =>
        {
            var text = Strings.Get(locale, key);
            Assert.Contains("PR/MR", text, StringComparison.Ordinal);

            var rest = text.Replace("PR/MR", string.Empty, StringComparison.Ordinal);
            Assert.DoesNotMatch(new Regex(@"\bPR\b|pull request", RegexOptions.IgnoreCase), rest);
        });
}
