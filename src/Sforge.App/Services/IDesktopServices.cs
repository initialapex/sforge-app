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
    /// A message with an action button, shown for <paramref name="duration"/>. The default shows the message alone,
    /// for notification fakes that predate actions.
    /// </summary>
    void Show(string message, string actionText, Action action, TimeSpan duration) => Show(message);
}

/// <summary>Starts the app again with other start-up arguments and ends this one.</summary>
public interface IAppRelauncher
{
    void Relaunch(IReadOnlyList<string> arguments);
}
