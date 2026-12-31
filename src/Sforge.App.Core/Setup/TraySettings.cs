namespace Sforge.App.Core.Setup;

/// <summary>What the tray remembers between starts: whether it already told that sforge keeps running after a close.</summary>
public sealed record TraySettings(bool StillRunningShown = false);

/// <summary>
/// <c>&lt;DataRoot&gt;\quick-notes.json</c>: the name of older versions, so that a notice they showed is not shown again. A
/// missing or broken file reads as the defaults.
/// </summary>
public sealed class TraySettingsFile(string dataRoot, IFileSystem files)
{
    public string FilePath => Path.Combine(dataRoot, "quick-notes.json");

    public TraySettings Load() => throw new NotImplementedException(files.ToString());

    /// <summary>Writes the settings; a failed write is ignored (they are a convenience).</summary>
    public void Save(TraySettings settings) => throw new NotImplementedException();
}
