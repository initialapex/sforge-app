using System.Text.Json;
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
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string FilePath => Path.Combine(dataRoot, "quick-notes.json");

    public QuickNoteSettings Load()
    {
        try
        {
            var text = files.ReadAllText(FilePath);
            return text is null ? new QuickNoteSettings() : JsonSerializer.Deserialize<QuickNoteSettings>(text, Json) ?? new QuickNoteSettings();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new QuickNoteSettings();
        }
    }

    /// <summary>Writes the settings; a failed write is ignored (they are a convenience).</summary>
    public void Save(QuickNoteSettings settings)
    {
        try
        {
            files.WriteAllText(FilePath, JsonSerializer.Serialize(settings, Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The defaults come back at the next start; nothing else depends on the file.
        }
    }
}
