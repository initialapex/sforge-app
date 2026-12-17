using System.Globalization;
using Sforge.App.Core.Localization;

namespace Sforge.App.Core.Tests.Localization;

/// <summary>Which UI language a run uses: --locale, else the saved choice, else Windows (locale-setting).</summary>
public sealed class LanguageResolveTests
{
    [Theory]
    [Trait("AC", "language.resolve")]
    [InlineData("zh-TW", AppLocale.TraditionalChinese)]
    [InlineData("en-US", AppLocale.English)]
    [InlineData("fr-FR", AppLocale.English)]
    public void NothingSaved_FollowsWindows(string windowsCulture, AppLocale expected)
    {
        var windows = AppLocales.FromCulture(CultureInfo.GetCultureInfo(windowsCulture));

        Assert.Equal(expected, AppLocales.Resolve(null, LocaleChoice.System, windows));
    }

    [Theory]
    [Trait("AC", "language.resolve")]
    [InlineData(LocaleChoice.English, AppLocale.TraditionalChinese, AppLocale.English)]
    [InlineData(LocaleChoice.TraditionalChinese, AppLocale.English, AppLocale.TraditionalChinese)]
    [InlineData(LocaleChoice.System, AppLocale.TraditionalChinese, AppLocale.TraditionalChinese)]
    [InlineData(LocaleChoice.System, AppLocale.English, AppLocale.English)]
    public void SavedChoice_WinsOverWindows(LocaleChoice saved, AppLocale windows, AppLocale expected) =>
        Assert.Equal(expected, AppLocales.Resolve(null, saved, windows));

    [Theory]
    [Trait("AC", "language.resolve")]
    [InlineData(AppLocale.English, LocaleChoice.TraditionalChinese)]
    [InlineData(AppLocale.TraditionalChinese, LocaleChoice.English)]
    public void LocaleOption_WinsOverTheSavedChoice(AppLocale option, LocaleChoice saved) =>
        Assert.Equal(option, AppLocales.Resolve(option, saved, AppLocale.English));
}
