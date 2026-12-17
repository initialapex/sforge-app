using Sforge.App.Core.Cli;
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
    // Like 收尾: removing a worktree and its branch takes seconds; the limit only stops a hung exe.
    private static readonly TimeSpan AbandonTimeout = TimeSpan.FromSeconds(60);

    // git status reads one worktree; the limit only stops a hung git.
    private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(30);

    private readonly IProcessRunner _runner;
    private readonly IWorkspaceSource _workspaces;
    private (string Repository, string ExePath)? _target;

    public WorkspaceAbandoner(IProcessRunner runner, IWorkspaceSource workspaces)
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

    public async Task<AbandonPreviewResult> PreviewAsync(string workspaceId, string worktree, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        ArgumentException.ThrowIfNullOrEmpty(worktree);
        var (repository, exePath) = Target();
        var preview = new SforgeCli(exePath, _runner, AbandonTimeout).AbandonPreviewAsync(repository, workspaceId, cancellationToken);
        var status = _runner.RunAsync(new ProcessRequest("git", ["status", "--porcelain"], worktree, StatusTimeout), cancellationToken);
        await Task.WhenAll(preview, status).ConfigureAwait(false);

        var view = await preview.ConfigureAwait(false);
        if (view.Status != CliStatus.Ok)
        {
            return new AbandonPreviewResult(null, view.Message);
        }

        var git = await status.ConfigureAwait(false);
        var gitError = !git.Started ? "git could not be started."
            : git.TimedOut ? $"git status timed out after {StatusTimeout.TotalSeconds:0} s."
            : git.ExitCode != 0 ? Fallback((git.StdErr.Trim().Length > 0 ? git.StdErr : git.StdOut).Trim(), $"git status exited with code {git.ExitCode}.")
            : null;
        if (gitError is not null)
        {
            return new AbandonPreviewResult(null, gitError);
        }

        var uncommitted = git.StdOut.Split('\n').Count(line => line.Trim().Length > 0);
        return new AbandonPreviewResult(new AbandonPreview(view.Value!.LostCommits, uncommitted), null);
    }

    public async Task<string?> AbandonAsync(string workspaceId, string? reason, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        var (repository, exePath) = Target();
        var trimmed = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        var run = await new SforgeCli(exePath, _runner, AbandonTimeout).AbandonAsync(repository, workspaceId, trimmed, cancellationToken).ConfigureAwait(false);
        if (run.Status != CliStatus.Ok)
        {
            return run.Message;
        }

        var response = run.Value!;
        if (response.ExitCode != 0)
        {
            return Fallback(response.Message, $"sforge abandon exited with code {response.ExitCode}.");
        }

        await _workspaces.RefreshAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }

    private (string Repository, string ExePath) Target() =>
        _target ?? throw new InvalidOperationException("No repository is open to abandon a workspace in.");

    private static string Fallback(string message, string fallback) =>
        string.IsNullOrWhiteSpace(message) ? fallback : message;
}
