namespace Sforge.App.Services;

/// <summary>The Windows folder dialog; null when the developer cancels it.</summary>
public interface IFolderPicker
{
    string? PickFolder(string title);
}

/// <summary>The Windows clipboard.</summary>
public interface IClipboardService
{
    /// <summary>Puts the text on the clipboard; false when Windows refused the write.</summary>
    bool TrySetText(string text);
}

/// <summary>File Explorer.</summary>
public interface IFolderOpener
{
    /// <summary>Opens a File Explorer window on the folder.</summary>
    void Open(string folder);
}

/// <summary>A file or folder in its default program (open-archived-files).</summary>
public interface IFileOpener
{
    /// <summary>Opens the file in its default program, or the folder in File Explorer.</summary>
    void Open(string path);
}

/// <summary>A file or folder where it lies.</summary>
public interface IFileLocator
{
    /// <summary>Opens a File Explorer window with the file or folder selected, or on its folder when it is gone.</summary>
    void Show(string path);
}

/// <summary>Short messages at the bottom of the main area (the Snackbar).</summary>
public interface INotificationService
{
    void Show(string message);

    /// <summary>A message with one action button (<paramref name="actionLabel"/>) that runs <paramref name="action"/>.</summary>
    void Show(string message, string actionLabel, Action action);

    /// <summary>
    /// The same, shown for <paramref name="duration"/> instead of the default. The default implementation ignores the
    /// duration, for notification fakes that only know the shorter form.
    /// </summary>
    void Show(string message, string actionLabel, Action action, TimeSpan duration) => Show(message, actionLabel, action);
}

/// <summary>A Windows notice from the tray icon (the main window hidden, the hotkey taken).</summary>
public interface ITrayNotices
{
    void Show(string text);
}

/// <summary>Starts the app again with other start-up arguments and ends this one.</summary>
public interface IAppRelauncher
{
    void Relaunch(IReadOnlyList<string> arguments);
}

/// <summary>Whether Windows plays client-area animations (Settings > Accessibility > Animation effects).</summary>
public interface IMotionPreference
{
    bool AnimationsEnabled { get; }
}
