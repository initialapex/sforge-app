using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Hub;

/// <summary>Keeps the hub's workspace slice current from <c>sforge list --json</c> (refresh-trigger decision).</summary>
public interface IWorkspaceSource
{
    /// <summary>Opens a repository with the exe its environment check used; the same repository again only refreshes.</summary>
    Task OpenAsync(string repository, string exePath, CancellationToken cancellationToken = default);

    /// <summary>Runs the list again (window activated, refresh button); queued behind a run in progress.</summary>
    Task RefreshAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs <c>sforge list</c> on open, 300 ms after the last file event of a burst, every 60 s, and on request; runs
/// never overlap, and triggers during a run queue one more run.
/// </summary>
public sealed class WorkspaceSource : IWorkspaceSource, IDisposable
{
    public static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(300);
    public static readonly TimeSpan SafetyInterval = TimeSpan.FromSeconds(60);

    public WorkspaceSource(ForgeHub hub, IProcessRunner runner, IRepositoryWatcher watcher, TimeProvider time) =>
        throw new NotImplementedException();

    public Task OpenAsync(string repository, string exePath, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task RefreshAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public void Dispose() => throw new NotImplementedException();
}
