using Sforge.App.Core;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Notes;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>暫停通知 is about what waits: the three notices of the tray itself still show, once each.</summary>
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
        var settings = new QuickNoteSettingsFile(Data, files);
        var window = Window(files, settings, tray);
        var menu = new TrayViewModel(window, settings, tray, _h.App.Localizer);

        window.OnWindowHidden();
        window.OnWindowHidden();
        menu.IsFloatingVisible = false;
        menu.IsFloatingVisible = true;
        menu.IsFloatingVisible = false;
        menu.OnHotkeyTaken();

        Assert.Equal(["tray.stillRunning", "tray.iconHidden", "tray.hotkeyTaken"], tray.Shown.Select(KeyOf));
        Assert.Empty(_h.Windows.Popped);
    }

    private string KeyOf(string text) =>
        new[] { "tray.stillRunning", "tray.iconHidden", "tray.hotkeyTaken" }.FirstOrDefault(k => _h.App.Localizer.Get(k) == text) ?? text;

    private AppWindowViewModel Window(FakeFileSystem files, QuickNoteSettingsFile settings, FakeTrayNotices tray)
    {
        var localizer = new Localizer(AppLocale.TraditionalChinese);
        var sforge = new FakeSforgeService();
        var recent = new RecentFolders(Data, files);
        return new AppWindowViewModel(
            new MainViewModel(new FakeNavigationService(), localizer, new ChatPanelViewModel(_theme, localizer)),
            () => new StartViewModel(recent, sforge, new FakeFolderPicker(), files, localizer, @"C:\Users\dev"),
            folder => new EnvironmentCheckViewModel(folder, sforge, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), localizer),
            recent,
            new FakeWorkspaceSource(),
            new AppOptions(Data, AppLocale.TraditionalChinese, null, null),
            localizer,
            noteSettings: settings,
            trayNotices: tray);
    }
}
