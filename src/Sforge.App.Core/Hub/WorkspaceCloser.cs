using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Hub;

/// <summary>Closes a merged workspace with <c>sforge close</c> (close-section).</summary>
public interface IWorkspaceCloser
{
    /// <summary>The repository the closes run in and the exe its environment check used.</summary>
    void Use(string repository, string exePath);

    /// <summary>Runs <c>sforge close &lt;id&gt; --json</c> in the repository, then refreshes the list; null when closed, else the message.</summary>
    Task<string?> CloseAsync(string workspaceId, CancellationToken cancellationToken = default);
}

/// <summary>Runs <c>sforge close</c> in the main checkout and refreshes the workspace list after it.</summary>
public sealed class WorkspaceCloser : IWorkspaceCloser
{
    private readonly IProcessRunner _runner;
    private readonly IWorkspaceSource _workspaces;

    public WorkspaceCloser(IProcessRunner runner, IWorkspaceSource workspaces)
    {
        _runner = runner;
        _workspaces = workspaces;
    }

    public void Use(string repository, string exePath) => throw new NotImplementedException();

    public Task<string?> CloseAsync(string workspaceId, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
