using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Theming;
using Sforge.App.Services;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.ViewModels.MergeAnswererTests;

namespace Sforge.App.Tests.Fakes;

/// <summary>Records in which repository a workspace was closed; <see cref="Error"/> is the answer (null = closed).</summary>
public sealed class RecordingCloser : IWorkspaceCloser
{
    public List<(string? Repository, string WorkspaceId)> Closed { get; } = [];

    public string? Error { get; set; }

    /// <summary>What a close that succeeded does to the list, as the real one refreshes it.</summary>
    public Action<string?, string>? OnClosed { get; set; }

    /// <summary>The worktrees whose uncommitted files were read, in order.</summary>
    public List<string> Reads { get; } = [];

    /// <summary>What a read answers from now on.</summary>
    public UncommittedFiles Uncommitted { get; set; } = new([], null);

    /// <summary>Holds the reads until it completes.</summary>
    public TaskCompletionSource? ReadGate { get; set; }

    public async Task<UncommittedFiles> ReadUncommittedAsync(string worktree, CancellationToken cancellationToken = default)
    {
        Reads.Add(worktree);
        if (ReadGate is { } gate)
        {
            await gate.Task;
        }

        return Uncommitted;
    }

    public void Use(string repository, string exePath)
    {
    }

    public Task<string?> CloseAsync(string workspaceId, CancellationToken cancellationToken = default) => CloseAsync(null, workspaceId, cancellationToken);

    public Task<string?> CloseAsync(string? repository, string workspaceId, CancellationToken cancellationToken = default)
    {
        Closed.Add((repository, workspaceId));
        if (Error is null)
        {
            OnClosed?.Invoke(repository, workspaceId);
        }

        return Task.FromResult(Error);
    }
}

/// <summary>Records the restarted sessions; with <see cref="RestartError"/> a restart fails with it.</summary>
public sealed class RecordingAgents : IAgentSessions
{
    public List<Guid> Restarts { get; } = [];

    public string? RestartError { get; set; }

    public Task StartAsync(string workspaceId, ClaudeSessionSpec spec, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task RestartAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        Restarts.Add(sessionId);
        return RestartError is { } error ? Task.FromException(new InvalidOperationException(error)) : Task.CompletedTask;
    }

    public List<(string RequestId, PermissionAnswer Answer)> Answers { get; } = [];

    /// <summary>Hears each answer that arrived.</summary>
    public Action<string, PermissionAnswer>? OnAnswer { get; set; }

    /// <summary>When true no answer reaches the agent.</summary>
    public bool RefusesAnswers { get; set; }

    public bool AnswerPermission(string requestId, PermissionAnswer answer)
    {
        if (RefusesAnswers)
        {
            return false;
        }

        Answers.Add((requestId, answer));
        OnAnswer?.Invoke(requestId, answer);
        return true;
    }

