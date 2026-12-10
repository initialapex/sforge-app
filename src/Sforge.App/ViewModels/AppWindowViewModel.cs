using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;

namespace Sforge.App.ViewModels;

/// <summary>
/// The main window: the start screen, the environment check of a folder, or the app (<see cref="Shell"/>) for the
/// opened repository with its top bar. Flow: start -> check -> app; all ok skips the check (APP-18).
/// </summary>
public partial class AppWindowViewModel(
    MainViewModel shell,
    Func<StartViewModel> createStart,
    Func<string, EnvironmentCheckViewModel> createCheck,
    RecentFolders recent,
    IWorkspaceSource workspaces,
    AppOptions options,
    Localizer localizer) : ObservableObject
{
    // The check of the opened folder: the top bar's environment button shows it again without running doctor.
    private EnvironmentCheckViewModel? _check;
    private bool _shellStarted;

    public MainViewModel Shell { get; } = shell;

    /// <summary>The full-window page: a <see cref="StartViewModel"/> or an <see cref="EnvironmentCheckViewModel"/>; null shows the app.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShellVisible))]
    private object? _page;

    public bool IsShellVisible => Page is null;

    [ObservableProperty]
    private string? _repositoryName;

    [ObservableProperty]
    private string? _repositoryPath;

    /// <summary>"環境正常", or "N 項待處理" when items are left to fix.</summary>
    [ObservableProperty]
    private string _environmentText = string.Empty;

    [ObservableProperty]
    private bool _environmentNeedsAttention;

    /// <summary>Called once after the window is shown: <c>--repo</c> opens that folder, otherwise the start screen shows.</summary>
    public Task StartAsync() => options.Repo is { } repo ? OpenFolderAsync(repo) : ShowStartAsync();

    /// <summary>Checks the folder; all ok enters the app at once, anything else shows the check.</summary>
    public async Task OpenFolderAsync(string folder)
    {
        var check = createCheck(folder);
        check.EnterRequested += (_, _) => Enter(check);
        check.BackRequested += (_, _) => _ = ShowStartAsync();
        Page = check;
        await check.CheckAsync().ConfigureAwait(true);
        if (check.AllOk)
        {
            Enter(check);
        }
    }

    /// <summary>
    /// The window became active again (the developer may come back from a terminal): the check runs again if a fix was
    /// opened, and in the app the workspace list refreshes.
    /// </summary>
    public async Task OnActivatedAsync()
    {
        var check = Page as EnvironmentCheckViewModel ?? (IsShellVisible ? _check : null);
        if (check is null)
        {
            return;
        }

        await check.OnWindowActivatedAsync().ConfigureAwait(true);
        if (IsShellVisible && check == _check)
        {
            UpdateTopBar(check);
            await workspaces.RefreshAsync().ConfigureAwait(true);
        }
    }

    [RelayCommand]
    private void ShowEnvironment()
    {
        if (_check is not null)
        {
            Page = _check;
        }
    }

    private async Task ShowStartAsync()
    {
        var start = createStart();
        // An event cannot await: the open runs on its own, and its check turns any failure into text on the page.
        start.FolderChosen += (_, folder) => _ = OpenFolderAsync(folder);
        Page = start;
        await start.LoadAsync().ConfigureAwait(true);
    }

    private void Enter(EnvironmentCheckViewModel check)
    {
        _check = check;
        try
        {
            recent.Add(check.Folder);
        }
        catch (IOException)
        {
            // The recent list is a convenience; a data folder that cannot be written does not stop the app.
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above.
        }

        RepositoryName = check.Name;
        RepositoryPath = check.Folder;
        UpdateTopBar(check);

        // The list runs the exe the check used (exe-for-the-list); the source reports its own failures on the page.
        _ = workspaces.OpenAsync(check.Folder, check.ExePath ?? string.Empty);
        Page = null;
        if (!_shellStarted)
        {
            _shellStarted = true;
            Shell.Start();
        }
    }

    private void UpdateTopBar(EnvironmentCheckViewModel check)
    {
        EnvironmentNeedsAttention = check.NeedCount > 0;
        EnvironmentText = EnvironmentNeedsAttention
            ? localizer.Format("top.environmentNeed", check.NeedCount)
            : localizer.Get("top.environmentOk");
    }
}
