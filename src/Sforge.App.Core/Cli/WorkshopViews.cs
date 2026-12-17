namespace Sforge.App.Core.Cli;

/// <summary>
/// The <c>source:</c> of a Decisions or Open entry: <c>&lt;thread id&gt;#&lt;message id&gt;</c>. Thread and Message are null
/// when the text is not of that form; Problem is null when the source is well formed and the message exists.
/// </summary>
public sealed record ReqSource(string Text, string? Thread, string? Message, string? Problem);

/// <summary>A Decisions entry of <c>sforge req show</c>; <see cref="Fields"/> holds every field as written.</summary>
public sealed record DecisionView(
    string Name,
    string? Decision,
    string? Why,
    string? By,
    string? Evidence,
    ReqSource? Source,
    IReadOnlyDictionary<string, string> Fields);

/// <summary>An acceptance case of <c>sforge req show</c>; <see cref="Steps"/> are without their numbers.</summary>
public sealed record CaseView(
    string Id,
    string? Level,
    string? Review,
    string? Given,
    IReadOnlyList<string> Steps,
    string? Evidence,
    IReadOnlyDictionary<string, string> Fields);

/// <summary>An Open entry of <c>sforge req show</c>; <see cref="Options"/> are split at <c>|</c>.</summary>
public sealed record OpenView(
    string Name,
    string? Question,
    IReadOnlyList<string> Options,
    string? Recommend,
    string? Why,
    string? Evidence,
    string? After,
    ReqSource? Source,
    IReadOnlyDictionary<string, string> Fields);

/// <summary>One Progress step; <see cref="Status"/> is todo, doing, done, or na.</summary>
public sealed record StepView(string Id, int Depth, string Status, string Text, string? Note);

/// <summary>The Progress section: <see cref="Next"/> is the first step still todo or doing.</summary>
public sealed record ProgressView(IReadOnlyList<StepView> Steps, string? Next, int Closed, int Total);

/// <summary>The whole req file of a workshop as <c>sforge req show --json</c> prints it (APP-23: the app never parses it).</summary>
public sealed record ReqView(
    string Path,
    IReadOnlyDictionary<string, string> Frontmatter,
    string Goal,
    IReadOnlyList<DecisionView> Decisions,
    IReadOnlyList<CaseView> Acceptance,
    IReadOnlyList<OpenView> Open,
    ProgressView Progress);

/// <summary>The newest result of a case; it covers only <see cref="Commit"/>.</summary>
public sealed record LatestResult(string Result, string Commit, string By, string? Evidence, string? Note, DateTimeOffset RecordedAt);

/// <summary>
/// One acceptance case and its newest result (null when none). <see cref="Ok"/> and <see cref="Problem"/> are what
/// <c>sforge check pr</c> says about the case.
/// </summary>
public sealed record CaseVerification(string Id, string? Level, LatestResult? Latest, bool AtHead, bool Ok, string? Problem);

/// <summary>Counts over the cases; every case is in exactly one of ok, unverified, failed, outdated, needsDeveloper.</summary>
public sealed record VerifySummary(int Total, int Ok, int Unverified, int Failed, int Outdated, int NeedsDeveloper);

/// <summary><c>sforge verify list --json</c>: every acceptance case in req order, judged against <see cref="Head"/>.</summary>
public sealed record VerifyList(string Head, IReadOnlyList<CaseVerification> Cases, VerifySummary Summary);

/// <summary>
/// The data of <c>sforge abandon &lt;id&gt; --json</c>: the workshop, its branch and worktree, and the commits the delete
/// would lose as the CLI prints them ("sha subject").
/// </summary>
public sealed record AbandonView(string Id, string Branch, string? Worktree, IReadOnlyList<string> LostCommits);
