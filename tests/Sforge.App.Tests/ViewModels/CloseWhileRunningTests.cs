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

/// <summary>Closing the app while agents work asks once (close-while-running).</summary>
public sealed class CloseWhileRunningTests : IDisposable
{
    private const string C = "20261212-c";
    private static readonly Guid SC = Guid.Parse("cccccccc-3333-3333-3333-333333333333");

    private readonly ChatHarness _h = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly FakeConversations _conversations = new();
    private int _confirmed;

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
        var window = new AppWindowViewModel(
            new MainViewModel(new FakeNavigationService(), localizer, new ChatPanelViewModel(_theme, localizer)),
            () => new StartViewModel(recent, sforge, new FakeFolderPicker(), files, localizer, @"C:\Users\dev"),
            folder => new EnvironmentCheckViewModel(folder, sforge, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), localizer),
            recent,
            new FakeWorkspaceSource(),
            new AppOptions(@"C:\data", AppLocale.TraditionalChinese, null, null),
            localizer,
            conversations: _conversations,
            hub: _h.Hub);
        window.CloseConfirmed += (_, _) => _confirmed++;
        return window;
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
    [Trait("AC", "app.close-while-running")]
    public void AgentsAtWork_KeepTheWindowOpen_AndAsk()
    {
        ThreeSessions();
        var window = Create();

        Assert.False(window.RequestClose());

        Assert.Equal("還有 2 個 agent 正在工作", window.CloseQuestion);
        Assert.Equal("停止並關閉", window.StopAndCloseText);
        Assert.Equal("取消", window.CancelCloseText);
        Assert.Equal(0, _conversations.StopAlls);
    }

    [Fact]
    [Trait("AC", "app.close-while-running")]
    public void Cancel_KeepsEverythingAsItWas()
    {
        ThreeSessions();
        var window = Create();
        window.RequestClose();

        window.CancelCloseCommand.Execute(null);

        Assert.Null(window.CloseQuestion);
        Assert.Equal(0, _conversations.StopAlls);
        Assert.Equal(0, _confirmed);
        Assert.False(window.RequestClose());
    }

    [Fact]
    [Trait("AC", "app.close-while-running")]
    public async Task StopAndClose_EndsTheTurnsFirst_ThenCloses()
    {
        ThreeSessions();
        _conversations.StopAllGate = new TaskCompletionSource();
        var window = Create();
        window.RequestClose();

        var closing = window.StopAndCloseCommand.ExecuteAsync(null);
        Assert.Equal(1, _conversations.StopAlls);
        Assert.Equal(0, _confirmed);

        _conversations.StopAllGate.SetResult();
        await closing;

        Assert.Equal(1, _confirmed);
        Assert.True(window.RequestClose());
    }

    [Fact]
    [Trait("AC", "app.close-while-running")]
    public void IdleSessionsOnly_CloseWithoutAQuestion()
    {
        _h.Open(SA, A);
        _h.Say(SA, "go");
        _h.EndTurn(SA);
        var window = Create();

        Assert.True(window.RequestClose());
        Assert.Null(window.CloseQuestion);
    }
}
