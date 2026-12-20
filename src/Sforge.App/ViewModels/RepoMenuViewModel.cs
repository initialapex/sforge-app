using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>A repository of the open group in the menu; <see cref="Shortcut"/> is "Ctrl+1" to "Ctrl+9", or empty.</summary>
public sealed record RepoMenuRepository(string Key, string Path, bool IsCurrent, string Shortcut, IRelayCommand OpenCommand)
{
    /// <summary>The inbox count of the repository; 0 shows none.</summary>
    public int WaitingCount { get; init; }

    /// <summary>True when the repository could not be read: a red mark shows in place of the count.</summary>
    public bool IsUnreadable { get; init; }

    /// <summary>What a screen reader says: the name, and what waits or why the repository could not be read.</summary>
    public string AccessibleName { get; init; } = Key;
}

/// <summary>
/// The menu of the repository button on the title bar: the repositories of the open group, the full path, and what to do
/// with it (copy, File Explorer, a terminal there), or change to another folder.
/// </summary>
public sealed partial class RepoMenuViewModel(
    string path,
    IClipboardService clipboard,
    IFolderOpener folders,
    ITerminalLauncher terminal,
    INotificationService notifications,
    Localizer localizer) : ObservableObject
{
    /// <summary>The repositories of the open group in order; empty when none is open.</summary>
    [ObservableProperty]
    private IReadOnlyList<RepoMenuRepository> _repositories = [];

    /// <summary>"專案組 · X"; null when no group is open.</summary>
    [ObservableProperty]
    private string? _groupText;

    /// <summary>Which repositories an agent started now can read.</summary>
    [ObservableProperty]
    private string? _agentsReadText;

    /// <summary>Raised by "edit group".</summary>
    public event EventHandler? EditGroupRequested;

    public string EditGroupText => localizer.Get("repoMenu.editGroup");

    [RelayCommand]
    private void EditGroup() => EditGroupRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Raised by "change folder": the window goes back to the start screen.</summary>
    public event EventHandler? ChangeFolderRequested;

    public string Path { get; } = path;

    public string HeaderText => localizer.Get("repoMenu.header");

    public string CopyPathText => localizer.Get("repoMenu.copyPath");

    public string OpenExplorerText => localizer.Get("repoMenu.openExplorer");

    public string OpenTerminalText => localizer.Get("repoMenu.openTerminal");

    public string ChangeFolderText => localizer.Get("repoMenu.changeFolder");

    [RelayCommand]
    private void CopyPath()
    {
        var isCopied = clipboard.TrySetText(Path);
        notifications.Show(localizer.Get(isCopied ? "repoMenu.copied" : "clipboard.failed"));
    }

    [RelayCommand]
    private void OpenExplorer() => folders.Open(Path);

    // A plain terminal in the folder: no commands to run.
    [RelayCommand]
    private void OpenTerminal() => terminal.Open([], Path);

    [RelayCommand]
    private void ChangeFolder() => ChangeFolderRequested?.Invoke(this, EventArgs.Empty);
}
