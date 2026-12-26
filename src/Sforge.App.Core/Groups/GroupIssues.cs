using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Groups;

/// <summary>Reads the open issues of any repository of the group, for the overview.</summary>
public interface IGroupIssues
{
    Task<CliResult<IssueList>> ListAsync(string repository, CancellationToken cancellationToken = default);

    /// <summary>The same, only those assigned to the developer when <paramref name="assignedToMe"/>.</summary>
    Task<CliResult<IssueList>> ListAsync(string repository, bool assignedToMe, CancellationToken cancellationToken = default);

    /// <summary><c>sforge issue show</c> in the repository.</summary>
    Task<CliResult<IssueDetail>> ShowAsync(string repository, int number, CancellationToken cancellationToken = default);

    /// <summary><c>sforge issue create</c> in the repository.</summary>
    Task<CliResult<CreatedIssue>> CreateAsync(string repository, string title, string? body, CancellationToken cancellationToken = default);
}

/// <summary>Runs <c>sforge issue list</c> in the repository with the exe the locator finds for it.</summary>
public sealed class GroupIssues(string? sforgeOption, SforgeExeLocator locator, IProcessRunner runner) : IGroupIssues
{
    // The CLI asks the tracker over the network (gh or glab); the limit only stops a hung exe.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    public async Task<CliResult<IssueList>> ListAsync(string repository, CancellationToken cancellationToken = default)
    {
        var exe = await locator.LocateAsync(sforgeOption, repository, cancellationToken).ConfigureAwait(false);
        return exe.Path is { } path
            ? await new SforgeCli(path, runner, Timeout).IssueListAsync(repository, assignedToMe: false, cancellationToken).ConfigureAwait(false)
            : CliResult<IssueList>.Failed($"No sforge.exe was found for {repository}.");
    }

    public Task<CliResult<IssueList>> ListAsync(string repository, bool assignedToMe, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<CliResult<IssueDetail>> ShowAsync(string repository, int number, CancellationToken cancellationToken = default) => throw new NotImplementedException();

    public Task<CliResult<CreatedIssue>> CreateAsync(string repository, string title, string? body, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