    public Task EndWorkspaceSessionAsync(string workspaceId, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

/// <summary>The archive of each repository; one in <see cref="Errors"/> cannot be read. Without a repository it reads the one of the last <see cref="Use"/>.</summary>
public sealed class RepositoryArchives : IArchiveReader
{
    private string _current = string.Empty;

    public Dictionary<string, List<ArchivedTask>> Tasks { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string> Errors { get; } = new(StringComparer.OrdinalIgnoreCase);

    public void Use(string repository, string exePath) => _current = repository;

    public Task<CliResult<IReadOnlyList<ArchivedTask>>> ListAsync(CancellationToken cancellationToken = default) => ListAsync(_current, cancellationToken);

    public Task<CliResult<IReadOnlyList<ArchivedTask>>> ListAsync(string repository, CancellationToken cancellationToken = default) =>
        Task.FromResult(Errors.TryGetValue(repository, out var error)
            ? CliResult<IReadOnlyList<ArchivedTask>>.Failed(error)
            : CliResult<IReadOnlyList<ArchivedTask>>.Ok(Tasks.GetValueOrDefault(repository) ?? [], string.Empty));

    public Task<CliResult<ArchivedTaskDetail>> ShowAsync(string taskId, CancellationToken cancellationToken = default) => ShowAsync(_current, taskId, cancellationToken);

    public Task<CliResult<ArchivedTaskDetail>> ShowAsync(string repository, string taskId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Tasks.GetValueOrDefault(repository)?.Find(t => t.Id == taskId) is { } task
            ? CliResult<ArchivedTaskDetail>.Ok(new ArchivedTaskDetail(task, DetailHarness.Req("Goal of " + repository), null), string.Empty)
            : CliResult<ArchivedTaskDetail>.Failed("Unknown task " + taskId));

    public string? FolderOf(string taskId) => _current + @"\.sforge\archive\" + taskId;
}

/// <summary>What the workspaces page lists, from top to bottom, with or without the sections of a group.</summary>
public static class ListedRows
{
    public static IReadOnlyList<WorkspaceRowViewModel> Rows(this WorkspacesViewModel list) => [.. Groups(list).SelectMany(g => g.Rows)];

    public static IReadOnlyList<PendingRowViewModel> PendingRows(this WorkspacesViewModel list) => [.. Groups(list).SelectMany(g => g.PendingRows)];

    private static IEnumerable<WorkspaceGroupViewModel> Groups(WorkspacesViewModel list) => list.Groups.Concat(list.Repositories.SelectMany(r => r.Groups));
}

/// <summary>One workspace as a repository of the harness holds it.</summary>
public sealed record Shop(string Id, string Phase = "implement")
{
    public AgentActivity Activity { get; init; } = AgentActivity.Idle;

    public DateTimeOffset? At { get; init; }

    public int Questions { get; init; }

    public int ManualCases { get; init; }

    public ReviewStopKind? Stop { get; init; }

    public bool Merged { get; init; }

    /// <summary>One manual check is recorded, and the lead has not heard of it.</summary>
    public bool Undelivered { get; init; }
}

/// <summary>
/// The app as the window shows it, over the real hub, shell, start page, workspaces page, detail page, chats page and
/// targets, with fakes for claude, sforge and the files. The group is <see cref="A"/>, <see cref="B"/>, <see cref="C"/>.
/// </summary>
public sealed class OneListHarness : IDisposable
{
    public const string A = @"C:\work\app";
    public const string B = @"C:\work\tools";
    public const string C = @"C:\work\docs";
    private const string Data = @"C:\data";
    public static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.FromHours(8));

    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());

    /// <param name="files">The files of an earlier run of the app; null for a new computer.</param>
    /// <param name="hasPages">True for the pages of the rows: <see cref="Talks"/> takes the messages, and an answer resolves its prompt.</param>
    public OneListHarness(FakeFileSystem? files = null, bool hasPages = false)
    {
        Files = files ?? new FakeFileSystem();
        foreach (var folder in (string[])[A, B, C])
        {
            Files.Directories.Add(folder);
            Files.Directories.Add(folder + @"\.git");
            Files.Files[folder + @"\.sforge.json"] = "{}";
        }

        Store = new GroupStore(Data, Files);
        Store.Save(Group);
        Open = new OpenGroup(Hub, _ => new SilentFeed(), new NoReferenceCopies(), Time);
        Agents = new AgentSessions(
            Hub,
            spec =>
            {
                var claude = new HeldClaude(spec) { StartError = StartError };
                Claudes.Add(claude);
                return claude;
            },
            new SilentPermissions(),
            Time);
        Desk = new QuestionDesk(Hub, Sessions, Time, run => run());
        IConversations talks = hasPages ? Talks : Agents;
        Checks = new ManualCheckDesk(
            Hub, new FakeWorkspaceDetailSource(), Recorder, Handoffs, new FakeCheckEvidence(), Talks, new RecordingFileOpener(), Folders, Clipboard, Localizer, Time);
        Waits = hasPages ? new WaitDesk(Hub, Sessions, Talks, Desk, Folders, Localizer, Time, Checks, new FakeLinkOpener(), Clipboard) : null;
        if (hasPages)
        {
            Sessions.OnAnswer = (id, answer) => Hub.Apply(new PermissionResolved(id, Time.GetUtcNow()) { Answer = answer });

            // The message starts a turn of the workspace's agent, as the real one does.
            Talks.OnSent = (repository, id, text) =>
            {
                if (Hub.State.In(repository ?? A) is { } state && WorkspaceSessions.Find(state, id) is { } session)
                {
                    Hub.Apply(new MessageSent(session.SessionId, text, Time.GetUtcNow()));
                }
            };
        }

        Status = new GroupStatus(Hub, Open, Files, Localizer);
        var navigation = new ShellNavigation(this);
        var right = new RightSide(navigation);
        Panel = new FakeSessionChatPanel { Right = right, Repository = () => Hub.State.RepositoryPath };
        var issues = new FakeIssueSource();
        Detail = new WorkspaceDetailViewModel(
            Hub, new FakeWorkspaceDetailSource(), navigation, Folders, new FakeTerminalLauncher(), Localizer, Time, Panel, null,
            talks, new FakeNotifications(), null, Archives, null, null, hasPages ? Reviews : null, Sessions, closer: Closer,
            checkDesk: hasPages ? Checks : null, desk: Desk, clipboard: hasPages ? Clipboard : null, waits: Waits, groups: hasPages ? Open : null, right: right);
        Workspaces = new WorkspacesViewModel(
            Hub, new FakeWorkspaceSource(), Localizer, Time, Detail, Panel, Archives,
            Open, new CollapsedRepositories(Data, Files), Files, desk: Desk, waits: Waits, right: right);
        Chats = new ChatsViewModel(Hub, Agents, Sessions, new FakeClaudeTranscripts(), Localizer, Time, _theme, new FakeLinkOpener(), Detail, navigation);
        Home = new HomeViewModel(Hub, Localizer, Agents, new FakeClaudeAvailability(isAvailable: true), Open, Files);
        Shell = new MainViewModel(navigation, Localizer, Hub, Chats, Home);
        var issuesPage = new IssuesViewModel(Hub, issues, null, Localizer, Time, null, null, null, null, null);
        Pages = [Home, Workspaces, Detail, Chats, issuesPage];
        Closer.OnClosed = (repository, id) =>
        {
            var folder = repository ?? Hub.State.RepositoryPath!;
            Put(folder, [.. _shops[folder].Where(s => s.Id != id)]);
        };

        var doctor = new FakeSforgeService();
        doctor.Then(Doctor.AllOk(A));
        var recent = new RecentFolders(Data, Files);
        Window = new AppWindowViewModel(
            Shell,
            () => new StartViewModel(recent, doctor, new FakeFolderPicker(), Files, Localizer, @"C:\Users\dev", Store),
            folder => new EnvironmentCheckViewModel(folder, doctor, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), Localizer),
            recent,
            new OpeningSource(Hub),
            new AppOptions(Data, AppLocale.TraditionalChinese, null),
            Localizer,
            closer: Closer,
            conversations: Agents,
            hub: Hub,
            archive: Archives,
            groups: new GroupServices(
                Store,
                Open,
                g => new GroupEditorViewModel(g, Store, recent, new FakeFolderPicker(), Files, Localizer),
                Status,
                new OpenTargets(Detail, Panel),
                Workspaces,
                issuesPage));
    }

