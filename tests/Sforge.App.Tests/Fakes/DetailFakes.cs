using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Fakes;

/// <summary>Records which workspaces the detail page asked to read again.</summary>
public sealed class FakeWorkspaceDetailSource : IWorkspaceDetailSource
{
    public List<string> Refreshed { get; } = [];

    public Task RefreshDetailAsync(string workspaceId, CancellationToken cancellationToken = default)
    {
        Refreshed.Add(workspaceId);
        return Task.CompletedTask;
    }
}

/// <summary>Records the folders opened in File Explorer.</summary>
public sealed class RecordingFolderOpener : IFolderOpener
{
    public List<string> Opened { get; } = [];

    public void Open(string folder) => Opened.Add(folder);
}

/// <summary>Records the workspaces a list row asked to open.</summary>
public sealed class FakeWorkspaceOpener : IWorkspaceOpener
{
    public List<string> Opened { get; } = [];

    public void Open(string workspaceId) => Opened.Add(workspaceId);
}

/// <summary>
/// A hub, a fixed clock and the detail page's fakes, with builders for the CLI views (req show, verify list) that
/// the details slice holds.
/// </summary>
public sealed class DetailHarness
{
    public const string Repo = @"C:\work\repo";
    public const string Head = "1111111aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    public static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.FromHours(8));

    public FakeTimeProvider Time { get; } = new(Now);

    public ForgeHub Hub { get; } = new(null);

    public FakeWorkspaceDetailSource Details { get; } = new();

    public FakeNavigationService Navigation { get; } = new();

    public RecordingFolderOpener Folders { get; } = new();

    public FakeTerminalLauncher Terminal { get; } = new();

    public WorkspaceDetailViewModel Create(AppLocale locale = AppLocale.TraditionalChinese) =>
        new(Hub, Details, Navigation, Folders, Terminal, new Localizer(locale), Time);

    public static WorkspaceInfo Ws(
        string id,
        string phase = "implement",
        AgentActivity activity = AgentActivity.Idle,
        DateTimeOffset? updated = null,
        string? title = null,
        string type = "feat",
        string? branch = null) =>
        new(id, title ?? "Title " + id, type, phase, branch ?? "feat/" + id, Repo + @"\.claude\worktrees\" + id, activity, updated);

    /// <summary>Opens the repository once and lists the workspaces.</summary>
    public void List(params WorkspaceInfo[] workspaces)
    {
        if (Hub.State.RepositoryPath is null)
        {
            Hub.Apply(new RepositoryOpened(Repo, Time.GetUtcNow()));
        }

        Hub.Apply(new WorkspacesListed(workspaces, Time.GetUtcNow()));
    }

    public void Read(string id, ReqView? req, VerifyList? verify) => Hub.Apply(new DetailsRead(id, req, verify, Time.GetUtcNow()));

    public void Fail(string id, string message) => Hub.Apply(new DetailsFailed(id, message, Time.GetUtcNow()));

    public static ReqView Req(
        string goal = "The goal",
        IReadOnlyList<DecisionView>? decisions = null,
        IReadOnlyList<CaseView>? cases = null,
        IReadOnlyList<OpenView>? open = null,
        IReadOnlyList<StepView>? steps = null,
        string? next = null) =>
        new(
            @"C:\work\req.md",
            new Dictionary<string, string>(),
            goal,
            decisions ?? [],
            cases ?? [],
            open ?? [],
            new ProgressView(steps ?? [], next, 0, steps?.Count ?? 0));

    public static DecisionView Decision(string name, string decision = "D", string? why = "R", string? by = "developer") =>
        new(name, decision, why, by, null, null, new Dictionary<string, string>());

    public static OpenView Open(
        string name,
        string question = "Q?",
        IReadOnlyList<string>? options = null,
        string? recommend = null,
        string? why = null,
        string? after = null) =>
        new(name, question, options ?? ["x", "y"], recommend, why, null, after, null, new Dictionary<string, string>());

    public static CaseView Case(
        string id,
        string level = "auto",
        string? given = "Given",
        IReadOnlyList<string>? steps = null,
        string? evidence = "SomeTests") =>
        new(id, level, "no", given, steps ?? ["do -> see"], evidence, new Dictionary<string, string>());

    public static StepView Step(string id, string status, string? note = null) =>
        new(id, id.Count(c => c == '.'), status, "Step " + id, note);

    /// <summary>A verify list at <see cref="Head"/>; each case is (id, level, latest result or null).</summary>
    public static VerifyList Verify(params CaseVerification[] cases) =>
        new(Head, cases, new VerifySummary(cases.Length, 0, 0, 0, 0, 0));

    public static CaseVerification NoResult(string id, string level = "auto") => new(id, level, null, false, false, "no result");

    /// <summary>A result recorded at HEAD (atHead true) or, with <paramref name="commit"/>, at another commit.</summary>
    public static CaseVerification Result(
        string id,
        string result,
        string level = "auto",
        string by = "verifier",
        DateTimeOffset? at = null,
        string? note = null,
        string? commit = null)
    {
        var atHead = commit is null;
        var latest = new LatestResult(result, commit ?? Head, by, ".sforge/evidence/" + id, note, at ?? Now.AddMinutes(-10));
        var ok = atHead && result is "PASS" or "PASS+NOTES";
        return new CaseVerification(id, level, latest, atHead, ok, ok ? null : "problem");
    }
}
