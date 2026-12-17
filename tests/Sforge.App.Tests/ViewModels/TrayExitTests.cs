using Sforge.App.Core;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Notes;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>Closing the window hides it to the tray; 結束 of the tray menu ends the app (tray.close-hides, tray.exit).</summary>
public sealed class TrayExitTests : IDisposable
{
    private const string Data = @"C:\data";
    private const string StillRunning = "sforge 還在通知區域執行。按它的圖示開啟，右鍵選「結束」關閉。";

    private readonly ChatHarness _h = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly FakeConversations _conversations = new();
    private readonly FakeFileSystem _files = new();
    private readonly FakeTrayNotices _tray = new();
    private int _confirmed;
    private int _shown;

    public TrayExitTests() => _files.Directories.Add(Data);

    public void Dispose()
    {
        _h.Dispose();
        _theme.Dispose();
    }

    private AppWindowViewModel Create()
    {
        var localizer = new Localizer(AppLocale.TraditionalChinese);
        var sforge = new FakeSforgeService();
        var recent = new RecentFolders(Data, _files);
        var window = new AppWindowViewModel(
            new MainViewModel(new FakeNavigationService(), localizer, new ChatPanelViewModel(_theme, localizer)),
            () => new StartViewModel(recent, sforge, new FakeFolderPicker(), _files, localizer, @"C:\Users\dev"),
            folder => new EnvironmentCheckViewModel(folder, sforge, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), localizer),
            recent,
            new FakeWorkspaceSource(),
            new AppOptions(Data, AppLocale.TraditionalChinese, null, null),
            localizer,
            conversations: _conversations,
            hub: _h.Hub,
            noteSettings: new QuickNoteSettingsFile(Data, _files),
            trayNotices: _tray);
        window.CloseConfirmed += (_, _) => _confirmed++;
        window.ShowRequested += (_, _) => _shown++;
        return window;
    }

    // One agent works.
    private void OneAgentWorking()
    {
        _h.Open(SA, A);
        _h.Say(SA, "go");
    }

    // ---- tray.close-hides ----

    [Fact]
    [Trait("AC", "tray.close-hides")]
    public void WindowClosed_IsOnlyHidden_NothingAsks_EvenWithAnAgentWorking()
    {
        OneAgentWorking();
        var window = Create();

        Assert.False(window.IsExiting);
        window.OnWindowHidden();

        Assert.Null(window.CloseQuestion);
        Assert.Equal(0, _confirmed);
        Assert.Equal(0, _conversations.StopAlls);
    }

    [Fact]
    [Trait("AC", "tray.close-hides")]
    public void FirstHide_ShowsTheStillRunningNoticeOnce()
    {
        var window = Create();

        window.OnWindowHidden();
        window.OnWindowHidden();

        Assert.Equal([StillRunning], _tray.Shown);
    }

    [Fact]
    [Trait("AC", "tray.close-hides")]
    public void LaterStart_WithTheSameDataFolder_ShowsNoNotice()
    {
        Create().OnWindowHidden();
        _tray.Shown.Clear();

        var later = Create();
        later.OnWindowHidden();

        Assert.Empty(_tray.Shown);
    }

    // ---- tray.exit ----

    [Fact]
    [Trait("AC", "tray.exit")]
    public void Exit_NoAgentWorking_ShutsDown()
    {
        var window = Create();

        window.ExitCommand.Execute(null);

        Assert.Equal(1, _confirmed);
        Assert.Null(window.CloseQuestion);
        Assert.True(window.IsExiting);
    }

    [Fact]
    [Trait("AC", "tray.exit")]
    public void Exit_AnAgentWorking_ShowsTheWindowAndAsks()
    {
        OneAgentWorking();
        var window = Create();

        window.ExitCommand.Execute(null);

        Assert.Equal(1, _shown);
        Assert.Equal("還有 1 個 agent 正在工作", window.CloseQuestion);
        Assert.Equal("取消", window.CancelCloseText);
        Assert.Equal("停止並結束", window.StopAndCloseText);
        Assert.Equal(0, _confirmed);
        Assert.Equal(0, _conversations.StopAlls);
    }

    [Fact]
    [Trait("AC", "tray.exit")]
    public async Task Exit_StopAndExit_StopsTheTurnsAndShutsDown()
    {
        OneAgentWorking();
        var window = Create();
        window.ExitCommand.Execute(null);

        await window.StopAndCloseCommand.ExecuteAsync(null);

        Assert.Equal(1, _conversations.StopAlls);
        Assert.Equal(1, _confirmed);
    }

    [Fact]
    [Trait("AC", "tray.exit")]
    public void Exit_Cancel_KeepsTheAppRunning()
    {
        OneAgentWorking();
        var window = Create();
        window.ExitCommand.Execute(null);

        window.CancelCloseCommand.Execute(null);

        Assert.Null(window.CloseQuestion);
        Assert.Equal(0, _confirmed);
        Assert.Equal(0, _conversations.StopAlls);
        Assert.False(window.IsExiting);
    }
}