    private readonly Dictionary<string, Shop[]> _shops = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>True while the window shows the list with a workspace's content beside it.</summary>
    public bool IsContentShown => ReferenceEquals(Shell.CurrentViewModel, Workspaces) && Workspaces.ShowsContent;

    public static RepositoryGroup Group { get; } = new("g1", "sforge", [A, B, C]);

    public ForgeHub Hub { get; } = new(null);

    public FakeTimeProvider Time { get; } = new(Now);

    public FakeFileSystem Files { get; }

    public GroupStore Store { get; }

    public OpenGroup Open { get; }

    public Localizer Localizer { get; } = new(AppLocale.TraditionalChinese);

    public RecordingCloser Closer { get; } = new();

    /// <summary>The folders that the pages open in File Explorer.</summary>
    public RecordingFolderOpener Folders { get; } = new();

    /// <summary>Restarts for the pages; it starts no claude.</summary>
    public RecordingAgents Sessions { get; } = new();

    /// <summary>Answers the questions of every page.</summary>
    public QuestionDesk Desk { get; }

    /// <summary>What the detail page sends to the agents.</summary>
    public FakeConversations Talks { get; } = new();

    public FakeCheckRecorder Recorder { get; } = new();

    public FakeCheckHandoffStore Handoffs { get; } = new();

