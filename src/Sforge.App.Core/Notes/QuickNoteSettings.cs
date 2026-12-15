using Sforge.App.Core.Setup;

namespace Sforge.App.Core.Notes;

/// <summary>
/// What the quick notes remember between starts: whether the floating icon shows and where, and the one-time notices
/// already shown (the main window hidden to the tray, the floating icon hidden).
/// </summary>
public sealed record QuickNoteSettings(
    bool FloatingVisible = true,
    double? FloatingX = null,
    double? FloatingY = null,
    bool StillRunningShown = false,
    bool FloatingHiddenShown = false);

/// <summary><c>&lt;DataRoot&gt;\quick-notes.json</c>; a missing or broken file reads as the defaults.</summary>
public sealed class QuickNoteSettingsFile(string dataRoot, IFileSystem files)
{
    public string FilePath => Path.Combine(dataRoot, "quick-notes.json");

    public QuickNoteSettings Load() => throw new NotImplementedException();

    /// <summary>Writes the settings; a failed write is ignored (they are a convenience).</summary>
    public void Save(QuickNoteSettings settings) => throw new NotImplementedException();

    // Referenced so the analyzers accept the stub's parameters.
    private object Unused => files;
}
