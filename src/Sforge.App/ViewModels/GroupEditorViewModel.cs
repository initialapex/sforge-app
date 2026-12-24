using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The page that makes or changes a repository group (group-local decision). Nothing is stored before
/// <see cref="SaveCommand"/>; leaving the page with changes does not ask.
/// </summary>
public sealed partial class GroupEditorViewModel : ObservableObject
{
    /// <summary>A group of one repository shows nothing that the repository alone does not.</summary>
    private const int LeastRepositories = 2;

    private readonly RepositoryGroup? _group;
    private readonly IGroupStore _store;
    private readonly RecentFolders _recentFolders;
    private readonly IFolderPicker _picker;
    private readonly IFileSystem _files;
    private readonly Localizer _localizer;
    private readonly List<string> _folders;

    public GroupEditorViewModel(
        RepositoryGroup? group,
        IGroupStore store,
        RecentFolders recent,
        IFolderPicker picker,
        IFileSystem files,
        Localizer localizer)
    {
        ArgumentNullException.ThrowIfNull(recent);
        ArgumentNullException.ThrowIfNull(localizer);
        _group = group;
        _store = store;
        _recentFolders = recent;
        _picker = picker;
        _files = files;
        _localizer = localizer;
        _folders = [.. group?.Folders ?? []];
        IsNew = group is null;
        _name = group?.Name ?? string.Empty;
        _agentsRead = group?.AgentsRead ?? true;
        ShowFolders();
    }

    /// <summary>The group was stored; a new one is to be opened.</summary>
    public event EventHandler<RepositoryGroup>? Saved;

    /// <summary>The page was left without a change, or the group was deleted.</summary>
    public event EventHandler? Closed;

    /// <summary>The control with this AutomationId takes the keyboard focus: the one the developer used is gone or refused.</summary>
    public event EventHandler<string>? FocusRequested;

    public bool IsNew { get; }

    /// <summary>The name the group had when the page opened; null for a new one.</summary>
    public string? OriginalName => _group?.Name;

    /// <summary>True once the group was deleted here.</summary>
    public bool IsDeleted { get; private set; }

    /// <summary>True while the page holds something that leaving it would lose.</summary>
    public bool HasChanges => Name != (_group?.Name ?? string.Empty)
        || AgentsRead != (_group?.AgentsRead ?? true)
        || !_folders.SequenceEqual(_group?.Folders ?? [], StringComparer.Ordinal);

    /// <summary>The group's repositories in order.</summary>
    public ObservableCollection<GroupRepositoryItem> Repositories { get; } = [];

    /// <summary>The recent folders that are not in the group.</summary>
    public ObservableCollection<GroupRecentItem> Recent { get; } = [];

    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    private bool _agentsRead;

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

    /// <summary>Why the list of groups could not be written; null otherwise.</summary>
    [ObservableProperty]
    private string? _saveError;

    public string BackText => _localizer.Get("clone.back");

    public string TitleText => _localizer.Get(IsNew ? "group.new" : "group.edit");

    public string LeadText => _localizer.Get("group.lead");

    public string NameLabel => _localizer.Get("group.name");

    public string NameHint => _localizer.Get("group.nameHint");

    public string RepositoriesTitle => _localizer.Get("group.repos");

    public string RepositoriesHint => _localizer.Get("group.reposHint");

    public string RepositoriesEmptyText => _localizer.Get("group.none");

    public string MissingText => _localizer.Get("group.missing");

    public string LocateText => _localizer.Get("group.locate");

    public string RecentTitle => _localizer.Get("group.recent");

    public string RecentEmptyText => _localizer.Get(_recentFolders.Load().Count > 0 ? "group.recentEmpty" : "start.recentEmpty");

    public string PickText => _localizer.Get("group.pick");

    public string AgentsReadText => _localizer.Get("group.agentsRead");

    public string AgentsReadHint => _localizer.Get("group.agentsReadHint");

    public string SaveText => _localizer.Get(IsNew ? "group.create" : "group.save");

    public string CancelText => _localizer.Get("group.cancel");

    public string DeleteText => _localizer.Get("group.delete");

    /// <summary>Folders dropped from File Explorer; a file stands for its folder, as on the start screen.</summary>
    public void Drop(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        AddFolders([.. paths
            .Select(p => _files.DirectoryExists(p) || !_files.FileExists(p) ? p : Path.GetDirectoryName(p))
            .OfType<string>()]);
    }

