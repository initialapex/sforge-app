namespace Sforge.App.Core.Theming;

/// <summary>The theme the app and its web pages are drawn in. On the wire: <c>"light"</c> or <c>"dark"</c>.</summary>
public enum AppTheme
{
    Light,
    Dark,
}

public static class AppThemes
{
    /// <summary>The name used on the wire and shown in diagnostics: <c>light</c> or <c>dark</c>.</summary>
    public static string ToWire(this AppTheme theme) => theme == AppTheme.Dark ? "dark" : "light";
}

/// <summary>Windows' own "app mode" setting (Settings, Personalization, Colors).</summary>
public interface IWindowsThemeSource
{
    /// <summary>True when Windows apps use the light mode (registry value AppsUseLightTheme).</summary>
    bool AppsUseLightTheme { get; }

    /// <summary>Raised on the UI thread after the Windows setting may have changed.</summary>
    event EventHandler? Changed;
}

/// <summary>Applies a theme to the app's own UI (the View layer implements it).</summary>
public interface IThemeApplier
{
    void Apply(AppTheme theme);
}
