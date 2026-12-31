using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Theming;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.Fakes;

/// <summary>A feed that reads nothing: the test hands the hub what a repository holds.</summary>
public sealed class SilentFeed : IRepositoryFeed
{
    public int Refreshes { get; private set; }

    public bool Disposed { get; private set; }

    public Task OpenAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        Refreshes++;
        return Task.CompletedTask;
    }

    public void Dispose() => Disposed = true;
}

public sealed class NoReferenceCopies : IReferenceCopies
{
    public Task<ReferenceCopy?> PrepareAsync(string source, CancellationToken cancellationToken = default) => Task.FromResult<ReferenceCopy?>(null);

    public void Prune(IEnumerable<string> sources)
    {
    }
}

public sealed class FakeOpenTargets : IOpenTargets
{
    public List<OpenTarget> Shown { get; } = [];

    public void Show(OpenTarget target) => Shown.Add(target);
}

/// <summary>
/// The window over a group of three repositories <see cref="A"/>, <see cref="B"/> and <see cref="C"/>, with the real hub,
/// group and workspaces page, and fakes for everything outside.
/// </summary>
public sealed class GroupHarness : IDisposable
{
    public const string Data = @"C:\data";
    public const string A = @"C:\work\a";
    public const string B = @"C:\work\b";
    public const string C = @"C:\work\c";
    public static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.FromHours(8));

    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());

    public GroupHarness()
    {
        foreach (var folder in (string[])[A, B, C])
        {
            Files.Directories.Add(folder);
            Files.Directories.Add(folder + @"\.git");
            Files.Files[folder + @"\.sforge.json"] = "{}";
        }

        Store = new GroupStore(Data, Files);
        Store.Save(Group);
        Open = new OpenGroup(Hub, r => Feeds[r] = new SilentFeed(), new NoReferenceCopies(), Time);
        Status = new GroupStatus(Hub, Open, Files, Localizer);
        List = new WorkspacesViewModel(Hub, new FakeWorkspaceSource(), Localizer, Time, null, null, null, Open, files: Files);
        Sforge.Then(Doctor.AllOk(A));
        Shell = new MainViewModel(Navigation, Localizer, Hub);
    }

    public static RepositoryGroup Group { get; } = new("g1", "sforge", [A, B, C]);

    public ForgeHub Hub { get; } = new(null);

    public FakeTimeProvider Time { get; } = new(Now);

    public FakeFileSystem Files { get; } = new();

    public FakeSforgeService Sforge { get; } = new();

    public FakeNavigationService Navigation { get; } = new();

    public FakeWorkspaceCloser Closer { get; } = new();

    public FakeOpenTargets Targets { get; } = new();

    public FakeLinkOpener Links { get; } = new();

    public FakeRelauncher Relauncher { get; } = new();

    public Dictionary<string, SilentFeed> Feeds { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Localizer Localizer { get; } = new(AppLocale.TraditionalChinese);

    public GroupStore Store { get; }

    public OpenGroup Open { get; }

    public GroupStatus Status { get; }

    public WorkspacesViewModel List { get; }

    public MainViewModel Shell { get; }

    public AppWindowViewModel Window(string? group = null, string? repo = null)
    {
        var recent = new RecentFolders(Data, Files);
        return new AppWindowViewModel(
            Shell,
            () => new StartViewModel(recent, Sforge, new FakeFolderPicker(), Files, Localizer, @"C:\Users\dev", Store),
            folder => new EnvironmentCheckViewModel(folder, Sforge, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), Localizer),
            recent,
            new HubWorkspaceSource(Hub),
            new AppOptions(Data, AppLocale.TraditionalChinese, repo) { Group = group },
            Localizer,
            createRepoMenu: folder => new RepoMenuViewModel(folder, new FakeClipboard(), new FakeFolderOpener(), new FakeTerminalLauncher(), new FakeNotifications(), Localizer),
            closer: Closer,
            hub: Hub,
            relauncher: Relauncher,
            groups: new GroupServices(
                Store,
                Open,
                g => new GroupEditorViewModel(g, Store, recent, new FakeFolderPicker(), Files, Localizer),
                Status,
                Targets,
                List));
    }

    public static WorkspaceInfo Ws(string repository, string id, string phase = "implement", AgentActivity activity = AgentActivity.Idle, DateTimeOffset? at = null) =>
        new(id, "Title " + id, "feat", phase, "feat/" + id, repository + @"\.claude\worktrees\" + id, activity, at);

    public static WorkspaceDetail Asks(string id, int questions) => new(
        id,
        new ReqView(
            "req.md",
            new Dictionary<string, string> { ["base"] = "develop" },
            "goal",
            [],
            [],
            [.. Enumerable.Range(1, questions).Select(i => new OpenView("q" + i, "Question?", ["yes", "no"], null, null, null, null, null, new Dictionary<string, string>()))],
            new ProgressView([], null, 0, 0)),
        null,
        Now,
        null);

    /// <summary>What the feed of a repository that is not the current one reads.</summary>
    public void Read(string repository, IReadOnlyList<WorkspaceInfo> workspaces, IReadOnlyList<WorkspaceDetail>? details = null, string? error = null, IReadOnlyList<string>? merged = null) =>
        Hub.Apply(new RepositoryRead(
            repository, workspaces, error is null, error is null ? Now : null, error, (details ?? []).ToDictionary(d => d.WorkspaceId), merged ?? [], Now));

    public void Dispose()
    {
        Open.Dispose();
        _theme.Dispose();
    }

    // The real source says which repository is open; the test lists its workspaces.
    private sealed class HubWorkspaceSource(ForgeHub hub) : IWorkspaceSource
    {
        public Task OpenAsync(string repository, string exePath, CancellationToken cancellationToken = default)
        {
            hub.Apply(new RepositoryOpened(repository, Now));
            return Task.CompletedTask;
        }

        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
