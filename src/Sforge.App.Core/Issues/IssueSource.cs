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
    private readonly IProcessRunner _runner = runner;

    public void Use(string repository, string exePath) => throw new NotImplementedException();

    public Task<CliResult<IssueList>> ListAsync(bool assignedToMe, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task<CliResult<IssueDetail>> ShowAsync(int number, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task<CliResult<CreatedIssue>> CreateAsync(string title, string? body, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
