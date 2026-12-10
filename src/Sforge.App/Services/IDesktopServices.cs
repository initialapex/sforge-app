namespace Sforge.App.Services;

/// <summary>The Windows folder dialog; null when the developer cancels it.</summary>
public interface IFolderPicker
{
    string? PickFolder(string title);
}

/// <summary>The Windows clipboard.</summary>
public interface IClipboardService
{
    void SetText(string text);
}