    /// <summary>
    /// The name field was left: a clash shows at once, and so does a name that was taken away. A new group's field that
    /// was not filled in yet says nothing before <see cref="SaveCommand"/>.
    /// </summary>
    public void CheckName()
    {
        if (!IsNew || !string.IsNullOrWhiteSpace(Name))
        {
            NameError = FindNameError();
        }
    }

    [RelayCommand]
    private void Pick()
    {
        if (_picker.PickFolder(_localizer.Get("start.pickTitle")) is { Length: > 0 } folder)
        {
            AddFolders([folder]);
            FocusRequested?.Invoke(this, "GroupEditorPick");
        }
    }

    [RelayCommand]
    private void Save()
    {
        NameError = FindNameError();
        RepositoriesError = FindRepositoriesError();
        if (NameError is not null || RepositoriesError is not null)
        {
            FocusRequested?.Invoke(this, NameError is not null ? "GroupEditorName" : "GroupEditorPick");
            return;
        }

        var group = (_group ?? new RepositoryGroup(Guid.NewGuid().ToString("N"), string.Empty, [])) with
        {
            Name = Name.Trim(),
            Folders = [.. _folders],
            AgentsRead = AgentsRead,
        };
        if (TryStore(() => _store.Save(group)))
        {
            Saved?.Invoke(this, group);
        }
    }

    [RelayCommand]
    private void Cancel() => Closed?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void Delete()
    {
        if (_group is not null)
        {
            DeleteQuestion = _localizer.Format("group.deleteAsk", _group.Name);
            FocusRequested?.Invoke(this, "GroupEditorDeleteCancel");
        }
    }

    [RelayCommand]
    private void ConfirmDelete()
    {
        if (_group is not null && TryStore(() => _store.Delete(_group.Id)))
        {
            IsDeleted = true;
            Closed?.Invoke(this, EventArgs.Empty);
        }
    }

    [RelayCommand]
    private void CancelDelete()
    {
        DeleteQuestion = null;
        FocusRequested?.Invoke(this, "GroupEditorDelete");
    }

    /// <summary>Esc: takes the question before the deletion back, else leaves the page.</summary>
    [RelayCommand]
    private void Leave()
    {
        if (DeleteQuestion is not null)
        {
            CancelDelete();
        }
        else
        {
            Cancel();
        }
    }

    partial void OnNameChanged(string value) => NameError = null;

    private bool TryStore(Action write)
    {
        try
        {
            write();
            SaveError = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DeleteQuestion = null;
            SaveError = _localizer.Format("group.saveFailed", ex.Message);
            return false;
        }
    }

