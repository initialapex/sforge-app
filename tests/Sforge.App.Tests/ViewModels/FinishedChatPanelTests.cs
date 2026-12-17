using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The chat side panel on the detail page of a finished workshop (finished-design: no chat).</summary>
public sealed class FinishedChatPanelTests : IDisposable
{
    private static readonly TimeSpan Plus8 = TimeSpan.FromHours(8);

    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly DetailHarness _h = new();
    private readonly FakeArchiveReader _archive = new();
    private readonly MainViewModel _shell;
    private readonly WorkspaceDetailViewModel _page;

    public FinishedChatPanelTests()
    {
        var localizer = new Localizer(AppLocale.TraditionalChinese);
        _shell = new MainViewModel(_h.Navigation, localizer, new ChatPanelViewModel(_theme, localizer));
        _page = new WorkspaceDetailViewModel(
            _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, localizer, _h.Time,
            new FakeChatPanel(), null, null, null, _h.Motion, _archive, new RecordingFileOpener(), new FakeLinkOpener());

        var task = new ArchivedTask(
            "20261217-merged",
            "Merged",
            "feat",
            "merged",
            new DateTimeOffset(2026, 12, 17, 13, 3, 0, Plus8),
            new DateTimeOffset(2026, 12, 17, 13, 53, 0, Plus8),
            null,
            null,
            "feat/20261217-merged");
        _archive.Details[task.Id] = new ArchivedTaskDetail(task, DetailHarness.Req(goal: "The goal"), null);
        _h.List(DetailHarness.Ws("20261217-live"));
    }

    public void Dispose() => _theme.Dispose();

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task OnAFinishedWorkshop_TheChatPanelIsHidden_AndTheChatsPageStaysHidden()
    {
        await _page.OpenFinishedAsync("20261217-merged");
        _shell.CurrentViewModel = _page;

        Assert.False(_shell.IsChatPanelShown);
        Assert.False(_shell.IsChatsPageShown);
        Assert.Same(_page, _shell.OtherPage);
    }

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task OpeningALiveWorkspaceAgain_ShowsThePanel()
    {
        await _page.OpenFinishedAsync("20261217-merged");
        _shell.CurrentViewModel = _page;
        var changed = new List<string?>();
        _shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        // The detail page stays the current page; only its mode changes.
        _page.Open("20261217-live");

        Assert.True(_shell.IsChatPanelShown);
        Assert.Contains(nameof(MainViewModel.IsChatPanelShown), changed);
    }

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task AFinishedWorkshopOpenedWhileTheLiveDetailShows_HidesThePanel()
    {
        _page.Open("20261217-live");
        _shell.CurrentViewModel = _page;
        Assert.True(_shell.IsChatPanelShown);
        var changed = new List<string?>();
        _shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await _page.OpenFinishedAsync("20261217-merged");

        Assert.False(_shell.IsChatPanelShown);
        Assert.Contains(nameof(MainViewModel.IsChatPanelShown), changed);
    }

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task OtherPagesAndTheChatsPage_KeepTheirRule()
    {
        await _page.OpenFinishedAsync("20261217-merged");
        _shell.CurrentViewModel = _page;

        // A page left behind no longer drives the panel.
        _shell.CurrentViewModel = "another page";
        Assert.True(_shell.IsChatPanelShown);
        Assert.False(_shell.IsChatsPageShown);

        _page.Open("20261217-live");
        await _page.OpenFinishedAsync("20261217-merged");
        Assert.True(_shell.IsChatPanelShown);
    }
}
