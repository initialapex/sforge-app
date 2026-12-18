using Sforge.App.Core.Setup;

namespace Sforge.App.Core.Issues;

/// <summary>
/// The 只看指派給我 switch of each repository (mine-only-remembered, mine-only-store), kept in
/// <c>&lt;data-dir&gt;\issues.json</c> by the repository's full path.
/// </summary>
public sealed class IssueSettings(string dataRoot, IFileSystem files)
{
    private readonly IFileSystem _files = files;

    public string FilePath => Path.Combine(dataRoot, "issues.json");

    /// <summary>The saved switch of <paramref name="repository"/>; false when nothing usable is saved.</summary>
    public bool LoadMineOnly(string repository) => throw new NotImplementedException();

    /// <summary>Saves the switch of <paramref name="repository"/> and keeps the other repositories'.</summary>
    public void SaveMineOnly(string repository, bool value) => throw new NotImplementedException();
}
