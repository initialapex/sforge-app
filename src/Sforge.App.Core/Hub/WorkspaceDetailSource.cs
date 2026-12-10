using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Hub;

/// <summary>Keeps the hub's details slice current (detail-refresh decision).</summary>
public interface IWorkspaceDetailSource
{
    /// <summary>Reads one workspace now (the detail page opened); completes when the hub holds the result.</summary>
    Task RefreshDetailAsync(string workspaceId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs <c>sforge req show</c> and <c>sforge verify list</c> in a workspace's worktree when the workspace is new, its list
/// row changed, its <c>req.md</c> or <c>verify.json</c> changed, or a screen asks; re-runs <c>verify list</c> on every
/// list for workspaces in phase verify, integrate, or pr. At most <see cref="MaxProcesses"/> processes run at once,
/// reads of one workspace never overlap, and triggers during a read queue one more.
/// </summary>
public sealed class WorkspaceDetailSource : IWorkspaceDetailSource, IDisposable
{
    public const int MaxProcesses = 4;

    public WorkspaceDetailSource(ForgeHub hub, IProcessRunner runner, IRepositoryWatcher watcher, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(watcher);
        ArgumentNullException.ThrowIfNull(time);
    }

    public Task RefreshDetailAsync(string workspaceId, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public void Dispose()
    {
    }

    /// <summary>The workspace source opened a repository with this exe; reads of another repository end.</summary>
    internal void Open(string repository, string exePath) => throw new NotImplementedException();

    /// <summary>A list of <paramref name="repository"/> succeeded: read what is new or changed, re-verify late phases.</summary>
    internal void Listed(string repository, IReadOnlyList<WorkspaceInfo> workspaces) => throw new NotImplementedException();
}
