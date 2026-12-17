using Sforge.App.Core;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Theming;
using Sforge.App.Services;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The repository button's menu and the window title (title bar UI review).</summary>
public sealed class RepoMenuTests : IDisposable
{
    private const string Data = @"C:\data";
    private const string Root = @"C:\work\device-app";
    private const string Setup = "& \"C:\\p\\tools\\sforge.exe\" setup --repo \"C:\\work\\device-app\"";

    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly Localizer _localizer = new(AppLocale.TraditionalChinese);
    private readonly FakeSforgeService _sforge = new();
    private readonly FakeFileSystem _files = new();
    private readonly FakeClipboard _clipboard = new();
    private readonly FakeFolderOpener _folders = new();
    private readonly FakeTerminalLauncher _terminal = new();
    private readonly FakeNotifications _notifications = new();

    public RepoMenuTests() => _files.Directories.Add(Root);

    public void Dispose() => _theme.Dispose();

    private RepoMenuViewModel CreateMenu(string path) =>
        new(path, _clipboard, _folders, _terminal, _notifications, _localizer);

    private AppWindowViewModel CreateWindow()
    {
        var shell = new MainViewModel(new FakeNavigationService(), _localizer, new ChatPanelViewModel(_theme, _localizer));
        var recent = new RecentFolders(Data, _files);
        return new AppWindowViewModel(
            shell,
            () => new StartViewModel(recent, _sforge, new FakeFolderPicker(), _files, _localizer, @"C:\Users\dev"),
            folder => new EnvironmentCheckViewModel(folder, _sforge, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), _localizer),
            recent,
            new FakeWorkspaceSource(),
            new AppOptions(Data, AppLocale.TraditionalChinese, null, null),
            _localizer,
            createRepoMenu: CreateMenu);
    }

    private static DoctorReport NeedOnly() => Doctor.Report(
    [
        .. Doctor.MachineOk(),
        Doctor.Item("git-repo", DoctorStatus.Ok),
        Doctor.Item("git-hooks", DoctorStatus.Need, fix: Doctor.AppFix("setup", Setup)),
    ]);

    [Fact]
    [Trait("AC", "titlebar.repo-menu-commands")]
    public void Menu_ShowsThePathAndItsItems()
    {
        var menu = CreateMenu(Root);

        Assert.Equal("完整路徑", menu.HeaderText);
        Assert.Equal(Root, menu.Path);
        Assert.Equal("複製路徑", menu.CopyPathText);
        Assert.Equal("在檔案總管開啟", menu.OpenExplorerText);
        Assert.Equal("在這裡開終端機", menu.OpenTerminalText);
        Assert.Equal("換資料夾…", menu.ChangeFolderText);
    }

    [Fact]
    [Trait("AC", "titlebar.repo-menu-commands")]
    public void CopyPath_PutsThePathOnTheClipboardAndSaysSo()
    {
        CreateMenu(Root).CopyPathCommand.Execute(null);

        Assert.Equal(Root, _clipboard.Text);
        Assert.Equal(["已複製路徑"], _notifications.Shown);
    }

    [Theory]
    [Trait("AC", "clipboard.repo-menu-failure")]
    [InlineData(AppLocale.TraditionalChinese, "沒有複製成功：剪貼簿目前無法使用，請再按一次")]
    [InlineData(AppLocale.English, "Not copied: the clipboard is not available. Try again.")]
    public void CopyPath_WhenTheClipboardRefuses_SaysOnlyThat(AppLocale locale, string message)
    {
        _clipboard.Refuses = true;
        var menu = new RepoMenuViewModel(Root, _clipboard, _folders, _terminal, _notifications, new Localizer(locale));

        menu.CopyPathCommand.Execute(null);

        Assert.Equal([message], _notifications.Shown);
    }

    [Fact]
    [Trait("AC", "titlebar.repo-menu-commands")]
    public void OpenExplorer_OpensTheFolder()
    {
        CreateMenu(Root).OpenExplorerCommand.Execute(null);

        Assert.Equal([Root], _folders.Opened);
    }

    [Fact]
    [Trait("AC", "titlebar.repo-menu-commands")]
    public void OpenTerminal_OpensATerminalThereWithoutCommands()
    {
        CreateMenu(Root).OpenTerminalCommand.Execute(null);

        var opened = Assert.Single(_terminal.Opened);
        Assert.Empty(opened.Commands);
        Assert.Equal(Root, opened.WorkingDirectory);
    }

    [Fact]
    [Trait("AC", "titlebar.repo-menu-commands")]
    public async Task ChangeFolder_GoesBackToTheStartScreen()
    {
        _sforge.Then(Doctor.AllOk(Root));
        var window = CreateWindow();
        await window.OpenFolderAsync(Root);

        Assert.NotNull(window.RepoMenu);
        window.RepoMenu.ChangeFolderCommand.Execute(null);

        Assert.IsType<StartViewModel>(window.Page);
        Assert.False(window.IsShellVisible);
    }

    [Fact]
    [Trait("AC", "titlebar.window-title")]
    public async Task WindowTitle_NamesTheRepositoryOnlyInTheApp()
    {
        _sforge.Then(NeedOnly()).Then(NeedOnly());
        var window = CreateWindow();

        await window.StartAsync();
        Assert.IsType<StartViewModel>(window.Page);
        Assert.Equal("sforge", window.WindowTitle);

        await window.OpenFolderAsync(Root);
        var check = Assert.IsType<EnvironmentCheckViewModel>(window.Page);
        Assert.Equal("sforge", window.WindowTitle);

        check.EnterCommand.Execute(null);
        Assert.True(window.IsShellVisible);
        Assert.Equal("device-app - sforge", window.WindowTitle);

        window.RepoMenu!.ChangeFolderCommand.Execute(null);
        Assert.IsType<StartViewModel>(window.Page);
        Assert.Equal("sforge", window.WindowTitle);
    }

    private sealed class FakeFolderOpener : IFolderOpener
    {
        public List<string> Opened { get; } = [];

        public void Open(string folder) => Opened.Add(folder);
    }

    private sealed class FakeNotifications : INotificationService
    {
        public List<string> Shown { get; } = [];

        public void Show(string message) => Shown.Add(message);

        public void Show(string message, string actionLabel, Action action) => Shown.Add(message);
    }
}
