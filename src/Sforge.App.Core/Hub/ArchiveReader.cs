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

    /// <summary>The archive folder of <paramref name="taskId"/> (<c>&lt;repository&gt;\.sforge\archive\&lt;id&gt;</c>); null before <see cref="Use"/>.</summary>
    string? FolderOf(string taskId);
}

/// <summary>Runs <c>sforge archive list|show</c> in the main checkout.</summary>
public sealed class ArchiveReader(IProcessRunner runner) : IArchiveReader
{
    private readonly IProcessRunner _runner = runner;

    public void Use(string repository, string exePath) => throw new NotImplementedException();

    public Task<CliResult<IReadOnlyList<ArchivedTask>>> ListAsync(CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task<CliResult<ArchivedTaskDetail>> ShowAsync(string taskId, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public string? FolderOf(string taskId) => throw new NotImplementedException();
}
