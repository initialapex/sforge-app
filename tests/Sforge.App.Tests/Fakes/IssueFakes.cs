using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Issues;
using Sforge.App.Core.Localization;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Fakes;

/// <summary>
/// Answers the Issues page's reads as a test sets them; a held read (<see cref="HeldList"/>, <see cref="HeldShows"/>,
/// <see cref="HeldCreate"/>) waits until the test completes it.
/// </summary>
public sealed class FakeIssueSource : IIssueSource
{
    public List<(string Repository, string ExePath)> Used { get; } = [];

    /// <summary>The <c>assignedToMe</c> of every list read, in order.</summary>
    public List<bool> Lists { get; } = [];

    public List<int> Shows { get; } = [];

    public List<(string Title, string? Body)> Creates { get; } = [];

    public CliResult<IssueList> ListResult { get; set; } = CliResult<IssueList>.Ok(new IssueList("github", []), string.Empty);

    public TaskCompletionSource<CliResult<IssueList>>? HeldList { get; set; }

    public Dictionary<int, CliResult<IssueDetail>> ShowResults { get; } = [];

    public Dictionary<int, TaskCompletionSource<CliResult<IssueDetail>>> HeldShows { get; } = [];

    public CliResult<CreatedIssue> CreateResult { get; set; } =
        CliResult<CreatedIssue>.Ok(new CreatedIssue(59, "https://github.com/initialapex/sforge-app/issues/59"), string.Empty);

    public TaskCompletionSource<CliResult<CreatedIssue>>? HeldCreate { get; set; }

    public void Use(string repository, string exePath) => Used.Add((repository, exePath));

    public Task<CliResult<IssueList>> ListAsync(bool assignedToMe, CancellationToken cancellationToken = default)
    {
        Lists.Add(assignedToMe);
        return HeldList?.Task ?? Task.FromResult(ListResult);
    }

    public Task<CliResult<IssueDetail>> ShowAsync(int number, CancellationToken cancellationToken = default)
    {
        Shows.Add(number);
        if (HeldShows.TryGetValue(number, out var held))
        {
            return held.Task;
        }

        return Task.FromResult(ShowResults.TryGetValue(number, out var result) ? result : CliResult<IssueDetail>.Failed($"Issue {number} does not exist."));
    }

    public Task<CliResult<CreatedIssue>> CreateAsync(string title, string? body, CancellationToken cancellationToken = default)
    {
        Creates.Add((title, body));
        return HeldCreate?.Task ?? Task.FromResult(CreateResult);
    }
}

/// <summary>Records the tasks the Issues page starts from issues; <see cref="NextIds"/> are their ids, <see cref="Result"/> false makes every start fail.</summary>
public sealed class FakeIssueConversations : IConversations
{
    public List<(int Number, string Title)> StartedIssues { get; } = [];

    public List<string> StartedTasks { get; } = [];

    public Queue<Guid> NextIds { get; } = new();

    public bool Result { get; set; } = true;

    public PermissionMode DefaultPermissionMode { get; private set; } = PermissionMode.Auto;

    public Task<Guid?> StartIssueTaskAsync(int number, string title, CancellationToken cancellationToken = default)
    {
        StartedIssues.Add((number, title));
        return Task.FromResult(NextId());
    }

    public Task<Guid?> StartNewTaskAsync(string request, CancellationToken cancellationToken = default)
    {
        StartedTasks.Add(request);
        return Task.FromResult(NextId());
    }

    public Task<Guid?> StartChatAsync(string text, CancellationToken cancellationToken = default) => Task.FromResult(NextId());

    public void Use(string sforgeExe)
    {
    }

    public Task<bool> SendAsync(string workspaceId, string text, CancellationToken cancellationToken = default) => Task.FromResult(Result);

