using Sforge.App.Core.Cli;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Issues;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Fakes;

/// <summary>A group whose repositories the test sets; nothing follows them.</summary>
public sealed class SettableGroup(RepositoryGroup? current) : IOpenGroup
{
    public RepositoryGroup? Current { get; private set; } = current;

    public event EventHandler? Changed;

    public void Open(RepositoryGroup group)
    {
        Current = group;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Close()
    {
        Current = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Enter(string repository)
    {
    }

    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

/// <summary>The issues of the repositories of a group; a held list or create waits until the test completes it.</summary>
public sealed class HeldGroupIssues : IGroupIssues
{
    public List<(string Repository, bool Mine)> Lists { get; } = [];

    public Dictionary<string, CliResult<IssueList>> Results { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, TaskCompletionSource<CliResult<IssueList>>> Held { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<(string Repository, int Number)> Shows { get; } = [];

    public List<(string Repository, string Title)> Created { get; } = [];

    public TaskCompletionSource<CliResult<CreatedIssue>>? HeldCreate { get; set; }

    public static CliResult<IssueList> Listed(params IssueSummary[] issues) => CliResult<IssueList>.Ok(new IssueList("github", issues), string.Empty);

    public void Set(string repository, params IssueSummary[] issues) => Results[repository] = Listed(issues);

    /// <summary>The Issues page of the group over the harness's hub and agents.</summary>
    public IssuesViewModel Page(SwitchHarness h, IOpenGroup group, FakeFileSystem? files = null)
    {
        files ??= new FakeFileSystem();
        foreach (var folder in (string[])[SwitchHarness.A, SwitchHarness.B])
        {
            files.Directories.Add(folder);
            files.Directories.Add(folder + @"\.git");
            files.Files[folder + @"\.sforge.json"] = "{}";
        }

        return new IssuesViewModel(
            h.Hub, new FakeIssueSource(), new IssueSettings(@"C:\data", files), h.Localizer, h.Time, null, h.Sessions, h.Sessions,
            new FakeClaudeAvailability(true), h.Notifications, group, this, files);
    }

    public Task<CliResult<IssueList>> ListAsync(string repository, bool assignedToMe = false, CancellationToken cancellationToken = default)
    {
        Lists.Add((repository, assignedToMe));
        return Held.TryGetValue(repository, out var held) ? held.Task : Task.FromResult(Results.GetValueOrDefault(repository) ?? Listed());
    }

    public Task<CliResult<IssueDetail>> ShowAsync(string repository, int number, CancellationToken cancellationToken = default)
    {
        Shows.Add((repository, number));
        return Task.FromResult(CliResult<IssueDetail>.Failed("no body"));
    }

    public Task<CliResult<CreatedIssue>> CreateAsync(string repository, string title, string? body, CancellationToken cancellationToken = default)
    {
        Created.Add((repository, title));
        return HeldCreate?.Task ?? Task.FromResult(CliResult<CreatedIssue>.Ok(new CreatedIssue(59, "https://x/59"), string.Empty));
    }
}
