using Sforge.App.Core;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The window hands the opened repository to the merge source and the closer (close-section decision).</summary>
public sealed class AppWindowInboxTests : IDisposable
{
    private const string Data = @"C:\data";
    private const string Root = @"C:\work\device-app";

    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly FakeSforgeService _sforge = new();
    private readonly FakeFileSystem _files = new();
    private readonly Localizer _localizer = new(AppLocale.TraditionalChinese);
    private readonly FakeMergeSource _merges = new();
    private readonly FakeWorkspaceCloser _closer = new();

    public AppWindowInboxTests() => _files.Directories.Add(Root);

    public void Dispose() => _theme.Dispose();

    private AppWindowViewModel Create()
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
            merges: _merges,
            closer: _closer);
    }

    [Fact]
    [Trait("AC", "inbox.merge-triggers")]
    public async Task Enter_OpensTheMergeSourceWithTheRepository()
    {
        _sforge.Then(Doctor.AllOk(Root));
        var window = Create();

        await window.OpenFolderAsync(Root);

        Assert.Equal([Root], _merges.Opened);
    }

    [Fact]
    [Trait("AC", "inbox.merge-triggers")]
    public async Task WindowActivated_InTheApp_ChecksTheMerges()
    {
        _sforge.Then(Doctor.AllOk(Root));
        var window = Create();
        await window.OpenFolderAsync(Root);

        await window.OnActivatedAsync();

        Assert.Equal(1, _merges.Checks);
    }

    [Fact]
    [Trait("AC", "inbox.close-item")]
    public async Task Enter_PointsTheCloserAtTheRepository_WithTheCheckedExe()
    {
        _sforge.Then(Doctor.AllOk(Root));
        var window = Create();

        await window.OpenFolderAsync(Root);

        Assert.Equal([(Root, @"C:\t\sforge.exe")], _closer.Used);
    }
}
