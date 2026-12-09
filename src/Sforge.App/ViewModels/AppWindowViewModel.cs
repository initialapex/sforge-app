// Target stubs: the parameters are read once the members are implemented; remove this line then.
#pragma warning disable CS9113
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core;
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
    AppOptions options,
    Localizer localizer) : ObservableObject
{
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
    public Task StartAsync() => throw new NotImplementedException();

    /// <summary>Checks the folder; all ok enters the app at once, anything else shows the check.</summary>
    public Task OpenFolderAsync(string folder) => throw new NotImplementedException();

    /// <summary>The window became active again (the developer may come back from a terminal).</summary>
    public Task OnActivatedAsync() => throw new NotImplementedException();

    [RelayCommand]
    private void ShowEnvironment() => throw new NotImplementedException();
}
