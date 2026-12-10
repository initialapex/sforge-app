using Sforge.App.Core;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Clone;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>clone.entry: the way into the clone page and out of it into the environment check.</summary>
public sealed class CloneEntryTests : IDisposable
{
    private const string Data = @"C:\data";
    private const string Parent = @"C:\Users\dev\source\repos";
    private const string Folder = Parent + @"\device-app";
    private const string Setup = "& \"C:\\p\\tools\\sforge.exe\" setup --repo \"C:\\Users\\dev\\source\\repos\\device-app\"";
    private const string Note = "剛 clone · 目前分支 develop（remote 的預設分支）· origin = github.com/acme/device-app";

    private readonly FakeNavigationService _navigation = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly FakeSforgeService _sforge = new();
    private readonly FakeFileSystem _files = new();
    private readonly FakeGitCloner _cloner = new();
    private readonly Localizer _localizer = new(AppLocale.TraditionalChinese);

    public void Dispose() => _theme.Dispose();

    private static GitRemoteAddress Address => GitRemoteAddress.TryParse("https://github.com/acme/device-app.git")!;

    private CloneViewModel CreateClone() => new(
        _cloner, new FakeSshHostKeys(), new CloneSettings(Data, _files), new RecentFolders(Data, _files), _files, new FakeFolderPicker(),
        new FakeClipboard(), new FakeTerminalLauncher(), _localizer, @"C:\Users\dev");

    private AppWindowViewModel CreateWindow()
    {
        var shell = new MainViewModel(_navigation, _localizer, new ChatPanelViewModel(_theme, _localizer));
        var recent = new RecentFolders(Data, _files);
        return new AppWindowViewModel(
            shell,
            () => new StartViewModel(recent, _sforge, new FakeFolderPicker(), _files, _localizer, @"C:\Users\dev"),
            folder => new EnvironmentCheckViewModel(folder, _sforge, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), _localizer),
            recent,
            new FakeWorkspaceSource(),
            new AppOptions(Data, AppLocale.TraditionalChinese, null, null),
            _localizer,
            CreateClone);
    }

    // A cloned repository that still needs its hooks: the check stays on screen.
    private static DoctorReport ClonedNeedsHooks() => Doctor.Report(
    [
        .. Doctor.MachineOk(),
        Doctor.Item("git-repo", DoctorStatus.Ok, facts: new() { ["root"] = Folder }),
        Doctor.Item("sforge-config", DoctorStatus.Ok),
        Doctor.Item("git-hooks", DoctorStatus.Need, facts: new() { ["expected"] = "C:/x/.git/sforge-hooks" }, fix: Doctor.AppFix("setup", Setup)),
    ]);

    [Fact]
    [Trait("AC", "clone.entry")]
    public void StartScreen_HasCloneFromRemote()
    {
        var start = new StartViewModel(new RecentFolders(Data, _files), _sforge, new FakeFolderPicker(), _files, _localizer, @"C:\Users\dev");
        var asked = 0;
        start.CloneRequested += (_, _) => asked++;

        start.CloneCommand.Execute(null);

        Assert.Equal("從 remote clone…", start.CloneText);
        Assert.Equal(1, asked);
    }

    [Fact]
    [Trait("AC", "clone.entry")]
    public async Task CloneFromRemote_ShowsTheClonePage_AndBackReturnsToStart()
    {
        _sforge.Then(Doctor.Report(Doctor.MachineOk()));
        var window = CreateWindow();
        await window.StartAsync();
        var start = Assert.IsType<StartViewModel>(window.Page);

        start.CloneCommand.Execute(null);

        var clone = Assert.IsType<CloneViewModel>(window.Page);
        Assert.False(window.IsShellVisible);

        clone.BackCommand.Execute(null);

        Assert.IsType<StartViewModel>(window.Page);
    }

    [Fact]
    [Trait("AC", "clone.entry")]
    public async Task Cloned_RunsTheCheckOfTheNewFolder_WithTheJustClonedDetail()
    {
        _sforge.Then(Doctor.Report(Doctor.MachineOk())).Then(ClonedNeedsHooks());
        var window = CreateWindow();
        await window.StartAsync();
        Assert.IsType<StartViewModel>(window.Page).CloneCommand.Execute(null);
        var clone = Assert.IsType<CloneViewModel>(window.Page);
        clone.Url = "https://github.com/acme/device-app.git";

        await clone.CloneCommand.ExecuteAsync(null);
        await Eventually.Until(() => window.Page is EnvironmentCheckViewModel { IsChecking: false, Report: not null }, "the check of the clone");

        var check = (EnvironmentCheckViewModel)window.Page!;
        Assert.Equal(Folder, check.Folder);
        Assert.Equal(Folder, _sforge.Checked[^1]);
        Assert.Equal(Note, Assert.Single(check.RepoRows, r => r.Id == "git-repo").Detail);
    }

    [Fact]
    [Trait("AC", "clone.entry")]
    public async Task OpenCloned_PutsTheNoteOnTheGitRepoRow()
    {
        _sforge.Then(ClonedNeedsHooks());
        var window = CreateWindow();

        await window.OpenClonedAsync(new ClonedFolder(Folder, "develop", Address));

        var check = Assert.IsType<EnvironmentCheckViewModel>(window.Page);
        Assert.Equal(Note, check.GitRepoNote);
        Assert.Equal(Note, Assert.Single(check.RepoRows, r => r.Id == "git-repo").Detail);
    }

    [Fact]
    [Trait("AC", "clone.entry")]
    public async Task GitRepoNote_ReplacesOnlyAnOkDetail()
    {
        var check = new EnvironmentCheckViewModel(Folder, _sforge, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), _localizer)
        {
            GitRepoNote = Note,
        };
        _sforge.Then(Doctor.Report([.. Doctor.MachineOk(), Doctor.Item("git-repo", DoctorStatus.Block)]));

        await check.CheckAsync();

        Assert.Equal("這個資料夾不在 git repo 裡", Assert.Single(check.RepoRows, r => r.Id == "git-repo").Detail);
    }
}
