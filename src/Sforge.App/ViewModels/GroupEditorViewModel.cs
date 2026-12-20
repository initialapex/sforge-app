using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>The page that makes or changes a repository group (group-local decision).</summary>
public sealed partial class GroupEditorViewModel(
    RepositoryGroup? group,
    IGroupStore store,
    RecentFolders recent,
    IFolderPicker picker,
    IFileSystem files,
    Localizer localizer) : ObservableObject
{
    /// <summary>The group was stored; a new one is to be opened.</summary>
    public event EventHandler<RepositoryGroup>? Saved;

    /// <summary>The page was left without a change, or the group was deleted.</summary>
    public event EventHandler? Closed;

    public bool IsNew { get; } = group is null;

    /// <summary>The group's repositories in order.</summary>
    public ObservableCollection<GroupRepositoryItem> Repositories { get; } = [];

    /// <summary>The recent folders that are not in the group.</summary>
    public ObservableCollection<GroupRecentItem> Recent { get; } = [];

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private bool _agentsRead = true;

    [ObservableProperty]
    private string? _nameError;

    [ObservableProperty]
    private string? _repositoriesError;

    /// <summary>Why the last chosen or dropped folder was not added.</summary>
    [ObservableProperty]
    private string? _pickError;

    /// <summary>The question before the group is deleted; null while none is asked.</summary>
    [ObservableProperty]
    private string? _deleteQuestion;

    /// <summary>Folders dropped from File Explorer.</summary>
    public void Drop(IReadOnlyList<string> paths) =>
        throw new NotImplementedException($"{store} {recent} {picker} {files} {localizer} {Saved} {Closed}");

    [RelayCommand]
    private void Pick() => throw new NotImplementedException();

    [RelayCommand]
    private void Save() => throw new NotImplementedException();

    [RelayCommand]
    private void Cancel() => throw new NotImplementedException();

    [RelayCommand]
    private void Delete() => throw new NotImplementedException();

    [RelayCommand]
    private void ConfirmDelete() => throw new NotImplementedException();

    [RelayCommand]
    private void CancelDelete() => throw new NotImplementedException();
}

/// <summary>One repository in the editor.</summary>
public sealed record GroupRepositoryItem(
    string Name, string Path, bool IsMissing, IRelayCommand UpCommand, IRelayCommand DownCommand, IRelayCommand RemoveCommand, IRelayCommand LocateCommand);

/// <summary>A recent folder that can be added.</summary>
public sealed record GroupRecentItem(string Name, string Path, IRelayCommand AddCommand);
