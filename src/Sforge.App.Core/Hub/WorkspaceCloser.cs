using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Hub;

/// <summary>
/// The files of a worktree that no commit has, which a close deletes: each by its path in the worktree, or
/// <see cref="Error"/> with the reason when they could not be read (<see cref="Files"/> is null then).
/// </summary>
public sealed record UncommittedFiles(IReadOnlyList<string>? Files, string? Error);

/// <summary>Closes a merged workspace with <c>sforge close</c> (close-section).</summary>
public interface IWorkspaceCloser
{
    /// <summary>The app opened the repository; its closes run the exe its environment check used.</summary>
    void Use(string repository, string exePath);

    /// <summary>Reads what a close of the workspace in the folder <paramref name="worktree"/> would delete; it changes nothing.</summary>
    Task<UncommittedFiles> ReadUncommittedAsync(string worktree, CancellationToken cancellationToken = default);

    /// <summary>Runs <c>sforge close &lt;id&gt; --json</c> in the repository, then refreshes the list; null when closed, else the message.</summary>
    Task<string?> CloseAsync(string workspaceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The same in <paramref name="repository"/> (null: the one opened last): another one of the group may have a workspace
    /// of the same id. One that knows a single repository ignores it.
    /// </summary>
    Task<string?> CloseAsync(string? repository, string workspaceId, CancellationToken cancellationToken = default) =>
        CloseAsync(workspaceId, cancellationToken);
}

/// <summary>Runs <c>sforge close</c> in the main checkout and refreshes the workspace list after it.</summary>
public sealed class WorkspaceCloser : IWorkspaceCloser
{
    // Removing a worktree and its branch takes seconds; the limit only stops a hung exe.
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(60);

    private readonly IProcessRunner _runner;
    private readonly IWorkspaceSource _workspaces;
    private readonly ForgeHub? _hub;
    private readonly TimeProvider _time;
    private readonly RepositoryExes _exes = new();

    /// <param name="hub">Hears at once that the workspace has ended (ended-event decision); null leaves it to the list.</param>
    public WorkspaceCloser(IProcessRunner runner, IWorkspaceSource workspaces, ForgeHub? hub = null, TimeProvider? time = null)
    {
        _runner = runner;
        _workspaces = workspaces;
        _hub = hub;
        _time = time ?? TimeProvider.System;
    }

    public void Use(string repository, string exePath) => _exes.Use(repository, exePath);

    public Task<UncommittedFiles> ReadUncommittedAsync(string worktree, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task<string?> CloseAsync(string workspaceId, CancellationToken cancellationToken = default) =>
        CloseAsync(null, workspaceId, cancellationToken);

    // The probe of close-section showed that close succeeds while the watcher watches the worktree, so it runs at once.
    public async Task<string?> CloseAsync(string? repository, string workspaceId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        var (folder, exePath) = _exes.OfOrLast(repository) ?? throw new InvalidOperationException("No repository is open to close a workspace in.");
        var run = await new SforgeCli(exePath, _runner, CloseTimeout).CloseAsync(folder, workspaceId, cancellationToken).ConfigureAwait(false);
        if (run.Status != CliStatus.Ok)
        {
            return run.Message;
        }

        var response = run.Value!;
        if (response.ExitCode != 0)
        {
            return string.IsNullOrWhiteSpace(response.Message) ? $"sforge close exited with code {response.ExitCode}." : response.Message;
        }

        _hub?.Apply(new WorkspaceEnded(folder, workspaceId, _time.GetUtcNow()));
        await _workspaces.RefreshAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }
}
