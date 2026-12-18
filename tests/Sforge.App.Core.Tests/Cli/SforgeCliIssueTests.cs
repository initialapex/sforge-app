using Sforge.App.Core.Cli;
using Sforge.App.Core.Processes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Cli;

/// <summary>
/// <c>issue list</c>, <c>issue show</c> and <c>issue create</c> against the JSON of the CLI's cli-interface decision
/// (Data/issue-*.json), and the answers of a CLI without the issue command (cli-too-old).
/// </summary>
public sealed class SforgeCliIssueTests
{
    private const string Exe = @"C:\t\sforge.exe";
    private const string Repo = @"C:\work\repo";
    private const string Unknown = "Unknown command 'issue'.\nRun 'sforge help' for the commands.\n";
    private const string NotLoggedIn = "gh is not logged in to github.com. Run: gh auth login --hostname github.com";

    private readonly FakeProcessRunner _runner = new();

    private SforgeCli Cli => new(Exe, _runner, TimeSpan.FromSeconds(30));

    private static string Data(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cli", "Data", name));

    private static string Envelope(int exitCode, string message) =>
        $$"""{ "exitCode": {{exitCode}}, "message": "{{message}}", "data": null }""";

    private static bool Is(ProcessRequest r, string sub) =>
        r.FileName == Exe && r.Arguments.Count > 1 && r.Arguments[0] == "issue" && r.Arguments[1] == sub;

    [Fact]
    [Trait("AC", "cli.issue-list")]
    public async Task IssueList_RunsInTheRepository_AndMapsEveryField()
    {
        _runner.On(r => Is(r, "list"), FakeProcessRunner.Exited(0, Data("issue-list.json")));

        var result = await Cli.IssueListAsync(Repo, assignedToMe: false);

        Assert.Equal(CliStatus.Ok, result.Status);
        var request = Assert.Single(_runner.Requests);
        Assert.Equal(["issue", "list", "--json"], request.Arguments);
        Assert.Equal(Repo, request.WorkingDirectory);

        var list = result.Value!;
        Assert.Equal("github", list.Platform);
        Assert.Equal([58, 57], list.Issues.Select(i => i.Number));
        var full = list.Issues[0];
        Assert.Equal("Inbox count does not update after answering in the chat panel", full.Title);
        Assert.Equal("https://github.com/initialapex/sforge-app/issues/58", full.Url);
        Assert.Equal(["bug", "good first issue"], full.Labels);
        Assert.Equal(["initialapex"], full.Assignees);
        Assert.Equal("v1.0", full.Milestone);
        Assert.Equal("scottchang", full.Author);
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 3, 48, 0, TimeSpan.Zero), full.UpdatedAt);
        Assert.Equal("20261218-inbox-count", full.Workshop);
    }

    [Fact]
    [Trait("AC", "cli.issue-list")]
    public async Task IssueList_FillsTheListsACliLeftOut()
    {
        _runner.On(r => Is(r, "list"), FakeProcessRunner.Exited(0, Data("issue-list.json")));

        var bare = (await Cli.IssueListAsync(Repo, assignedToMe: false)).Value!.Issues[1];

        Assert.Empty(bare.Labels);
        Assert.Empty(bare.Assignees);
        Assert.Null(bare.Milestone);
        Assert.Null(bare.Workshop);
    }

    [Fact]
    [Trait("AC", "cli.issue-list")]
    public async Task IssueList_AssignedToMe_PassesAssigneeMe()
    {
        _runner.On(r => Is(r, "list"), FakeProcessRunner.Exited(0, Data("issue-list.json")));

        await Cli.IssueListAsync(Repo, assignedToMe: true);

        Assert.Equal(["issue", "list", "--assignee", "@me", "--json"], Assert.Single(_runner.Requests).Arguments);
    }

    [Fact]
    [Trait("AC", "cli.issue-list")]
    public async Task IssueList_ExitCode1_FailsWithTheCliMessage()
    {
        _runner.On(r => Is(r, "list"), FakeProcessRunner.Exited(1, Envelope(1, NotLoggedIn)));

        var result = await Cli.IssueListAsync(Repo, assignedToMe: false);

        Assert.Equal((CliStatus.Failed, NotLoggedIn), (result.Status, result.Message));
        Assert.Null(result.Value);
    }

    [Fact]
    [Trait("AC", "cli.issue-list")]
    public async Task IssueList_AnExeWithoutTheIssueCommand_IsTooOld()
    {
        _runner.On(r => Is(r, "list"), FakeProcessRunner.Exited(SforgeCli.UsageExitCode, Unknown));

        Assert.Equal(CliStatus.TooOld, (await Cli.IssueListAsync(Repo, assignedToMe: false)).Status);
    }

    [Fact]
    [Trait("AC", "cli.issue-show")]
    public async Task IssueShow_AddsBodyStateAndCreatedAt()
    {
        _runner.On(r => Is(r, "show"), FakeProcessRunner.Exited(0, Data("issue-show.json")));

        var result = await Cli.IssueShowAsync(Repo, 12);

        Assert.Equal(CliStatus.Ok, result.Status);
        var request = Assert.Single(_runner.Requests);
        Assert.Equal(["issue", "show", "12", "--json"], request.Arguments);
        Assert.Equal(Repo, request.WorkingDirectory);
        var issue = result.Value!;
        Assert.Equal((12, "Crash on reconnect", "open"), (issue.Number, issue.Title, issue.State));
        Assert.Equal("## Steps\n1. Unplug\n2. Plug in", issue.Body);
        Assert.Equal(["bug"], issue.Labels);
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 11, 28, 51, TimeSpan.Zero), issue.CreatedAt);
    }

    [Fact]
    [Trait("AC", "cli.issue-show")]
    public async Task IssueShow_ANullBody_IsEmpty()
    {
        var json = Data("issue-show.json").Replace("\"body\": \"## Steps\\n1. Unplug\\n2. Plug in\"", "\"body\": null", StringComparison.Ordinal);
        _runner.On(r => Is(r, "show"), FakeProcessRunner.Exited(0, json));

        var issue = (await Cli.IssueShowAsync(Repo, 12)).Value!;

        Assert.Equal(string.Empty, issue.Body);
    }

    [Fact]
    [Trait("AC", "cli.issue-show")]
    public async Task IssueShow_AnIssueThatDoesNotExist_FailsWithTheCliMessage()
    {
        _runner.On(r => Is(r, "show"), FakeProcessRunner.Exited(1, Envelope(1, "Issue 99 does not exist.")));

        var result = await Cli.IssueShowAsync(Repo, 99);

        Assert.Equal((CliStatus.Failed, "Issue 99 does not exist."), (result.Status, result.Message));
    }

    [Fact]
    [Trait("AC", "cli.issue-create")]
    public async Task IssueCreate_PassesTitleAndBody_AndReadsNumberAndUrl()
    {
        _runner.On(
            r => Is(r, "create"),
            FakeProcessRunner.Exited(0, """{ "exitCode": 0, "message": "Created #34.", "data": { "number": 34, "url": "https://github.com/o/r/issues/34" } }"""));

        var result = await Cli.IssueCreateAsync(Repo, "T", "B");

        Assert.Equal(CliStatus.Ok, result.Status);
        var request = Assert.Single(_runner.Requests);
        Assert.Equal(["issue", "create", "--title", "T", "--body", "B", "--json"], request.Arguments);
        Assert.Equal(Repo, request.WorkingDirectory);
        Assert.Equal(new CreatedIssue(34, "https://github.com/o/r/issues/34"), result.Value);
    }

    [Theory]
    [Trait("AC", "cli.issue-create")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n ")]
    public async Task IssueCreate_WithoutABody_PassesNoBody(string? body)
    {
        _runner.On(
            r => Is(r, "create"),
            FakeProcessRunner.Exited(0, """{ "exitCode": 0, "message": "Created #34.", "data": { "number": 34, "url": "https://github.com/o/r/issues/34" } }"""));

        await Cli.IssueCreateAsync(Repo, "T", body);

        Assert.Equal(["issue", "create", "--title", "T", "--json"], Assert.Single(_runner.Requests).Arguments);
    }

    [Fact]
    [Trait("AC", "cli.issue-create")]
    public async Task IssueCreate_ExitCode1_FailsWithTheCliMessage()
    {
        _runner.On(r => Is(r, "create"), FakeProcessRunner.Exited(1, Envelope(1, NotLoggedIn)));

        var result = await Cli.IssueCreateAsync(Repo, "T", "B");

        Assert.Equal((CliStatus.Failed, NotLoggedIn), (result.Status, result.Message));
    }
}
