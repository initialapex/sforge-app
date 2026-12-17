using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Hub;

/// <summary>
/// What abandoning a workspace would lose: the commits the CLI lists ("sha subject", in its order) and the number of
/// files with changes that are not committed (the lines of <c>git status --porcelain</c> in the worktree).
/// </summary>
public sealed record AbandonPreview(IReadOnlyList<string> LostCommits, int UncommittedFiles);

/// <summary>
/// The outcome of reading what abandoning would lose: <see cref="Preview"/> when it was read, else
/// <see cref="Error"/> with the message of the CLI or git (abandon-read-failure).
/// </summary>
public sealed record AbandonPreviewResult(AbandonPreview? Preview, string? Error);

/// <summary>Abandons a workspace with <c>sforge abandon</c> (abandon-runs-cli, abandon-shapes).</summary>
public interface IWorkspaceAbandoner
{
    /// <summary>The repository the abandons run in and the exe its environment check used.</summary>
    void Use(string repository, string exePath);

    /// <summary>
    /// Runs <c>sforge abandon &lt;id&gt; --json</c> (no <c>--yes</c>) in the repository and <c>git status --porcelain</c> in
    /// <paramref name="worktree"/>; both read only.
    /// </summary>
    Task<AbandonPreviewResult> PreviewAsync(string workspaceId, string worktree, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs <c>sforge abandon &lt;id&gt; --yes [--reason &lt;trimmed reason&gt;] --json</c> in the repository, then refreshes the
    /// list; null when abandoned, else the CLI's message. A blank reason passes no <c>--reason</c>.
    /// </summary>
    Task<string?> AbandonAsync(string workspaceId, string? reason, CancellationToken cancellationToken = default);
}

/// <summary>Runs <c>sforge abandon</c> in the main checkout and refreshes the workspace list after it.</summary>
public sealed class WorkspaceAbandoner : IWorkspaceAbandoner
{
    private readonly IProcessRunner _runner;
    private readonly IWorkspaceSource _workspaces;

    public WorkspaceAbandoner(IProcessRunner runner, IWorkspaceSource workspaces)
    {
        _runner = runner;
        _workspaces = workspaces;
    }

    public void Use(string repository, string exePath) => throw new NotImplementedException();

    public Task<AbandonPreviewResult> PreviewAsync(string workspaceId, string worktree, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task<string?> AbandonAsync(string workspaceId, string? reason, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
