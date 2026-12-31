using System.Text.Json;

namespace Sforge.App.Core.Setup;

/// <summary>What the tray remembers between starts: whether it already told that sforge keeps running after a close.</summary>
public sealed record TraySettings(bool StillRunningShown = false);

/// <summary>
/// <c>&lt;DataRoot&gt;\quick-notes.json</c>: the name of older versions, so that a notice they showed is not shown again. A
/// missing or broken file reads as the defaults, and what else those versions kept in it is ignored.
/// </summary>
public sealed class TraySettingsFile(string dataRoot, IFileSystem files)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string FilePath => Path.Combine(dataRoot, "quick-notes.json");

    public TraySettings Load()
    {
        try
        {
            var text = files.ReadAllText(FilePath);
            return text is null ? new TraySettings() : JsonSerializer.Deserialize<TraySettings>(text, Json) ?? new TraySettings();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new TraySettings();
        }
    }

    /// <summary>Writes the settings; a failed write is ignored (they are a convenience).</summary>
    public void Save(TraySettings settings)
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
