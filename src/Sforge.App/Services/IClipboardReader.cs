namespace Sforge.App.Services;

/// <summary>A picture on the clipboard, as PNG.</summary>
public sealed record ClipboardImage(byte[] Png, int Width, int Height);

/// <summary>What Ctrl+V can take from the clipboard.</summary>
public sealed record ClipboardContent
{
    public bool HasText { get; init; }

    public ClipboardImage? Image { get; init; }

    /// <summary>The files and folders copied in File Explorer.</summary>
    public IReadOnlyList<string> Paths { get; init; } = [];

    /// <summary>True for copied files that have no path on this computer (an attachment of a mail, a file inside a zip).</summary>
    public bool HasFilesWithoutPath { get; init; }
}

/// <summary>Reads the Windows clipboard.</summary>
public interface IClipboardReader
{
    /// <summary>Null when Windows refuses, as when another program holds the clipboard.</summary>
    ClipboardContent? Read();
}
