namespace Sforge.App.Core.Localization;

/// <summary>The UI language the developer picked in the language menu.</summary>
public enum LocaleChoice
{
    /// <summary>Follow the Windows display language (the default).</summary>
    System,
    TraditionalChinese,
    English,
}

/// <summary>
/// The UI language of this run and where it came from: <paramref name="Run"/> is the language every text uses,
/// <paramref name="Windows"/> the one the Windows display language gives, <paramref name="Option"/> the one
/// <c>--locale</c> fixed (null without the option).
/// </summary>
public sealed record LanguageState(AppLocale Run, AppLocale Windows, AppLocale? Option);
