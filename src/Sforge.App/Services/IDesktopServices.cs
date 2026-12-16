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

    /// <summary>A message with one action button (<paramref name="actionLabel"/>) that runs <paramref name="action"/>.</summary>
    void Show(string message, string actionLabel, Action action);
}
