using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Hub;

/// <summary>Reads the finished workshops of the repository through <c>sforge archive</c> (cli-archive-output, archive-reads).</summary>
public interface IArchiveReader
{
    /// <summary>The repository the reads run in and the exe its environment check used.</summary>
    void Use(string repository, string exePath);

    /// <summary><c>sforge archive list --json</c> in the repository; TooOld when the exe has no archive command.</summary>
    Task<CliResult<IReadOnlyList<ArchivedTask>>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary><c>sforge archive show &lt;id&gt; --json</c> in the repository; TooOld when the exe has no archive command.</summary>
    Task<CliResult<ArchivedTaskDetail>> ShowAsync(string taskId, CancellationToken cancellationToken = default);

    /// <summary>The same for <paramref name="repository"/>, any one of the open group (finished-multi-repo). One that knows a single repository ignores it.</summary>
    Task<CliResult<IReadOnlyList<ArchivedTask>>> ListAsync(string repository, CancellationToken cancellationToken = default) => ListAsync(cancellationToken);

    /// <summary>The same for <paramref name="repository"/>, any one of the open group. One that knows a single repository ignores it.</summary>
    Task<CliResult<ArchivedTaskDetail>> ShowAsync(string repository, string taskId, CancellationToken cancellationToken = default) => ShowAsync(taskId, cancellationToken);

    /// <summary>The archive folder of <paramref name="taskId"/> (<c>&lt;repository&gt;\.sforge\archive\&lt;id&gt;</c>); null before <see cref="Use"/>.</summary>
    string? FolderOf(string taskId);
}

/// <summary>Runs <c>sforge archive list|show</c> in the main checkout.</summary>
/// <param name="locate">Finds the exe of a repository of the group that the app did not open; null when there is only one.</param>
public sealed class ArchiveReader(IProcessRunner runner, Func<string, CancellationToken, Task<string?>>? locate = null) : IArchiveReader
{
    private const string NoRepository = "No repository is open to read the archive of.";

    // Reading the archive is a few small files; the limit only stops a hung exe.
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(30);

    private readonly RepositoryExes _exes = new();

    public void Use(string repository, string exePath) => _exes.Use(repository, exePath);

    public Task<CliResult<IReadOnlyList<ArchivedTask>>> ListAsync(CancellationToken cancellationToken = default) =>
        ReadAsync(null, (cli, folder) => cli.ArchiveListAsync(folder, cancellationToken), cancellationToken);

    public Task<CliResult<ArchivedTaskDetail>> ShowAsync(string taskId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(taskId);
        return ReadAsync(null, (cli, folder) => cli.ArchiveShowAsync(folder, taskId, cancellationToken), cancellationToken);
    }

    public Task<CliResult<IReadOnlyList<ArchivedTask>>> ListAsync(string repository, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(repository);
        return ReadAsync(repository, (cli, folder) => cli.ArchiveListAsync(folder, cancellationToken), cancellationToken);
    }

    public Task<CliResult<ArchivedTaskDetail>> ShowAsync(string repository, string taskId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(repository);
        ArgumentException.ThrowIfNullOrEmpty(taskId);
        return ReadAsync(repository, (cli, folder) => cli.ArchiveShowAsync(folder, taskId, cancellationToken), cancellationToken);
    }

    public string? FolderOf(string taskId) =>
        _exes.Of(null) is { } target ? Path.Combine(target.Repository, ".sforge", "archive", taskId) : null;

    // Never with the exe of another repository: each may pin its own version.
    private async Task<CliResult<T>> ReadAsync<T>(
        string? repository, Func<SforgeCli, string, Task<CliResult<T>>> read, CancellationToken cancellationToken)
        where T : class
    {
        var target = _exes.Of(repository);
        if (target is null && repository is not null && locate is not null && await locate(repository, cancellationToken).ConfigureAwait(false) is { } found)
        {
            target = (repository, found);
        }

        return target is { } known
            ? await read(new SforgeCli(known.ExePath, runner, ReadTimeout), known.Repository).ConfigureAwait(false)
            : CliResult<T>.Failed(repository is null ? NoRepository : $"No sforge.exe was found for {repository}.");
    }
}
