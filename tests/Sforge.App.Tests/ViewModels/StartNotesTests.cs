using Sforge.App.Core;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The start screen's 筆記 shows the Notes page full-window with ‹ 返回 (start.notes).</summary>
public sealed class StartNotesTests : IDisposable
{
    private const string Data = @"C:\data";

    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly FakeSforgeService _sforge = new();
    private readonly FakeFileSystem _files = new();
    private readonly Localizer _localizer = new(AppLocale.TraditionalChinese);
    private readonly NotesFolder _notes = new(NotesFolder.Local(12, 15, 14, 0));

    public void Dispose()
    {
        _theme.Dispose();
        _notes.Dispose();
    }

    private StartViewModel CreateStart() =>
        new(new RecentFolders(Data, _files), _sforge, new FakeFolderPicker(), _files, _localizer, @"C:\Users\dev");

    private NotesViewModel CreateNotes() =>
        new(_notes.Store, _localizer, _notes.Time, new FakeSnackbar(), new FakeFolderOpener());

    private AppWindowViewModel CreateWindow(NotesViewModel notes)
    {
        var recent = new RecentFolders(Data, _files);
        return new AppWindowViewModel(
            new MainViewModel(new FakeNavigationService(), _localizer, new ChatPanelViewModel(_theme, _localizer)),
            CreateStart,
            folder => new EnvironmentCheckViewModel(folder, _sforge, new FakeCommandRunner(), new FakeTerminalLauncher(), new FakeClipboard(), _localizer),
            recent,
            new FakeWorkspaceSource(),
            new AppOptions(Data, AppLocale.TraditionalChinese, null, null),
            _localizer,
            notes: notes);
    }

    [Fact]
    [Trait("AC", "start.notes")]
    public void Start_NotesButton_ReadsNotes_AndAsksForTheNotesPage()
    {
        var start = CreateStart();
        var requested = 0;
        start.NotesRequested += (_, _) => requested++;

        start.ShowNotesCommand.Execute(null);

        Assert.Equal("筆記", start.NotesText);
        Assert.Equal(1, requested);
    }

    [Fact]
    [Trait("AC", "start.notes")]
    public async Task Notes_ShowsFullWindow_WithBack()
    {
        _sforge.Then(Doctor.Report(Doctor.MachineOk()));
        var notes = CreateNotes();
        var window = CreateWindow(notes);
        await window.StartAsync();

        Assert.IsType<StartViewModel>(window.Page).ShowNotesCommand.Execute(null);

        Assert.Same(notes, window.Page);
        Assert.False(window.IsShellVisible);
        Assert.True(notes.CanGoBack);
    }

    [Fact]
    [Trait("AC", "start.notes")]
    public async Task Notes_Back_ShowsTheStartScreenAgain()
    {
        _sforge.Then(Doctor.Report(Doctor.MachineOk()));
        var notes = CreateNotes();
        var window = CreateWindow(notes);
        await window.StartAsync();
        Assert.IsType<StartViewModel>(window.Page).ShowNotesCommand.Execute(null);

        notes.BackCommand.Execute(null);

        Assert.IsType<StartViewModel>(window.Page);
    }
}
