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

/// <summary>
/// Abandons a workspace with <c>sforge abandon</c> (abandon-runs-cli, abandon-shapes). Both repositories of a group may
/// have a workspace of the same id, so an abandon names the repository it was asked for in.
/// </summary>
public interface IWorkspaceAbandoner
{
    /// <summary>The app opened the repository; its abandons run the exe its environment check used.</summary>
    void Use(string repository, string exePath);

    /// <summary>
    /// Runs <c>sforge abandon &lt;id&gt; --json</c> (no <c>--yes</c>) in the repository and <c>git status --porcelain</c> in
    /// <paramref name="worktree"/>; both read only.
    /// </summary>
    Task<AbandonPreviewResult> PreviewAsync(string workspaceId, string worktree, CancellationToken cancellationToken = default);

    /// <summary>The same in <paramref name="repository"/> (null: the one opened last); one that knows a single repository ignores it.</summary>
    Task<AbandonPreviewResult> PreviewAsync(string? repository, string workspaceId, string worktree, CancellationToken cancellationToken = default) =>
        PreviewAsync(workspaceId, worktree, cancellationToken);

    /// <summary>
    /// Runs <c>sforge abandon &lt;id&gt; --yes [--reason &lt;trimmed reason&gt;] --json</c> in the repository, then refreshes the
    /// list; null when abandoned, else the CLI's message. A blank reason passes no <c>--reason</c>.
    /// </summary>
    Task<string?> AbandonAsync(string workspaceId, string? reason, CancellationToken cancellationToken = default);

    /// <summary>The same in <paramref name="repository"/> (null: the one opened last); one that knows a single repository ignores it.</summary>
    Task<string?> AbandonAsync(string? repository, string workspaceId, string? reason, CancellationToken cancellationToken = default) =>
        AbandonAsync(workspaceId, reason, cancellationToken);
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
    private readonly ForgeHub? _hub;
    private readonly TimeProvider _time;
    private readonly RepositoryExes _exes = new();

    /// <param name="hub">Hears at once that the workspace has ended (ended-event decision); null leaves it to the list.</param>
    public WorkspaceAbandoner(IProcessRunner runner, IWorkspaceSource workspaces, ForgeHub? hub = null, TimeProvider? time = null)
    {
        _runner = runner;
        _workspaces = workspaces;
        _hub = hub;
        _time = time ?? TimeProvider.System;
    }

    public void Use(string repository, string exePath) => _exes.Use(repository, exePath);

    public Task<AbandonPreviewResult> PreviewAsync(string workspaceId, string worktree, CancellationToken cancellationToken = default) =>
        PreviewAsync(null, workspaceId, worktree, cancellationToken);

    public async Task<AbandonPreviewResult> PreviewAsync(string? repository, string workspaceId, string worktree, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        ArgumentException.ThrowIfNullOrEmpty(worktree);
        var (folder, exePath) = Target(repository);
        var preview = new SforgeCli(exePath, _runner, AbandonTimeout).AbandonPreviewAsync(folder, workspaceId, cancellationToken);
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

    public Task<string?> AbandonAsync(string workspaceId, string? reason, CancellationToken cancellationToken = default) =>
        AbandonAsync(null, workspaceId, reason, cancellationToken);

    public async Task<string?> AbandonAsync(string? repository, string workspaceId, string? reason, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        var (folder, exePath) = Target(repository);
        var trimmed = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        var run = await new SforgeCli(exePath, _runner, AbandonTimeout).AbandonAsync(folder, workspaceId, trimmed, cancellationToken).ConfigureAwait(false);
        if (run.Status != CliStatus.Ok)
        {
            return run.Message;
        }

        var response = run.Value!;
        if (response.ExitCode != 0)
        {
            return Fallback(response.Message, $"sforge abandon exited with code {response.ExitCode}.");
        }

        _hub?.Apply(new WorkspaceEnded(folder, workspaceId, _time.GetUtcNow()));
        await _workspaces.RefreshAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }

    private (string Repository, string ExePath) Target(string? repository) =>
        _exes.Of(repository) ?? throw new InvalidOperationException("No repository is open to abandon a workspace in.");

    private static string Fallback(string message, string fallback) =>
        string.IsNullOrWhiteSpace(message) ? fallback : message;
}
