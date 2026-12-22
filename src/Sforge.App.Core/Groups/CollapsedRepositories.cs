using Sforge.App.Core.Setup;

namespace Sforge.App.Core.Groups;

/// <summary>Which repository sections of the workspaces page are collapsed, on this computer (workspaces-multi-repo).</summary>
public interface ICollapsedRepositories
{
    bool IsCollapsed(string repository);

    void Set(string repository, bool isCollapsed);
}

/// <summary>Keeps them in a file of the data folder.</summary>
public sealed class CollapsedRepositories(string dataRoot, IFileSystem files) : ICollapsedRepositories
{
    private readonly IFileSystem _files = files;

    public string FilePath => Path.Combine(dataRoot, "collapsed-repositories.json");

    public bool IsCollapsed(string repository) => throw new NotImplementedException();

    public void Set(string repository, bool isCollapsed) => throw new NotImplementedException(_files.ToString());
}
