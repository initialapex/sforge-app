using Sforge.App.Core.Cli;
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
    // Removing a worktree and its branch takes seconds; the limit only stops a hung exe.
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(60);

    private readonly IProcessRunner _runner;
    private readonly IWorkspaceSource _workspaces;
    private (string Repository, string ExePath)? _target;

    public WorkspaceCloser(IProcessRunner runner, IWorkspaceSource workspaces)
    {
        _runner = runner;
        _workspaces = workspaces;
    }

    public void Use(string repository, string exePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(repository);
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        _target = (repository, exePath);
    }

    // The probe of close-section showed that close succeeds while the watcher watches the worktree, so it runs at once.
    public async Task<string?> CloseAsync(string workspaceId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        var (repository, exePath) = _target ?? throw new InvalidOperationException("No repository is open to close a workspace in.");
        var run = await new SforgeCli(exePath, _runner, CloseTimeout).CloseAsync(repository, workspaceId, cancellationToken).ConfigureAwait(false);
        if (run.Status != CliStatus.Ok)
        {
            return run.Message;
        }

        var response = run.Value!;
        if (response.ExitCode != 0)
        {
            return string.IsNullOrWhiteSpace(response.Message) ? $"sforge close exited with code {response.ExitCode}." : response.Message;
        }

        await _workspaces.RefreshAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }
}