    private string? FindNameError()
    {
        var name = Name.Trim();
        if (name.Length == 0)
        {
            return _localizer.Get("group.nameEmpty");
        }

        return _store.Load().Any(g => g.Id != _group?.Id && string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase))
            ? _localizer.Format("group.nameTaken", name)
            : null;
    }

    private string? FindRepositoriesError() => _folders.Count < LeastRepositories
        ? _localizer.Format("group.tooFew", LeastRepositories - _folders.Count)
        : null;

    private void AddFolders(IReadOnlyList<string> folders)
    {
        var refused = new List<string>();
        foreach (var folder in folders.Select(Path.TrimEndingDirectorySeparator))
        {
            if (!IsRepository(folder))
            {
                refused.Add(RepositoryNames.Of(folder));
            }
            else if (!Holds(folder))
            {
                _folders.Add(folder);
            }
        }

        ShowRefused(refused);
        ShowFolders();
    }

    private void AddRecent(string folder, int index)
    {
        AddFolders([folder]);

        // The next folder of the list, so several can be added with Enter alone.
        FocusRequested?.Invoke(this, Recent.Count > 0 ? Recent[Math.Min(index, Recent.Count - 1)].AutomationId : "GroupEditorPick");
    }

    // The focus stays on the moved row; at the end of the list its button is off, so the other one takes it.
    private void Move(int from, int to)
    {
        (_folders[from], _folders[to]) = (_folders[to], _folders[from]);
        ShowFolders();
        var goesUp = to < from;
        var isAtEnd = goesUp ? to == 0 : to == _folders.Count - 1;
        FocusRequested?.Invoke(this, (goesUp != isAtEnd ? "GroupEditorUp" : "GroupEditorDown") + to);
    }

    private void Remove(int index)
    {
        _folders.RemoveAt(index);
        ShowFolders();
        FocusRequested?.Invoke(this, _folders.Count > 0 ? "GroupEditorRemove" + Math.Min(index, _folders.Count - 1) : "GroupEditorPick");
    }

    private void Locate(int index)
    {
        if (_picker.PickFolder(_localizer.Get("start.pickTitle")) is not { Length: > 0 } picked)
        {
            return;
        }

        var folder = Path.TrimEndingDirectorySeparator(picked);
        if (!IsRepository(folder))
        {
            ShowRefused([RepositoryNames.Of(folder)]);
            return;
        }

        // The folder is in the list already: the row that lost its folder is the same repository twice.
        if (Holds(folder))
        {
            Remove(index);
            return;
        }

        _folders[index] = folder;
        ShowRefused([]);
        ShowFolders();
        FocusRequested?.Invoke(this, (index > 0 ? "GroupEditorUp" : "GroupEditorDown") + index);
    }

    private void ShowRefused(IReadOnlyList<string> names) => PickError = names.Count > 0
        ? _localizer.Format("group.notRepository", string.Join(_localizer.Get("inbox.verify.separator"), names))
        : null;

    private bool Holds(string folder) => _folders.Contains(folder, StringComparer.OrdinalIgnoreCase);

    // A main checkout has a .git folder, a worktree or a submodule a .git file.
    private bool IsRepository(string folder)
    {
        var git = Path.Combine(folder, ".git");
        return _files.DirectoryExists(git) || _files.FileExists(git);
    }

    private void ShowFolders()
    {
        if (RepositoriesError is not null)
        {
            RepositoriesError = FindRepositoriesError();
        }

        Repositories.Clear();
        for (var i = 0; i < _folders.Count; i++)
        {
            var (index, last) = (i, _folders.Count - 1);
            var name = RepositoryNames.Of(_folders[i]);
            Repositories.Add(new GroupRepositoryItem(
                name,
                _folders[i],
                !_files.DirectoryExists(_folders[i]),
                new RelayCommand(() => Move(index, index - 1), () => index > 0),
                new RelayCommand(() => Move(index, index + 1), () => index < last),
                new RelayCommand(() => Remove(index)),
                new RelayCommand(() => Locate(index)))
            {
                Index = index,
                UpText = _localizer.Format("group.up", name),
                DownText = _localizer.Format("group.down", name),
                RemoveText = _localizer.Format("group.remove", name),
            });
        }

        // A folder that is no repository could only be refused, so it is not offered.
        var offered = _recentFolders.Load().Where(f => !Holds(Path.TrimEndingDirectorySeparator(f)) && IsRepository(f)).ToList();
        var keys = RepositoryNames.Keys(offered);
        Recent.Clear();
        for (var i = 0; i < offered.Count; i++)
        {
            var (index, folder) = (i, offered[i]);
            Recent.Add(new GroupRecentItem(RepositoryNames.Of(folder), folder, new RelayCommand(() => AddRecent(folder, index)))
            {
                Index = index,
                AutomationId = "GroupEditorAdd-" + keys[i],
            });
        }
    }
}

/// <summary>One repository in the editor.</summary>
public sealed record GroupRepositoryItem(
    string Name, string Path, bool IsMissing, IRelayCommand UpCommand, IRelayCommand DownCommand, IRelayCommand RemoveCommand, IRelayCommand LocateCommand)
{
    /// <summary>UI Automation names the row's list item by this.</summary>
    public override string ToString() => Name;

    /// <summary>The place in the list, for the AutomationIds.</summary>
    public int Index { get; init; }

    public int Number => Index + 1;

    public string UpText { get; init; } = string.Empty;

    public string DownText { get; init; } = string.Empty;

    public string RemoveText { get; init; } = string.Empty;
}

/// <summary>A recent folder that can be added.</summary>
public sealed record GroupRecentItem(string Name, string Path, IRelayCommand AddCommand)
{
    /// <summary>UI Automation names the row's list item by this.</summary>
    public override string ToString() => Name;

    public int Index { get; init; }

    public string AutomationId { get; init; } = string.Empty;
}
