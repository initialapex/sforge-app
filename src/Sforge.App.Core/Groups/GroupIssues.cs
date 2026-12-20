using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Groups;

/// <summary>Reads the open issues of any repository of the group, for the overview.</summary>
public interface IGroupIssues
{
    Task<CliResult<IssueList>> ListAsync(string repository, CancellationToken cancellationToken = default);
}

/// <summary>Runs <c>sforge issue list</c> in the repository with the exe the locator finds for it.</summary>
public sealed class GroupIssues(string? sforgeOption, SforgeExeLocator locator, IProcessRunner runner) : IGroupIssues
{
    public Task<CliResult<IssueList>> ListAsync(string repository, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException($"{sforgeOption} {locator} {runner}");
}
