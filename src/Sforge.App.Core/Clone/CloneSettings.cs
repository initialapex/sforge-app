using Sforge.App.Core.Setup;

namespace Sforge.App.Core.Clone;

/// <summary>The parent folder of the last successful clone, kept in <c>&lt;data-dir&gt;\clone.json</c> (default-parent decision).</summary>
public sealed class CloneSettings(string dataRoot, IFileSystem files)
{
    public string FilePath => Path.Combine(dataRoot, "clone.json");

    /// <summary>The saved parent; null when nothing was saved or the file cannot be read.</summary>
    public string? LoadLastParent() => throw new NotImplementedException();

    public void SaveLastParent(string parent) => throw new NotImplementedException();

    // Keeps the analyzers quiet about the stub's unused state until the real body uses it.
    internal IFileSystem Files => files;
}
