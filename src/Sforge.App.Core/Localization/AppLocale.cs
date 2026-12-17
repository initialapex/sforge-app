using System.Globalization;

namespace Sforge.App.Core.Localization;

/// <summary>The languages the app shows its texts in.</summary>
public enum AppLocale
{
    English,
    TraditionalChinese,
}

public static class AppLocales
{
    /// <summary>
    /// Traditional Chinese for a Traditional Chinese culture (zh-TW, zh-HK, zh-MO, zh-Hant), English for every other one.
    /// </summary>
    public static AppLocale FromCulture(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        for (var c = culture; !Equals(c, CultureInfo.InvariantCulture); c = c.Parent)
        {
            if (c.Name is "zh-Hant" or "zh-TW" or "zh-HK" or "zh-MO" or "zh-CHT")
            {
                return AppLocale.TraditionalChinese;
            }
        }

        return AppLocale.English;
    }

    /// <summary>
    /// The language of this run: <c>--locale</c> when given, else the saved choice, else the Windows display language.
    /// </summary>
    public static AppLocale Resolve(AppLocale? option, LocaleChoice saved, AppLocale windows) =>
        option ?? saved.ToLocale(windows);

    /// <summary>The language a choice gives: follow Windows gives <paramref name="windows"/>.</summary>
    public static AppLocale ToLocale(this LocaleChoice choice, AppLocale windows) => choice switch
    {
        LocaleChoice.TraditionalChinese => AppLocale.TraditionalChinese,
        LocaleChoice.English => AppLocale.English,
        _ => windows,
    };

    /// <summary>The language tag sent to the web pages: <c>zh-TW</c> or <c>en</c>.</summary>
    public static string ToTag(this AppLocale locale) => locale == AppLocale.TraditionalChinese ? "zh-TW" : "en";

    internal static CultureInfo ToCulture(this AppLocale locale) =>
        CultureInfo.GetCultureInfo(locale == AppLocale.TraditionalChinese ? "zh-TW" : "en-US");
}
