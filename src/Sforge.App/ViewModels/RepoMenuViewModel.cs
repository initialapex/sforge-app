using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The menu of the repository button on the title bar: the full path, and what to do with it (copy, File Explorer,
/// a terminal there), or change to another folder.
/// </summary>
public sealed partial class RepoMenuViewModel(
    string path,
    IClipboardService clipboard,
    IFolderOpener folders,
    ITerminalLauncher terminal,
    INotificationService notifications,
    Localizer localizer) : ObservableObject
{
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
