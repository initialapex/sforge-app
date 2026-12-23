using System.Text.Json;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Setup;

namespace Sforge.App.Core.Groups;

/// <summary>Which repository sections of the workspaces page are collapsed, on this computer (workspaces-multi-repo).</summary>
public interface ICollapsedRepositories
{
    bool IsCollapsed(string repository);

    void Set(string repository, bool isCollapsed);
}

/// <summary>
/// Keeps them in a file of the data folder, which is read once: the page asks on every change of the hub. Used from the
/// UI thread.
/// </summary>
public sealed class CollapsedRepositories(string dataRoot, IFileSystem files) : ICollapsedRepositories
{
    private HashSet<string>? _collapsed;

    public string FilePath => Path.Combine(dataRoot, "collapsed-repositories.json");

    private HashSet<string> Collapsed => _collapsed ??= Load();

    public bool IsCollapsed(string repository) => Collapsed.Contains(repository);

    public void Set(string repository, bool isCollapsed)
    {
        ArgumentException.ThrowIfNullOrEmpty(repository);
        if (!(isCollapsed ? Collapsed.Add(repository) : Collapsed.Remove(repository)))
        {
            return;
        }

        try
        {
            files.WriteAllText(FilePath, JsonSerializer.Serialize(Collapsed.Order(StringComparer.OrdinalIgnoreCase)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It holds until the app ends; the next start is a convenience.
        }
    }

    // [ "<repository>", … ]; a missing or broken file is empty.
    private HashSet<string> Load()
    {
        try
        {
            if (files.ReadAllText(FilePath) is { Length: > 0 } text && JsonSerializer.Deserialize<string?[]>(text) is { } saved)
            {
                return new HashSet<string>(saved.OfType<string>(), RepositoryPaths.Comparer);
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Every section is open then.
        }

        return new HashSet<string>(RepositoryPaths.Comparer);
    }
}
