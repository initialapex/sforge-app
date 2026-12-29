using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Hub;

/// <summary>
/// The files of a worktree that no commit has, which a close deletes: each by its path in the worktree, or
/// <see cref="Error"/> with the reason when they could not be read (<see cref="Files"/> is null then).
/// </summary>
public sealed record UncommittedFiles(IReadOnlyList<string>? Files, string? Error)
{
    /// <summary>True when the reason is the app's own finding that the .git link is broken: a page says it in its language.</summary>
    public bool IsLinkBroken { get; init; }
}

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

    /// <summary>
    /// The same; <paramref name="discardUncommitted"/> says that the developer agreed to delete the uncommitted files, without
    /// which the CLI refuses since 0.7.0. A closer that deletes nothing ignores it.
    /// </summary>
    Task<string?> CloseAsync(string? repository, string workspaceId, bool discardUncommitted, CancellationToken cancellationToken = default) =>
        CloseAsync(repository, workspaceId, cancellationToken);
}

/// <summary>Runs <c>sforge close</c> in the main checkout and refreshes the workspace list after it.</summary>
public sealed class WorkspaceCloser : IWorkspaceCloser
{
    // Removing a worktree and its branch takes seconds; the limit only stops a hung exe.
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(60);

    // git reads one worktree; the limit only stops a hung git.
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(30);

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

    public async Task<UncommittedFiles> ReadUncommittedAsync(string worktree, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(worktree);

        // In a folder whose .git link is broken git answers for the repository around it, which knows nothing of these files.
        var (up, error) = await GitAsync(worktree, ["rev-parse", "--show-cdup"], cancellationToken).ConfigureAwait(false);
        if (error is null && up.Trim().Length > 0)
        {
            return new UncommittedFiles(null, "The folder is not the top of a git worktree; its .git link may be broken.") { IsLinkBroken = true };
        }

        if (error is not null)
        {
            return new UncommittedFiles(null, error);
        }

        // Every file by its name, whatever the developer's git configuration hides or quotes.
        string[] arguments = ["status", "--porcelain", "-z", "--untracked-files=all", "--ignore-submodules=none"];
        (var status, error) = await GitAsync(worktree, arguments, cancellationToken).ConfigureAwait(false);
        return error is null ? new UncommittedFiles(FilesOf(status), null) : new UncommittedFiles(null, error);
    }

    public Task<string?> CloseAsync(string workspaceId, CancellationToken cancellationToken = default) =>
        CloseAsync(null, workspaceId, cancellationToken);

    public Task<string?> CloseAsync(string? repository, string workspaceId, CancellationToken cancellationToken = default) =>
        CloseAsync(repository, workspaceId, false, cancellationToken);

    // The probe of close-section showed that close succeeds while the watcher watches the worktree, so it runs at once.
    public async Task<string?> CloseAsync(string? repository, string workspaceId, bool discardUncommitted, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(workspaceId);
        var (folder, exePath) = _exes.OfOrLast(repository) ?? throw new InvalidOperationException("No repository is open to close a workspace in.");
        var run = await new SforgeCli(exePath, _runner, CloseTimeout).CloseAsync(folder, workspaceId, discardUncommitted, cancellationToken).ConfigureAwait(false);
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

    private async Task<(string Output, string? Error)> GitAsync(string worktree, string[] arguments, CancellationToken cancellationToken)
    {
        var git = await _runner.RunAsync(new ProcessRequest("git", arguments, worktree, ReadTimeout), cancellationToken).ConfigureAwait(false);
        var message = git.StdErr.Trim();

        // For a folder that it cannot list git only warns, and exits with 0: what it printed is not all.
        var error = !git.Started ? "git could not be started."
            : git.TimedOut ? $"git {arguments[0]} timed out after {ReadTimeout.TotalSeconds:0} s."
            : message.Length > 0 ? message
            : git.ExitCode == 0 ? null
            : $"git {arguments[0]} exited with code {git.ExitCode}.";
        return (git.StdOut, error);
    }

    // "XY path" records, each ended by a NUL; a rename or a copy has its old path in a record of its own.
    private static List<string> FilesOf(string status)
    {
        var files = new List<string>();
        var records = status.Split('\0');
        for (var i = 0; i < records.Length; i++)
        {
            // The process runner ends the output with a line break.
            var record = records[i].TrimEnd('\n');
            if (record.Length == 0)
            {
                continue;
            }

            files.Add(record[3..]);
            if (record.AsSpan(0, 2).ContainsAny('R', 'C'))
            {
                i++;
            }
        }

        return files;
    }
}
