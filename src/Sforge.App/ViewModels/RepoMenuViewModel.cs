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
public sealed partial class RepoMenuViewModel : ObservableObject
{
#pragma warning disable IDE0052 // Stub fields; the implementation uses them.
    private readonly IClipboardService _clipboard;
    private readonly IFolderOpener _folders;
    private readonly ITerminalLauncher _terminal;
    private readonly INotificationService _notifications;
    private readonly Localizer _localizer;
#pragma warning restore IDE0052

    public RepoMenuViewModel(
        string path,
        IClipboardService clipboard,
        IFolderOpener folders,
        ITerminalLauncher terminal,
        INotificationService notifications,
        Localizer localizer)
    {
        Path = path;
        _clipboard = clipboard;
        _folders = folders;
        _terminal = terminal;
        _notifications = notifications;
        _localizer = localizer;
    }

    /// <summary>Raised by "change folder": the window goes back to the start screen.</summary>
    public event EventHandler? ChangeFolderRequested;

    public string Path { get; }

    public string HeaderText => throw new NotImplementedException();

    public string CopyPathText => throw new NotImplementedException();

    public string OpenExplorerText => throw new NotImplementedException();

    public string OpenTerminalText => throw new NotImplementedException();

    public string ChangeFolderText => throw new NotImplementedException();

    [RelayCommand]
    private void CopyPath() => throw new NotImplementedException();

    [RelayCommand]
    private void OpenExplorer() => throw new NotImplementedException();

    [RelayCommand]
    private void OpenTerminal() => throw new NotImplementedException();

    [RelayCommand]
    private void ChangeFolder()
    {
        _ = ChangeFolderRequested;
        throw new NotImplementedException();
    }
}
