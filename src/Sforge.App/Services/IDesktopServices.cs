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

/// <summary>Short messages at the bottom of the main area (the Snackbar).</summary>
public interface INotificationService
{
    void Show(string message);

    /// <summary>
    /// A message with one action button (復原); the action runs on the UI thread when it is pressed. An implementation
    /// without buttons shows the message only.
    /// </summary>
    void Show(string message, string actionText, Action action) => Show(message);
}

/// <summary>A Windows notice from the tray icon (the main window hidden, the hotkey taken).</summary>
public interface ITrayNotices
{
    void Show(string text);
}
