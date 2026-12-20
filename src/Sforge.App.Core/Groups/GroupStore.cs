using Sforge.App.Core.Setup;

namespace Sforge.App.Core.Groups;

/// <summary>
/// A named list of local repositories that the developer works on together (repository group). <see cref="Folders"/> are
/// the main checkouts in the developer's order; <see cref="AgentsRead"/> lets an agent of one read the others.
/// </summary>
public sealed record RepositoryGroup(string Id, string Name, IReadOnlyList<string> Folders, bool AgentsRead = true)
{
    /// <summary>The repository that was current when the group was last open; null before the first time.</summary>
    public string? Last { get; init; }
}

/// <summary>The developer's groups on this computer.</summary>
public interface IGroupStore
{
    /// <summary>The groups in the order they were added; folders that no longer exist stay in them.</summary>
    IReadOnlyList<RepositoryGroup> Load();

    /// <summary>Adds the group, or replaces the one with the same id in its place.</summary>
    void Save(RepositoryGroup group);

    /// <summary>Removes the group; its repositories are not touched.</summary>
    void Delete(string id);
}

/// <summary>Keeps the groups in <c>&lt;data-dir&gt;\groups.json</c>: on this computer only, because the paths are this computer's.</summary>
public sealed class GroupStore(string dataRoot, IFileSystem files) : IGroupStore
{
    public string FilePath => Path.Combine(dataRoot, "groups.json");

    public IReadOnlyList<RepositoryGroup> Load() => throw new NotImplementedException(files.ToString());

    public void Save(RepositoryGroup group) => throw new NotImplementedException();

    public void Delete(string id) => throw new NotImplementedException();
}
