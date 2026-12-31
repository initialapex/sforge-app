using Sforge.App.Core;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>暫停通知 is about what waits: the notice of the tray itself still shows, once.</summary>
public sealed class TrayNoticesWhilePausedTests : IDisposable
{
    private const string Data = @"C:\data";

    private readonly NoticeHarness _h = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());

    public void Dispose()
    {
        _theme.Dispose();
        _h.Dispose();
    }

    [Fact]
    [Trait("AC", "tray-menu.existing-notices")]
    public async Task TheTraysOwnNotices_ShowOnceEach()
    {
        await _h.StartSingleAsync(new Shop("a"));
        _h.Notices.IsPaused = true;
        var files = new FakeFileSystem();
        files.Directories.Add(Data);
        var tray = new FakeTrayNotices();
        var window = Window(files, new TraySettingsFile(Data, files), tray);

        window.OnWindowHidden();
        window.OnWindowHidden();

        Assert.Equal(["tray.stillRunning"], tray.Shown.Select(KeyOf));
        Assert.Empty(_h.Windows.Popped);
    }

    private string KeyOf(string text) =>
        new[] { "tray.stillRunning" }.FirstOrDefault(k => _h.App.Localizer.Get(k) == text) ?? text;

    private AppWindowViewModel Window(FakeFileSystem files, TraySettingsFile settings, FakeTrayNotices tray)
    {
        var localizer = new Localizer(AppLocale.TraditionalChinese);
        var sforge = new FakeSforgeService();
        var recent = new RecentFolders(Data, files);
        return new AppWindowViewModel(
            new MainViewModel(new FakeNavigationService(), localizer),
            () => new StartViewModel(recent, sforge, new FakeFolderPicker(), files, localizer, @"C:\Users\dev"),
            folder => new EnvironmentCheckViewModel(folder, sforge, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), localizer),
            recent,
            new FakeWorkspaceSource(),
            new AppOptions(Data, AppLocale.TraditionalChinese, null, null),
            localizer,
            traySettings: settings,
            trayNotices: tray);
    }
}
