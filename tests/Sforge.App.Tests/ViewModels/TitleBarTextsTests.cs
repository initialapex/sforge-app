using Sforge.App.Core;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

public sealed class TitleBarTextsTests : IDisposable
{
    private const string Data = @"C:\data";

    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());

    public void Dispose() => _theme.Dispose();

    private AppWindowViewModel Create(AppLocale locale)
    {
        var localizer = new Localizer(locale);
        var files = new FakeFileSystem();
        var sforge = new FakeSforgeService();
        var shell = new MainViewModel(new FakeNavigationService(), localizer, new ChatPanelViewModel(_theme, localizer));
        var recent = new RecentFolders(Data, files);
        return new AppWindowViewModel(
            shell,
            () => new StartViewModel(recent, sforge, new FakeFolderPicker(), files, localizer, @"C:\Users\dev"),
            folder => new EnvironmentCheckViewModel(folder, sforge, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), localizer),
            recent,
            new FakeWorkspaceSource(),
            new AppOptions(Data, locale, null, null),
            localizer);
    }

    [Fact]
    [Trait("AC", "titlebar.texts")]
    public void Texts_InTraditionalChinese_AreWindowsWords()
    {
        var window = Create(AppLocale.TraditionalChinese);

        Assert.Equal("最小化", window.MinimizeText);
        Assert.Equal("最大化", window.MaximizeText);
        Assert.Equal("向下還原", window.RestoreText);
        Assert.Equal("關閉", window.CloseText);
    }

    [Fact]
    [Trait("AC", "titlebar.texts")]
    public void Texts_InEnglish_AreWindowsWords()
    {
        var window = Create(AppLocale.English);

        Assert.Equal("Minimize", window.MinimizeText);
        Assert.Equal("Maximize", window.MaximizeText);
        Assert.Equal("Restore Down", window.RestoreText);
        Assert.Equal("Close", window.CloseText);
    }
}
