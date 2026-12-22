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
public sealed class ArchiveReader(IProcessRunner runner) : IArchiveReader
{
    private const string NoRepository = "No repository is open to read the archive of.";

    // Reading the archive is a few small files; the limit only stops a hung exe.
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(30);

    private readonly IProcessRunner _runner = runner;
    private (string Repository, string ExePath)? _target;

    public void Use(string repository, string exePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(repository);
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        _target = (repository, exePath);
    }

    public Task<CliResult<IReadOnlyList<ArchivedTask>>> ListAsync(CancellationToken cancellationToken = default)
    {
        if (_target is not { } target)
        {
            return Task.FromResult(CliResult<IReadOnlyList<ArchivedTask>>.Failed(NoRepository));
        }

        return new SforgeCli(target.ExePath, _runner, ReadTimeout).ArchiveListAsync(target.Repository, cancellationToken);
    }

    public Task<CliResult<ArchivedTaskDetail>> ShowAsync(string taskId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(taskId);
        if (_target is not { } target)
        {
            return Task.FromResult(CliResult<ArchivedTaskDetail>.Failed(NoRepository));
        }

        return new SforgeCli(target.ExePath, _runner, ReadTimeout).ArchiveShowAsync(target.Repository, taskId, cancellationToken);
    }

    public string? FolderOf(string taskId) =>
        _target is { } target ? Path.Combine(target.Repository, ".sforge", "archive", taskId) : null;
}
