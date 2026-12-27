using System.Collections.Concurrent;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Groups;

/// <summary>Reads and creates the tracker's issues of any repository of the group.</summary>
public interface IGroupIssues
{
    /// <summary>The open issues, only those assigned to the developer when <paramref name="assignedToMe"/>.</summary>
    Task<CliResult<IssueList>> ListAsync(string repository, bool assignedToMe = false, CancellationToken cancellationToken = default);

    /// <summary><c>sforge issue show</c> in the repository.</summary>
    Task<CliResult<IssueDetail>> ShowAsync(string repository, int number, CancellationToken cancellationToken = default);

    /// <summary><c>sforge issue create</c> in the repository.</summary>
    Task<CliResult<CreatedIssue>> CreateAsync(string repository, string title, string? body, CancellationToken cancellationToken = default);
}

/// <summary>Runs <c>sforge issue</c> in the repository with the exe the locator finds for it.</summary>
public sealed class GroupIssues(string? sforgeOption, SforgeExeLocator locator, IProcessRunner runner) : IGroupIssues
{
    // The CLI asks the tracker over the network (gh or glab); the limit only stops a hung exe.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    // To look for the exe asks git and claude, too long before every read. After a failure it is looked for again: the
    // sforge plugin may have been updated.
    private readonly ConcurrentDictionary<string, string> _found = new(StringComparer.OrdinalIgnoreCase);

    public Task<CliResult<IssueList>> ListAsync(string repository, bool assignedToMe = false, CancellationToken cancellationToken = default) =>
        RunAsync(repository, cli => cli.IssueListAsync(repository, assignedToMe, cancellationToken), cancellationToken);

    public Task<CliResult<IssueDetail>> ShowAsync(string repository, int number, CancellationToken cancellationToken = default) =>
        RunAsync(repository, cli => cli.IssueShowAsync(repository, number, cancellationToken), cancellationToken);

    public Task<CliResult<CreatedIssue>> CreateAsync(string repository, string title, string? body, CancellationToken cancellationToken = default) =>
        RunAsync(repository, cli => cli.IssueCreateAsync(repository, title, body, cancellationToken), cancellationToken);

    private async Task<CliResult<T>> RunAsync<T>(string repository, Func<SforgeCli, Task<CliResult<T>>> run, CancellationToken cancellationToken)
        where T : class
    {
        if (!_found.TryGetValue(repository, out var path))
        {
            path = (await locator.LocateAsync(sforgeOption, repository, cancellationToken).ConfigureAwait(false)).Path;
            if (path is null)
            {
                return CliResult<T>.Failed($"No sforge.exe was found for {repository}.");
            }

            _found[repository] = path;
        }

        var result = await run(new SforgeCli(path, runner, Timeout)).ConfigureAwait(false);
        if (result.Status != CliStatus.Ok)
        {
            _found.TryRemove(repository, out _);
        }

        return result;
    }
}
