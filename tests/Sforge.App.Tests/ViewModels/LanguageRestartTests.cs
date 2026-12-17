using Sforge.App.Core;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>"Restart now" after a language change (locale-setting, restart-confirm).</summary>
public sealed class LanguageRestartTests : IDisposable
{
    private const string C = "20261212-c";
    private static readonly Guid SC = Guid.Parse("cccccccc-3333-3333-3333-333333333333");

    private static readonly AppOptions Options = AppOptions.Parse(
        ["--data-dir", @"C:\data", "--locale", "zh-TW", "--sforge", @"C:\tools\sforge.exe"], @"C:\Users\dev");

    private readonly ChatHarness _h = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly FakeConversations _conversations = new();
    private readonly FakeRelauncher _relauncher = new();

    public void Dispose()
    {
        _h.Dispose();
        _theme.Dispose();
    }

    private AppWindowViewModel Create()
    {
        var localizer = new Localizer(AppLocale.TraditionalChinese);
        var files = new FakeFileSystem();
        var sforge = new FakeSforgeService();
        var recent = new RecentFolders(@"C:\data", files);
        var menu = new LanguageMenuViewModel(
            new LanguageState(AppLocale.TraditionalChinese, AppLocale.English, AppLocale.TraditionalChinese),
            localizer,
            new AppSettings(@"C:\data", files),
            new FakeNotifications());
        return new AppWindowViewModel(
            new MainViewModel(new FakeNavigationService(), localizer, new ChatPanelViewModel(_theme, localizer)),
            () => new StartViewModel(recent, sforge, new FakeFolderPicker(), files, localizer, @"C:\Users\dev"),
            folder => new EnvironmentCheckViewModel(folder, sforge, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), localizer),
            recent,
            new FakeWorkspaceSource(),
            Options,
            localizer,
            conversations: _conversations,
            hub: _h.Hub,
            languageMenu: menu,
            relauncher: _relauncher);
    }

    // One works, one waits for a permission, one is idle.
    private void ThreeSessions()
    {
        _h.List(Ws(A, "a"), Ws(B, "b"), Ws(C, "c"));
        _h.Open(SA, A);
        _h.Say(SA, "go");
        _h.Open(SB, B);
        _h.Say(SB, "go");
        _h.Hub.Apply(new PermissionRequested(InboxHub.Ask(SB, "p", "x", PermissionRisk.Normal), Now));
        _h.Open(SC, C);
    }

    [Fact]
    [Trait("AC", "language.restart")]
    public void TheWindowHasTheLanguageMenu() => Assert.NotNull(Create().LanguageMenu);

    [Fact]
    [Trait("AC", "language.restart")]
    public async Task NoAgentAtWork_RestartsAtOnce()
    {
        var window = Create();

        await window.RequestRestartAsync();

        Assert.False(window.IsRestartConfirming);
        Assert.Null(window.RestartQuestion);
        var arguments = Assert.Single(_relauncher.Launches);
        Assert.Equal(RestartArguments.For(Options, null), arguments);
    }

    [Fact]
    [Trait("AC", "language.restart")]
    public async Task InTheApp_RestartsIntoTheSameRepository()
    {
        var window = Create();
        window.RepositoryPath = @"C:\work\r2";

        await window.RequestRestartAsync();

        Assert.Equal(RestartArguments.For(Options, @"C:\work\r2"), Assert.Single(_relauncher.Launches));
    }

    [Fact]
    [Trait("AC", "language.restart")]
    public async Task AgentsAtWork_AskFirst()
    {
        ThreeSessions();
        var window = Create();

        await window.RequestRestartAsync();

        Assert.True(window.IsRestartConfirming);
        Assert.Equal("重新啟動 app？", window.RestartTitleText);
        Assert.Equal("app 啟動的 2 個 claude session 會停止，正在產生的回覆會中斷。", window.RestartQuestion);
        Assert.Equal("在終端機啟動的 session 不受影響。", window.RestartTerminalText);
        Assert.Equal("停止並重新啟動", window.RestartConfirmText);
        Assert.Equal("取消", window.RestartCancelText);
        Assert.Empty(_relauncher.Launches);
        Assert.Equal(0, _conversations.StopAlls);
    }

    [Fact]
    [Trait("AC", "language.restart")]
    public async Task Cancel_ChangesNothing()
    {
        ThreeSessions();
        var window = Create();
        await window.RequestRestartAsync();

        window.CancelRestartCommand.Execute(null);

        Assert.False(window.IsRestartConfirming);
        Assert.Null(window.RestartQuestion);
        Assert.Empty(_relauncher.Launches);
        Assert.Equal(0, _conversations.StopAlls);
    }

    [Fact]
    [Trait("AC", "language.restart")]
    public async Task Confirm_StopsTheTurnsFirst_ThenRestarts()
    {
        ThreeSessions();
        _conversations.StopAllGate = new TaskCompletionSource();
        var window = Create();
        await window.RequestRestartAsync();

        var restarting = window.ConfirmRestartCommand.ExecuteAsync(null);
        Assert.Equal(1, _conversations.StopAlls);
        Assert.Empty(_relauncher.Launches);

        _conversations.StopAllGate.SetResult();
        await restarting;

        Assert.Equal(RestartArguments.For(Options, null), Assert.Single(_relauncher.Launches));
    }
}
