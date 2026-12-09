namespace Sforge.App.Core.Localization;

/// <summary>The string table in the locale the app runs in.</summary>
public sealed class Localizer(AppLocale locale)
{
    public AppLocale Locale { get; } = locale;

    public string Get(string key) => Strings.Get(Locale, key);

    public string Format(string key, params object[] args) => Strings.Format(Locale, key, args);

    public IReadOnlyDictionary<string, string> Table() => Strings.Table(Locale);
}
