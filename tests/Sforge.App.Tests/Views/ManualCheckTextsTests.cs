using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Brand;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Views;

/// <summary>The texts of a manual card in the smallest window and in a wide one, and what UI Automation reads of its files.</summary>
public sealed class ManualCheckTextsTests
{
    [Theory]
    [InlineData(AppLocale.TraditionalChinese)]
    [InlineData(AppLocale.English)]
    public void TheExampleOfWhatWasSeen_FitsANarrowCard(AppLocale locale) => AppResources.Run(() =>
    {
        var (host, texts) = Failing(locale, 238);
        var hint = DetailLayout.Descendants(DetailLayout.Element(host, "CheckSeen-m1")).OfType<TextBlock>().First(t => t.Text == texts.SeenExample);

        // The hint is cut by the text's viewport, not by itself.
        var viewport = DetailLayout.Descendants(DetailLayout.Element(host, "CheckSeen-m1")).OfType<ScrollViewer>().First();
        var needed = new TextBlock { Text = hint.Text, FontFamily = hint.FontFamily, FontSize = hint.FontSize, FontWeight = hint.FontWeight };
        needed.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Assert.True(needed.DesiredSize.Width <= viewport.ViewportWidth, $"{needed.DesiredSize.Width} of {viewport.ViewportWidth}");
    });

    [Fact]
    public void InEnglish_TheQuestionAndItsNote_StandApart() => AppResources.Run(() =>
    {
        var (_, texts) = Failing(AppLocale.English, 900);
        Assert.StartsWith(" (", texts.SeenRequired);
    });

    [Fact]
    public void AFile_IsReadWithItsKind() => AppResources.Run(() =>
    {
        var h = new ChecksHarness("m1").Listed();
        h.Evidence.ByCase["m1"] = [@"C:\e\run.log"];
        var card = h.Shown().Cards.Single();
        card.IsEvidenceOpen = true;

        var file = DetailLayout.Element(ManualCheckButtonRowsTests.Host(card, "ManualCheckCard", 900), "CheckEvidenceFile-m1-1");
        Assert.Equal($"run.log，{card.EvidenceFiles.Single().Detail}", AutomationProperties.GetName(file));
        Assert.Contains("記錄檔", AutomationProperties.GetName(file));
    });

    private static (Grid Host, ManualCheckTexts Texts) Failing(AppLocale locale, double width)
    {
        var h = new ChecksHarness("m1").Listed();
        var checks = ManualCheckButtonRowsTests.ShownIn(h, locale);
        checks.Cards.Single().FailCommand.Execute(null);
        return (ManualCheckButtonRowsTests.Host(checks.Cards.Single(), "ManualCheckCard", width), checks.Texts);
    }
}
