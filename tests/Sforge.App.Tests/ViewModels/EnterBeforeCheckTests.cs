using Sforge.App.Core;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Services;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// A row opens its repository before the environment check of it has ended (repo-check decision): the check takes seconds,
/// and it feeds only the environment button.
/// </summary>
public sealed class EnterBeforeCheckTests : IDisposable
{
    private const string A = GroupHarness.A;
    private const string B = GroupHarness.B;
    private const string Exe = @"C:\b\sforge.exe";

    private readonly GroupHarness _h = new();
    private readonly HeldChecks _checks = new();
    private readonly ClaudeAvailability _claude = new();
    private readonly List<(string Repository, string Exe)> _listed = [];

    public void Dispose() => _h.Dispose();

    // The group is open at A, whose check is done; the one of B runs until the test ends it.
    private async Task<AppWindowViewModel> OpenedAsync()
    {
        var recent = new RecentFolders(GroupHarness.Data, _h.Files);
        var window = new AppWindowViewModel(
            _h.Shell,
            () => new StartViewModel(recent, _checks, new FakeFolderPicker(), _h.Files, _h.Localizer, @"C:\Users\dev", _h.Store),
            folder => new EnvironmentCheckViewModel(folder, _checks, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), _h.Localizer),
            recent,
            new ListingSource(_h.Hub, _listed),
            new AppOptions(GroupHarness.Data, AppLocale.TraditionalChinese),
            _h.Localizer,
            closer: _h.Closer,
            hub: _h.Hub,
            claude: _claude,
            issues: _h.IssueSource,
            groups: new GroupServices(
                _h.Store,
                _h.Open,
                g => new GroupEditorViewModel(g, _h.Store, recent, new FakeFolderPicker(), _h.Files, _h.Localizer),
                _h.Status,
                _h.Targets,
                _h.List));
        await window.OpenGroupAsync(GroupHarness.Group);
        _h.Read(B, [GroupHarness.Ws(B, "b1")]);
        return window;
    }

    private void OpenRow() => _h.List.OpenCommand.Execute(Assert.Single(_h.List.Rows(), r => r.Id == "b1"));

    private static Task Until(Func<bool> condition) => Eventually.Until(condition);

    [Fact]
    public async Task ARow_ShowsItsWorkspaceAtOnce_AndTheTitleBarSaysLaterWhatTheCheckFound()
    {
        var window = await OpenedAsync();
        _checks.Known[B] = Exe;

        OpenRow();

        Assert.Equal((B, true), (window.RepositoryPath, window.IsShellVisible));
        Assert.Equal("b1", Assert.IsType<WorkspaceTarget>(Assert.Single(_h.Targets.Shown)).WorkspaceId);
        Assert.Equal(("檢查中…", false), (window.EnvironmentText, window.EnvironmentNeedsAttention));
        Assert.True(_claude.IsAvailable);

        // The list of B came from this exe: it is known before the check has ended.
        Assert.Equal((B, Exe), _listed[^1]);
        Assert.Equal((B, Exe), _h.Closer.Used[^1]);

        _checks.End(B, Doctor.Outcome(Doctor.Fresh(B, "setup")) with { ExePath = Exe });

        await Until(() => window.EnvironmentText == "環境：3 項要修");
        Assert.True(window.EnvironmentNeedsAttention);
        Assert.Equal((B, true), (window.RepositoryPath, window.IsShellVisible));
        Assert.Single(_h.Targets.Shown);
        Assert.Single(_listed, l => l.Repository == B);
    }

    [Fact]
    public async Task TheExeThatTheCheckRan_TakesThePlaceOfTheKnownOne()
    {
        await OpenedAsync();
        _checks.Known[B] = Exe;
        OpenRow();

        _checks.End(B, Doctor.Outcome(Doctor.AllOk(B)) with { ExePath = @"C:\new\sforge.exe" });

        await Until(() => _h.Closer.Used[^1] == (B, @"C:\new\sforge.exe"));
        Assert.Equal((B, @"C:\new\sforge.exe"), _listed[^1]);
    }

    // A chat has a row before anything was read of its repository.
    [Fact]
    public async Task WithoutAKnownExe_TheRowOpensToo_AndNothingRunsUntilTheCheckHasFoundIt()
    {
        var window = await OpenedAsync();
        OpenRow();

        Assert.Equal((B, true), (window.RepositoryPath, window.IsShellVisible));
        Assert.Single(_h.Targets.Shown);
        Assert.Equal((B, string.Empty), _listed[^1]);
        Assert.DoesNotContain(_h.Closer.Used, u => u.Repository == B);
        Assert.DoesNotContain(_h.IssueSource.Used, u => u.Repository == B);

        _checks.End(B, Doctor.Outcome(Doctor.AllOk(B)) with { ExePath = Exe });

        await Until(() => _h.IssueSource.Used.Any(u => u.Repository == B));
        Assert.Equal("環境正常", window.EnvironmentText);
        Assert.Equal((B, Exe), _listed[^1]);
        Assert.Equal((B, Exe), _h.Closer.Used[^1]);
    }

    [Fact]
    public async Task ACheckThatFindsNoSforge_SaysSoInTheTitleBar()
    {
        var window = await OpenedAsync();
        OpenRow();

        _checks.End(B, new CheckOutcome(null, CheckProblem.CliNotFound, null, [], string.Empty));

        await Until(() => window.EnvironmentText == "環境：1 項要修");
        Assert.True(window.EnvironmentNeedsAttention);
        Assert.Equal((B, true), (window.RepositoryPath, window.IsShellVisible));
        Assert.DoesNotContain(_h.Closer.Used, u => u.Repository == B);
    }

    [Fact]
    public async Task ACheckThatEndsAfterTheDeveloperLeft_ChangesNothing()
    {
        var window = await OpenedAsync();
        _checks.Known[B] = Exe;
        OpenRow();
        await window.SwitchRepositoryAsync(A);

        _checks.End(B, Doctor.Outcome(Doctor.Fresh(B, "setup")) with { ExePath = @"C:\new\sforge.exe" });
        await Task.Delay(50);

        Assert.Equal((A, "環境正常"), (window.RepositoryPath, window.EnvironmentText));
        Assert.Equal(A, _listed[^1].Repository);

        // The developer entered B before: no check page stands in the way there.
        await window.SwitchRepositoryAsync(B);
        Assert.Equal((B, true, "環境：3 項要修"), (window.RepositoryPath, window.IsShellVisible, window.EnvironmentText));
        Assert.Equal((B, @"C:\new\sforge.exe"), _listed[^1]);
    }

    [Fact]
    public async Task ASwitchInTheTitleBar_StillWaitsForTheCheck()
    {
        var window = await OpenedAsync();

        _ = window.SwitchRepositoryAsync(B);

        await Until(() => window.Page is EnvironmentCheckViewModel { Folder: B, IsChecking: true });
        Assert.Equal(A, window.RepositoryPath);
        _checks.End(B, Doctor.Outcome(Doctor.AllOk(B)));
        await Until(() => window.RepositoryPath == B && window.IsShellVisible);
    }

    // The check of A answers at once, that of any other repository when the test says so.
    private sealed class HeldChecks : ISforgeService
    {
        private readonly Dictionary<string, TaskCompletionSource<CheckOutcome>> _held = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> Known { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<CheckOutcome> CheckAsync(string folder, CancellationToken cancellationToken = default) =>
            folder == A ? Task.FromResult(Doctor.Outcome(Doctor.AllOk(A))) : Held(folder).Task;

        public string? KnownExe(string folder) => Known.GetValueOrDefault(folder);

        public void End(string folder, CheckOutcome outcome) => Held(folder).SetResult(outcome);

        public Task<FolderBadge> DescribeAsync(string folder, CancellationToken cancellationToken = default) => Task.FromResult(new FolderBadge(false, null));

        private TaskCompletionSource<CheckOutcome> Held(string folder) =>
            _held.TryGetValue(folder, out var held) ? held : _held[folder] = new TaskCompletionSource<CheckOutcome>();
    }

    private sealed class ListingSource(ForgeHub hub, List<(string Repository, string Exe)> listed) : IWorkspaceSource
    {
        public Task OpenAsync(string repository, string exePath, CancellationToken cancellationToken = default)
        {
            listed.Add((repository, exePath));
            hub.Apply(new RepositoryOpened(repository, GroupHarness.Now));
            return Task.CompletedTask;
        }

        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
