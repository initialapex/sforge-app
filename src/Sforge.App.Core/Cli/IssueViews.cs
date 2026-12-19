namespace Sforge.App.Core.Cli;

/// <summary>
/// One open issue of <c>sforge issue list --json</c> (cli-interface of the CLI): <see cref="Labels"/> are names,
/// <see cref="Assignees"/> logins, <see cref="Workshop"/> the id of the unfinished task linked to it, or null.
/// </summary>
public sealed record IssueSummary(
    int Number,
    string Title,
    string Url,
    IReadOnlyList<string> Labels,
    IReadOnlyList<string> Assignees,
    string? Milestone,
    string? Author,
    DateTimeOffset? UpdatedAt,
    string? Workshop);

/// <summary>The data of <c>sforge issue list --json</c>: the tracker's platform and its open issues, most recently updated first.</summary>
public sealed record IssueList(string Platform, IReadOnlyList<IssueSummary> Issues);

/// <summary>The data of <c>sforge issue show &lt;n&gt; --json</c>: the list fields plus the Markdown body, the state (open or closed) and the creation time.</summary>
public sealed record IssueDetail(
    int Number,
    string Title,
    string Url,
    IReadOnlyList<string> Labels,
    IReadOnlyList<string> Assignees,
    string? Milestone,
    string? Author,
    DateTimeOffset? UpdatedAt,
    string? Workshop,
    string Body,
    string State,
    DateTimeOffset? CreatedAt);

/// <summary>The data of <c>sforge issue create --json</c>.</summary>
public sealed record CreatedIssue(int Number, string Url);
