// Target stubs: the parameters and events are used once the members are implemented; remove this line then.
#pragma warning disable CS9113, CS0067
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The start screen (APP-18): open a folder with the button or by dropping it, or pick a recent one; a line at the
/// bottom tells how this computer looks. Choosing a folder raises <see cref="FolderChosen"/>.
/// </summary>
public partial class StartViewModel(
    RecentFolders recent,
    ISforgeService sforge,
    IFolderPicker picker,
    IFileSystem files,
    Localizer localizer,
    string machineFolder) : ObservableObject
{
    public event EventHandler<string>? FolderChosen;

    public ObservableCollection<RecentFolderItem> Recent { get; } = [];

    [ObservableProperty]
    private string _machineStatus = string.Empty;

    [ObservableProperty]
    private bool _machineStatusIsWarning;

    /// <summary>Fills the recent list and the machine line; the badges and the line arrive as their CLI calls end.</summary>
    public Task LoadAsync() => throw new NotImplementedException();

    /// <summary>A drop from File Explorer: the first folder, or the folder of the first file.</summary>
    public void Drop(IReadOnlyList<string> paths) => throw new NotImplementedException();

    [RelayCommand]
    private void OpenFolder() => throw new NotImplementedException();
}

/// <summary>One recent folder of the start screen.</summary>
public partial class RecentFolderItem(string name, string path, string automationId, IRelayCommand open) : ObservableObject
{
    public string Name { get; } = name;

    public string Path { get; } = path;

    public string AutomationId { get; } = automationId;

    public IRelayCommand OpenCommand { get; } = open;

    [ObservableProperty]
    private string _badge = string.Empty;
}
