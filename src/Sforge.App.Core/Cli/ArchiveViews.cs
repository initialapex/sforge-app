namespace Sforge.App.Core.Cli;

/// <summary>
/// One finished workshop of <c>sforge archive list --json</c> (cli-archive-output). <see cref="Status"/> is merged,
/// abandoned or released; <see cref="Pr"/> and <see cref="Reason"/> are null when the archive has none.
/// </summary>
public sealed record ArchivedTask(
    string Id,
    string Title,
    string Type,
    string Status,
    DateTimeOffset? Started,
    DateTimeOffset? Closed,
    string? Pr,
    string? Reason,
    string? Branch);

/// <summary>
/// <c>sforge archive show &lt;id&gt; --json</c>: the finished workshop, its archived req file in the shape of
/// <c>req show</c>, and its archived verification results in the shape of <c>verify list</c> (null when the archive
/// has no results: made before results were archived, or none was ever recorded).
/// </summary>
public sealed record ArchivedTaskDetail(ArchivedTask Workspace, ReqView Req, VerifyList? Verify);
