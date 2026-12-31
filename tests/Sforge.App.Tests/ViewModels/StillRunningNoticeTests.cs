using Sforge.App.Core;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>Closing the window tells once per data folder that sforge keeps running (tray.still-running-once).</summary>
public sealed class StillRunningNoticeTests
{
    private const string Data = @"C:\data";

    private readonly FakeFileSystem _files = new();
    private readonly FakeTrayNotices _tray = new();

    private AppWindowViewModel Create()
    {
        var localizer = new Localizer(AppLocale.TraditionalChinese);
        var sforge = new FakeSforgeService();
        var recent = new RecentFolders(Data, _files);
        return new AppWindowViewModel(
            new MainViewModel(new FakeNavigationService(), localizer),
            () => new StartViewModel(recent, sforge, new FakeFolderPicker(), _files, localizer, @"C:\Users\dev"),
            folder => new EnvironmentCheckViewModel(folder, sforge, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), localizer),
            recent,
            new FakeWorkspaceSource(),
            new AppOptions(Data, AppLocale.TraditionalChinese),
            localizer,
            trayNotices: _tray,
            traySettings: new TraySettingsFile(Data, _files));
    }

    [Fact]
    [Trait("AC", "tray.still-running-once")]
    public void TheFileOfAnOlderVersion_ThatRemembersTheNotice_ShowsNoneAgain()
    {
        _files.Files[Data + @"\quick-notes.json"] =
            """{ "floatingVisible": true, "floatingX": 1200, "floatingY": 640.5, "stillRunningShown": true, "floatingHiddenShown": false }""";

        Create().OnWindowHidden();

        Assert.Empty(_tray.Shown);
    }

    [Fact]
    [Trait("AC", "tray.still-running-once")]
    public void ANewDataFolder_ShowsTheNoticeOnce_AlsoAfterARestart()
    {
        var window = Create();
        window.OnWindowHidden();
        window.OnWindowHidden();
        Create().OnWindowHidden();

        Assert.Equal(["sforge 還在通知區域執行。按它的圖示開啟，右鍵選「結束」關閉。"], _tray.Shown);
    }
}
