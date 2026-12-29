namespace Sforge.App.Services;

/// <summary>
/// One Windows notice. Another one with the same <see cref="Tag"/> replaces it. <see cref="Argument"/> comes back when the
/// developer clicks it, also in a later run of the app. A <see cref="IsQuiet"/> one only changes the notification center.
/// </summary>
public sealed record WindowsNotice(string Tag, string Title, string Text, string Argument, bool IsQuiet = false);

/// <summary>The app's notices in Windows, with a click that leads back to the app (windows-notice-api decision).</summary>
public interface IWindowsNotices
{
    /// <summary>The argument of a notice that was clicked, on the UI thread.</summary>
    event EventHandler<string>? Clicked;

    void Show(WindowsNotice notice);

    void Remove(string tag);

    void Clear();
}

/// <summary>Whether the main window is the one the developer works in.</summary>
public interface IWindowForeground
{
    bool IsForeground { get; }
}