    public FakeReviewStore Reviews { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public ManualCheckDesk Checks { get; }

    /// <summary>What waits, for the rows and the detail page; null unless the pages of the rows show.</summary>
    public WaitDesk? Waits { get; }

    /// <summary>The app's real conversations over <see cref="Claudes"/>.</summary>
    public AgentSessions Agents { get; }

    public List<HeldClaude> Claudes { get; } = [];

    /// <summary>When set, a claude that starts from now on fails with it.</summary>
    public Exception? StartError { get; set; }

    public RepositoryArchives Archives { get; } = new();

    public FakeSessionChatPanel Panel { get; }

    public GroupStatus Status { get; }

    public HomeViewModel Home { get; }

    public WorkspacesViewModel Workspaces { get; }

    public WorkspaceDetailViewModel Detail { get; }

    public ChatsViewModel Chats { get; }

    public MainViewModel Shell { get; }

    public AppWindowViewModel Window { get; }

    private object[] Pages { get; }

    /// <summary>The window with the group open at <see cref="A"/>; nothing is read yet.</summary>
    public Task OpenGroupAsync() => Window.OpenGroupAsync(Group);

    /// <summary>The window with <see cref="A"/> open on its own; nothing is read yet.</summary>
    public Task OpenSingleAsync() => Window.OpenFolderAsync(A);

    public NavigationItem Rail(string automationId) => Shell.NavigationItems.Single(i => i.AutomationId == automationId);

    /// <summary>The repository was read: it holds these workspaces, each with its details.</summary>
    public void Put(string repository, params Shop[] shops)
    {
        _shops[repository] = shops;
        WorkspaceInfo[] list = [.. shops.Select(s => GroupHarness.Ws(repository, s.Id, s.Phase, s.Activity, s.At))];
        WorkspaceDetail[] details = [.. shops.Select(DetailOf)];
        string[] merged = [.. shops.Where(s => s.Merged).Select(s => s.Id)];
        if (RepositoryPaths.Same(repository, Hub.State.RepositoryPath))
        {
            Hub.Apply(new WorkspacesListed(list, Now));
            foreach (var detail in details)
            {
                Hub.Apply(new DetailsRead(detail.WorkspaceId, detail.Req, detail.Verify, Now) { Stops = detail.Stops, StopAnswers = [], Handoff = detail.Handoff });
            }

            Hub.Apply(new MergesChecked(merged, Now));
        }
        else
        {
            Hub.Apply(new RepositoryRead(repository, list, true, Now, null, details.ToDictionary(d => d.WorkspaceId), merged, Now));
        }
    }

    /// <summary>The repository could not be read, and never was.</summary>
    public void Break(string repository, string error) =>
        Hub.Apply(new RepositoryRead(repository, [], false, null, error, new Dictionary<string, WorkspaceDetail>(), [], Now));

    /// <summary>The app's agent of a workspace runs.</summary>
    public Guid Agent(string repository, string workspace)
    {
        var session = Guid.NewGuid();
        Hub.Apply(new AgentSessionOpened(session, workspace, workspace + "-lead", Now) { Repository = repository });
        return session;
    }

    /// <summary>A chat that has no workspace, with its first message; <paramref name="newTask"/> when the new-task box started it.</summary>
    public Guid Chat(string repository, string text, bool newTask = false)
    {
        var session = Guid.NewGuid();
        Hub.Apply(new AgentSessionOpened(session, null, "chat", Now) { Repository = repository, IsChat = true, IsNewTask = newTask, WorkingDirectory = repository });
        Hub.Apply(new MessageSent(session, newTask ? NewTaskPrompt.Compose(text) : text, Now));
        return session;
    }

    /// <summary>The agent answered and its turn ended.</summary>
    public void EndTurn(Guid session)
    {
        Hub.Apply(new ChatEventReceived(new AssistantText(session, "ok"), Now));
        Hub.Apply(new ChatEventReceived(new TurnCompleted(session, "success", false, "ok", 0.1m, 0.1m), Now));
    }

    public void AskPermission(Guid session, string command = "dotnet test") =>
        Hub.Apply(new PermissionRequested(InboxHub.Ask(session, "p-" + session, command, PermissionRisk.Normal), Now));

    public void AskQuestion(Guid session) =>
        Hub.Apply(new PermissionRequested(Card(session, "q-" + session, "名稱", "要叫什麼？", "a", "b"), Now));

    public void Fail(Guid session) => Hub.Apply(new AgentSessionEnded(session, false, 1, "boom", Now));

    public void Dispose()
    {
        Open.Dispose();
        _theme.Dispose();
    }

    private static WorkspaceDetail DetailOf(Shop shop) => WithCases(GroupHarness.Asks(shop.Id, shop.Questions), shop.Undelivered ? 1 : shop.ManualCases) with
    {
        Handoff = shop.Undelivered ? new CheckHandoff("head", Now) : CheckHandoff.None,
        Verify = InboxHub.Verify(shop.Undelivered
            ? [InboxHub.Manual("m1", ok: true)]
            : [.. Enumerable.Range(1, shop.ManualCases).Select(i => InboxHub.Manual("m" + i, ok: false))]),
        Stops = shop.Stop switch
        {
            null => [],
            ReviewStopKind.Mockup => [new ReviewStop("s1", ReviewStopKind.Mockup, 1, "mockup-v1.html", null, Now)],
            { } kind => [new ReviewStop("s1", kind, null, null, 1, Now)],
        },
    };

    private static WorkspaceDetail WithCases(WorkspaceDetail detail, int manual) => detail with
    {
        Req = detail.Req! with { Acceptance = [.. Enumerable.Range(1, manual).Select(i => DetailHarness.Case("m" + i, "manual"))] },
    };

    // The real one creates the page of the type; here each page exists once, and one the harness does not have shows nothing.
    private sealed class ShellNavigation(OneListHarness harness) : INavigationService
    {
        public void NavigateTo<TViewModel>()
            where TViewModel : class => harness.Shell.CurrentViewModel = harness.Pages.OfType<TViewModel>().FirstOrDefault();
    }

    // The real source says which repository is open; the test says what it holds.
    private sealed class OpeningSource(ForgeHub hub) : IWorkspaceSource
    {
        public Task OpenAsync(string repository, string exePath, CancellationToken cancellationToken = default)
        {
            hub.Apply(new RepositoryOpened(repository, Now));
            return Task.CompletedTask;
        }

        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class SilentPermissions : IPermissionEvents
    {
        public event EventHandler<PermissionAsked>? PermissionAsked
        {
            add { }
            remove { }
        }

        public event EventHandler<PermissionWithdrawn>? PermissionWithdrawn
        {
            add { }
            remove { }
        }

        public bool Answer(string requestId, PermissionAnswer answer) => true;
    }
}