    public Task StopTurnAsync(string workspaceId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task StopAllTurnsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<bool> SendToSessionAsync(Guid sessionId, string text, CancellationToken cancellationToken = default) => Task.FromResult(Result);

    public Task StopSessionTurnAsync(Guid sessionId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task DeleteChatAsync(Guid sessionId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public void SaveDefaultPermissionMode(PermissionMode mode) => DefaultPermissionMode = mode;

    public PermissionMode? PermissionModeOf(Guid sessionId) => null;

    public Task SetPermissionModeAsync(Guid sessionId, PermissionMode mode, CancellationToken cancellationToken = default) => Task.CompletedTask;

    private Guid? NextId() => Result ? (NextIds.Count > 0 ? NextIds.Dequeue() : Guid.NewGuid()) : null;
}

/// <summary>
/// The Issues page over a hub of repository <see cref="Repo"/>, a fixed clock, an in-memory issues.json and the fakes
/// it uses, with the hub inputs an issue task's chat goes through.
/// </summary>
public sealed class IssuesHarness
{
    public const string Repo = @"C:\work\repo";
    public const string DataDir = @"C:\data";
    public static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.FromHours(8));

    public FakeTimeProvider Time { get; } = new(Now);

    public ForgeHub Hub { get; } = new(null);

    public FakeIssueSource Source { get; } = new();

    public FakeFileSystem Files { get; } = new();

    public FakeWorkspaceOpener Opener { get; } = new();

    public FakeSessionChatPanel Panel { get; } = new();

    public FakeLinkOpener Links { get; } = new();

    public FakeIssueConversations Conversations { get; } = new();

    public FakeAgentSessions Sessions { get; } = new();

    public FakeClaudeAvailability Claude { get; } = new(isAvailable: true);

    public FakeNotifications Notifications { get; } = new();

    public IssuesViewModel Create(AppLocale locale = AppLocale.TraditionalChinese)
    {
        OpenRepository();
        var page = new IssuesViewModel(Hub, Source, new IssueSettings(DataDir, Files), new Localizer(locale), Time, Links, Conversations, Sessions, Claude, Notifications);
        page.OpenRequested += (_, target) => new OpenTargets(Opener, Panel).Show(target);
        return page;
    }

    /// <summary>An open issue as <c>sforge issue list</c> gives it, updated <paramref name="minutesAgo"/> minutes before <see cref="Now"/>.</summary>
    public static IssueSummary Issue(int number, string title, string[]? labels = null, string[]? assignees = null, string? workshop = null, int minutesAgo = 12) =>
        new(number, title, $"https://github.com/initialapex/sforge-app/issues/{number}", labels ?? [], assignees ?? [], null, "scottchang", Now.AddMinutes(-minutesAgo), workshop);

    /// <summary>The body of <paramref name="issue"/> as <c>sforge issue show</c> gives it.</summary>
    public static IssueDetail Detail(IssueSummary issue, string body) =>
        new(issue.Number, issue.Title, issue.Url, issue.Labels, issue.Assignees, issue.Milestone, issue.Author, issue.UpdatedAt, issue.Workshop, body, "open", Now.AddDays(-3));

    /// <summary>The next list reads answer these issues.</summary>
    public void Returns(params IssueSummary[] issues) => Source.ListResult = CliResult<IssueList>.Ok(new IssueList("github", issues), string.Empty);

    public void OpenRepository()
    {
        if (Hub.State.RepositoryPath is null)
        {
            Hub.Apply(new RepositoryOpened(Repo, Time.GetUtcNow()));
        }
    }

    /// <summary>Lists the workspaces.</summary>
    public void List(params WorkspaceInfo[] workspaces)
    {
        OpenRepository();
        Hub.Apply(new WorkspacesListed(workspaces, Time.GetUtcNow()));
    }

    public static WorkspaceInfo Ws(string id) =>
        new(id, "Title " + id, "fix", "spec", "fix/" + id, Repo + @"\.claude\worktrees\" + id, AgentActivity.Idle, null);

    /// <summary>An issue task's chat as the conversations start it: opened in the repository's root, its first message sent.</summary>
    public void OpenIssueTask(Guid id, int number, string title)
    {
        OpenRepository();
        var at = Time.GetUtcNow();
        Hub.Apply(new AgentSessionOpened(id, null, "chat-" + id.ToString("N")[..4], at) { IsChat = true, IsNewTask = true, WorkingDirectory = Repo });
        Hub.Apply(new MessageSent(id, NewTaskPrompt.ComposeForIssue(number, title), at));
    }

    /// <summary>The issue task's claude did not start: the end with the error.</summary>
    public void FailIssueTask(Guid id, string error) =>
        Hub.Apply(new AgentSessionEnded(id, false, -1, error, Time.GetUtcNow()));

    /// <summary>The agent answered and its first turn ended without a workspace.</summary>
    public void EndTurn(Guid id)
    {
        var at = Time.GetUtcNow();
        Hub.Apply(new ChatEventReceived(new AssistantText(id, "Which file do you mean?"), at));
        Hub.Apply(new ChatEventReceived(new TurnCompleted(id, "success", false, "ok", 0.1m, 0.1m), at));
    }

    /// <summary>The chat's agent entered the worktree of <paramref name="workspace"/> (link-on-enter).</summary>
    public void EnterWorktree(Guid id, WorkspaceInfo workspace) =>
        Hub.Apply(new ChatEventReceived(new WorktreeEntered(id, workspace.Path), Time.GetUtcNow()));

    /// <summary>移除 of the pending row on the workspaces page.</summary>
    public void RemovePending(Guid id) => Hub.Apply(new PendingTaskRemoved(id, Time.GetUtcNow()));
}
