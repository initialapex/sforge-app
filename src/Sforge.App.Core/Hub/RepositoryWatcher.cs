namespace Sforge.App.Core.Hub;

/// <summary>Tells the workspace source that a workspace may have changed on disk (file-events decision).</summary>
public interface IRepositoryWatcher : IDisposable
{
    /// <summary>Raised on a thread-pool thread for every relevant file event; the source debounces.</summary>
    event EventHandler? Changed;

    /// <summary>Watches the repository's worktree root and the <c>.sforge</c> folder of each workspace path; replaces the previous set.</summary>
    void Watch(string repository, IReadOnlyList<string> workspacePaths);
}

/// <summary>
/// FileSystemWatcher on <c>&lt;repo&gt;/&lt;worktreeRoot&gt;</c> (folders, not recursive) and on each workspace's
/// <c>.sforge</c> folder, passing on only <c>req.md</c> and <c>sessions/*.json</c>.
/// </summary>
public sealed class RepositoryWatcher : IRepositoryWatcher
{
    public event EventHandler? Changed;

    public void Watch(string repository, IReadOnlyList<string> workspacePaths) => throw new NotImplementedException();

    public void Dispose() => throw new NotImplementedException();

    // Keeps the compiler quiet about the unused event until the watcher is implemented.
    private void Raise() => Changed?.Invoke(this, EventArgs.Empty);
}
