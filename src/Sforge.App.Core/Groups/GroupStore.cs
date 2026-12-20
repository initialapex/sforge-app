using System.Text.Encodings.Web;
using System.Text.Json;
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
    private const int Version = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string FilePath => Path.Combine(dataRoot, "groups.json");

    // A missing or broken file reads as no group, and so does an entry without an id, a name or folders.
    public IReadOnlyList<RepositoryGroup> Load()
    {
        var text = files.ReadAllText(FilePath);
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        try
        {
            return
            [
                .. (JsonSerializer.Deserialize<GroupsFile>(text, Json)?.Groups ?? [])
                    .OfType<RepositoryGroup>()
                    .Where(g => g is { Id.Length: > 0, Name: not null, Folders: not null }),
            ];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public void Save(RepositoryGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        var groups = Load().ToList();
        var index = groups.FindIndex(g => g.Id == group.Id);
        if (index < 0)
        {
            groups.Add(group);
        }
        else
        {
            groups[index] = group;
        }

        Write(groups);
    }

    public void Delete(string id)
    {
        var groups = Load();
        var left = groups.Where(g => g.Id != id).ToList();
        if (left.Count < groups.Count)
        {
            Write(left);
        }
    }

    private void Write(IReadOnlyList<RepositoryGroup> groups) =>
        files.WriteAllText(FilePath, JsonSerializer.Serialize(new GroupsFile(Version, groups), Json));

    private sealed record GroupsFile(int Version, IReadOnlyList<RepositoryGroup?>? Groups);
}
