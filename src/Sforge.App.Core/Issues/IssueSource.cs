using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Issues;

/// <summary>Reads and creates the tracker's issues of the repository through <c>sforge issue</c> (list-source: no local copy).</summary>
public interface IIssueSource
{
    /// <summary>The repository the calls run in and the exe its environment check used.</summary>
    void Use(string repository, string exePath);

    /// <summary><c>sforge issue list [--assignee @me] --json</c>; TooOld when the exe has no issue command.</summary>
    Task<CliResult<IssueList>> ListAsync(bool assignedToMe, CancellationToken cancellationToken = default);

    /// <summary><c>sforge issue show &lt;n&gt; --json</c>.</summary>
    Task<CliResult<IssueDetail>> ShowAsync(int number, CancellationToken cancellationToken = default);

    /// <summary><c>sforge issue create --title &lt;title&gt; [--body &lt;body&gt;] --json</c>.</summary>
    Task<CliResult<CreatedIssue>> CreateAsync(string title, string? body, CancellationToken cancellationToken = default);
}

/// <summary>Runs <c>sforge issue list|show|create</c> in the main checkout.</summary>
public sealed class IssueSource(IProcessRunner runner) : IIssueSource
{
    private const string NoRepository = "No repository is open to read the issues of.";

    // The CLI asks the tracker over the network (gh or glab); the limit only stops a hung exe.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private readonly IProcessRunner _runner = runner;
    private (string Repository, string ExePath)? _target;

    public void Use(string repository, string exePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(repository);
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        _target = (repository, exePath);
    }

    public Task<CliResult<IssueList>> ListAsync(bool assignedToMe, CancellationToken cancellationToken = default) =>
        _target is { } target
            ? Cli(target.ExePath).IssueListAsync(target.Repository, assignedToMe, cancellationToken)
            : Task.FromResult(CliResult<IssueList>.Failed(NoRepository));

    public Task<CliResult<IssueDetail>> ShowAsync(int number, CancellationToken cancellationToken = default) =>
        _target is { } target
            ? Cli(target.ExePath).IssueShowAsync(target.Repository, number, cancellationToken)
            : Task.FromResult(CliResult<IssueDetail>.Failed(NoRepository));

    public Task<CliResult<CreatedIssue>> CreateAsync(string title, string? body, CancellationToken cancellationToken = default) =>
        _target is { } target
            ? Cli(target.ExePath).IssueCreateAsync(target.Repository, title, body, cancellationToken)
            : Task.FromResult(CliResult<CreatedIssue>.Failed(NoRepository));

    private SforgeCli Cli(string exePath) => new(exePath, _runner, Timeout);
}
