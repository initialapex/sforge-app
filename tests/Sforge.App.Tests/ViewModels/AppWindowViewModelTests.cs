using Sforge.App.Core;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

public sealed class AppWindowViewModelTests : IDisposable
{
    private const string Data = @"C:\data";
    private const string Root = @"C:\work\device-app";
    private const string Setup = "& \"C:\\p\\tools\\sforge.exe\" setup --repo \"C:\\work\\device-app\"";

    private readonly FakeNavigationService _navigation = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly FakeSforgeService _sforge = new();
    private readonly FakeFileSystem _files = new();
    private readonly Localizer _localizer = new(AppLocale.TraditionalChinese);
    private readonly FakeWorkspaceSource _workspaces = new();

    public AppWindowViewModelTests() => _files.Directories.Add(Root);

    public void Dispose() => _theme.Dispose();

    private AppWindowViewModel Create(string? repo = null)
    {
        var shell = new MainViewModel(_navigation, _localizer, new ChatPanelViewModel(_theme, _localizer));
        var recent = new RecentFolders(Data, _files);
        return new AppWindowViewModel(
            shell,
            () => new StartViewModel(recent, _sforge, new FakeFolderPicker(), _files, _localizer, @"C:\Users\dev"),
            folder => new EnvironmentCheckViewModel(folder, _sforge, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), _localizer),
            recent,
            _workspaces,
            new AppOptions(Data, AppLocale.TraditionalChinese, repo, null),
            _localizer);
    }

    private static DoctorReport NeedOnly() => Doctor.Report(
    [
        .. Doctor.MachineOk(),
        Doctor.Item("git-repo", DoctorStatus.Ok),
        Doctor.Item("git-hooks", DoctorStatus.Need, fix: Doctor.AppFix("setup", Setup)),
        Doctor.Item("repo-cli", DoctorStatus.Need, fix: Doctor.AppFix("setup", Setup)),
    ]);

    [Fact]
    [Trait("AC", "envcheck.enter-rule")]
    public async Task Open_AllOk_EntersTheAppWithoutTheCheck()
    {
        _sforge.Then(Doctor.AllOk(Root));
        var window = Create();

        await window.OpenFolderAsync(Root);

        Assert.Null(window.Page);
        Assert.True(window.IsShellVisible);
        Assert.Equal("device-app", window.RepositoryName);
        Assert.Equal(Root, window.RepositoryPath);
        Assert.Equal("環境正常", window.EnvironmentText);
        Assert.False(window.EnvironmentNeedsAttention);
        Assert.Equal([typeof(WorkspacesViewModel)], _navigation.Requested);
        Assert.Equal([Root], new RecentFolders(Data, _files).Load());
    }

    [Fact]
    [Trait("AC", "envcheck.enter-rule")]
    public async Task Open_RedItem_StaysOnTheCheck()
    {
        _sforge.Then(Doctor.Fresh(Root, Setup));
        var window = Create();

        await window.OpenFolderAsync(Root);

        var check = Assert.IsType<EnvironmentCheckViewModel>(window.Page);
        Assert.False(check.CanEnter);
        Assert.False(window.IsShellVisible);
    }

    [Fact]
    [Trait("AC", "envcheck.enter-rule")]
    public async Task Open_OrangeItems_ShowTheCheck_EnterShowsTheCountInTheTopBar()
    {
        _sforge.Then(NeedOnly());
        var window = Create();

        await window.OpenFolderAsync(Root);
        var check = Assert.IsType<EnvironmentCheckViewModel>(window.Page);
        check.EnterCommand.Execute(null);

        Assert.Null(window.Page);
        Assert.Equal("環境：2 項要修", window.EnvironmentText);
        Assert.True(window.EnvironmentNeedsAttention);
        Assert.Equal([Root], new RecentFolders(Data, _files).Load());
    }

    [Fact]
    [Trait("AC", "envcheck.enter-rule")]
    public async Task EnvironmentButton_ShowsTheLastCheck_EnterReturnsToTheApp()
    {
        _sforge.Then(Doctor.AllOk(Root));
        var window = Create();
        await window.OpenFolderAsync(Root);

        window.ShowEnvironmentCommand.Execute(null);

        var check = Assert.IsType<EnvironmentCheckViewModel>(window.Page);
        Assert.True(check.AllOk);
        Assert.Equal(8, check.MachineRows.Count + check.RepoRows.Count);
        Assert.Single(_sforge.Checked);

        check.EnterCommand.Execute(null);

        Assert.Null(window.Page);
        Assert.Equal([typeof(WorkspacesViewModel)], _navigation.Requested);
    }

    [Fact]
    [Trait("AC", "envcheck.enter-rule")]
    public async Task Start_WithRepoOption_OpensThatFolder()
    {
        _sforge.Then(Doctor.AllOk(Root));
        var window = Create(repo: Root);

        await window.StartAsync();

        Assert.Null(window.Page);
        Assert.Equal(Root, window.RepositoryPath);
        Assert.Equal([Root], _sforge.Checked);
    }

    [Fact]
    [Trait("AC", "envcheck.enter-rule")]
    public async Task Start_WithoutRepoOption_ShowsTheStartScreen_AChosenFolderIsChecked()
    {
        _sforge.Then(Doctor.Report(Doctor.MachineOk())).Then(Doctor.AllOk(Root));
        var window = Create();

        await window.StartAsync();
        var start = Assert.IsType<StartViewModel>(window.Page);
        start.Drop([Root]);
        await WaitUntil(() => window.Page is null);

        Assert.Equal(Root, window.RepositoryPath);
    }

    [Fact]
    [Trait("AC", "envcheck.enter-rule")]
    public async Task Check_Back_ReturnsToTheStartScreen()
    {
        _sforge.Then(Doctor.Fresh(Root, Setup)).Then(Doctor.Report(Doctor.MachineOk()));
        var window = Create();
        await window.OpenFolderAsync(Root);

        Assert.IsType<EnvironmentCheckViewModel>(window.Page).BackCommand.Execute(null);

        Assert.IsType<StartViewModel>(window.Page);
    }

    [Fact]
    [Trait("AC", "app.workspace-source")]
    public async Task Enter_OpensTheFolderInTheWorkspaceSource_WithTheCheckedExe()
    {
        _sforge.Then(Doctor.AllOk(Root));
        var window = Create();

        await window.OpenFolderAsync(Root);

        Assert.Equal([(Root, @"C:\t\sforge.exe")], _workspaces.Opened);
    }

    [Fact]
    [Trait("AC", "app.workspace-source")]
    public async Task WindowActivated_InTheApp_RefreshesTheWorkspaces()
    {
        _sforge.Then(Doctor.AllOk(Root));
        var window = Create();
        await window.OpenFolderAsync(Root);

        await window.OnActivatedAsync();

        Assert.Equal(1, _workspaces.Refreshes);
    }

    [Fact]
    [Trait("AC", "app.workspace-source")]
    public async Task WindowActivated_OnTheCheck_DoesNotRefresh()
    {
        _sforge.Then(Doctor.Fresh(Root, Setup));
        var window = Create();
        await window.OpenFolderAsync(Root);

        await window.OnActivatedAsync();

        Assert.Equal(0, _workspaces.Refreshes);
        Assert.Empty(_workspaces.Opened);
    }

    // The start screen's choice runs the check without awaiting (an event); give it a moment.
    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(20);
        }

        Assert.True(condition());
    }
}
