using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Groups;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Setup;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The start screen (APP-18): open a folder with the button or by dropping it, open a repository group, or pick a recent
/// folder; a line at the bottom tells how this computer looks. Choosing a folder raises <see cref="FolderChosen"/>,
/// choosing a group <see cref="GroupChosen"/>.
/// </summary>
public partial class StartViewModel : ObservableObject
{
    private readonly RecentFolders _recent;
    private readonly ISforgeService _sforge;
    private readonly IFolderPicker _picker;
    private readonly IFileSystem _files;
    private readonly Localizer _localizer;
    private readonly string _machineFolder;
    private readonly IGroupStore? _groups;

    public StartViewModel(
        RecentFolders recent,
        ISforgeService sforge,
        IFolderPicker picker,
        IFileSystem files,
        Localizer localizer,
        string machineFolder,
        IGroupStore? groups = null)
    {
        _recent = recent;
        _sforge = sforge;
        _picker = picker;
        _files = files;
        _localizer = localizer;
        _machineFolder = machineFolder;
        _groups = groups;
        TitleText = localizer.Get("start.title");
        LeadText = localizer.Get("start.lead");
        OpenFolderText = localizer.Get("start.openFolder");
        DropText = localizer.Get("start.drop");
        RecentTitle = localizer.Get("start.recent");
        RecentEmptyText = localizer.Get("start.recentEmpty");
        MachineStatus = localizer.Get("start.machineChecking");
        GroupsTitle = localizer.Get("start.groups");
        NewGroupText = localizer.Get("start.groupNew");
        GroupsEmptyText = localizer.Get("start.groupsEmpty");
    }

    /// <summary>The stored repository groups, in order.</summary>
    public ObservableCollection<StartGroupItem> Groups { get; } = [];

    /// <summary>What a group is for; shown while there is none.</summary>
    public string GroupsEmptyText { get; }

    public string GroupsTitle { get; }

    public string NewGroupText { get; }

    /// <summary>A group was chosen to open.</summary>
    public event EventHandler<RepositoryGroup>? GroupChosen;

    /// <summary>A group is to be changed, or a new one made (null).</summary>
    public event EventHandler<RepositoryGroup?>? GroupEditRequested;

    [RelayCommand]
    private void NewGroup() => GroupEditRequested?.Invoke(this, null);

    public event EventHandler<string>? FolderChosen;

    /// <summary>"從 remote clone…" was pressed: the window shows the clone page.</summary>
    public event EventHandler? CloneRequested;

    public string CloneText => _localizer.Get("start.clone");

    /// <summary>"筆記" was pressed: the window shows the Notes page full-window (notes-from-start).</summary>
    public event EventHandler? NotesRequested;

    public string NotesText => _localizer.Get("start.notes");

    public string TitleText { get; }

    public string LeadText { get; }

    public string OpenFolderText { get; }

    public string DropText { get; }

    public string RecentTitle { get; }

    public string RecentEmptyText { get; }

    public ObservableCollection<RecentFolderItem> Recent { get; } = [];

    [ObservableProperty]
    private string _machineStatus = string.Empty;

    [ObservableProperty]
    private bool _machineStatusIsWarning;

    /// <summary>Fills the lists and the machine line; the badges and the line arrive as their CLI calls end.</summary>
    public async Task LoadAsync()
    {
        LoadGroups();
        Recent.Clear();
        var folders = _recent.Load();
        for (var i = 0; i < folders.Count; i++)
        {
            var folder = folders[i];
            Recent.Add(new RecentFolderItem(RepositoryNames.Of(folder), folder, "StartRecent" + i, new RelayCommand(() => Choose(folder))));
        }

        await Task.WhenAll([LoadMachineAsync(), .. Recent.Select(LoadBadgeAsync)]).ConfigureAwait(true);
    }

    /// <summary>A drop from File Explorer: the first folder, or the folder of the first file.</summary>
    public void Drop(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        foreach (var path in paths)
        {
            if (_files.DirectoryExists(path))
            {
                Choose(path);
                return;
            }

            if (_files.FileExists(path) && Path.GetDirectoryName(path) is { Length: > 0 } parent)
            {
                Choose(parent);
                return;
            }
        }
    }

    [RelayCommand]
    private void OpenFolder()
    {
        if (_picker.PickFolder(_localizer.Get("start.pickTitle")) is { Length: > 0 } folder)
        {
            Choose(folder);
        }
    }

    [RelayCommand]
    private void Clone() => CloneRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ShowNotes() => NotesRequested?.Invoke(this, EventArgs.Empty);

    private void LoadGroups()
    {
        Groups.Clear();
        foreach (var group in _groups?.Load() ?? [])
        {
            var missing = group.Folders.Count(f => !_files.DirectoryExists(f));
            Groups.Add(new StartGroupItem(
                group.Name,
                string.Join(" · ", RepositoryNames.Keys(group.Folders)),
                _localizer.Format("start.groupRepos", group.Folders.Count),
                missing > 0 ? _localizer.Format("start.groupMissing", missing) : null,
                new RelayCommand(() => GroupChosen?.Invoke(this, group)),
                new RelayCommand(() => GroupEditRequested?.Invoke(this, group)))
            {
                Index = Groups.Count,
                EditText = _localizer.Format("start.groupEdit", group.Name),
            });
        }
    }

    private void Choose(string folder) => FolderChosen?.Invoke(this, folder);

    private async Task LoadBadgeAsync(RecentFolderItem item)
    {
        FolderBadge badge;
        try
        {
            badge = await _sforge.DescribeAsync(item.Path).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A badge is a hint; a folder that cannot be described shows none.
            return;
        }

        item.Badge = badge switch
        {
            { SetUp: false } => _localizer.Get("start.notSetUp"),
            { Workshops: null } => string.Empty,
            { Workshops: 0 } => _localizer.Get("start.noWorkshops"),
            { Workshops: { } count } => _localizer.Format("start.workshops", count),
        };
    }

    private async Task LoadMachineAsync()
    {
        CheckOutcome outcome;
        try
        {
            outcome = await _sforge.CheckAsync(_machineFolder).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            outcome = new CheckOutcome(null, CheckProblem.CliFailed, null, [], ex.Message);
        }

        if (outcome.Report is null)
        {
            MachineStatus = DoctorTexts.CliError(_localizer, outcome);
            MachineStatusIsWarning = true;
            return;
        }

        // The machine check runs on a folder that is not a repository, so an item that waits for a repository item
        // (the gh or glab login waits for git-repo to know the platform) cannot be judged here: leave it out.
        var repoItems = outcome.Report.Items.Where(i => i.Group == DoctorGroup.Repo).Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        var machine = outcome.Report.Items.Where(i => i.Group == DoctorGroup.Machine).ToList();
        var problems = machine.Count(i => i.Status != DoctorStatus.Ok
            && !(i.Status == DoctorStatus.Wait && i.WaitsFor.Any(repoItems.Contains)));
        if (problems > 0)
        {
            MachineStatus = _localizer.Format("start.machineProblems", problems);
            MachineStatusIsWarning = true;
            return;
        }

        MachineStatus = _localizer.Format("start.machineOk", Version(machine, "claude"), Version(machine, "plugin"), Version(machine, "git"));
        MachineStatusIsWarning = false;
    }

    private static string Version(IEnumerable<DoctorItem> items, string id) =>
        items.FirstOrDefault(i => i.Id == id) is { } item ? DoctorTexts.Fact(item, "version") ?? "?" : "?";
}

/// <summary>One repository group of the start screen; <see cref="MissingText"/> is null when every folder exists.</summary>
public sealed record StartGroupItem(string Name, string RepositoriesText, string CountText, string? MissingText, IRelayCommand OpenCommand, IRelayCommand EditCommand)
{
    /// <summary>UI Automation names the row's list item by this.</summary>
    public override string ToString() => Name;

    /// <summary>The place in the list, for the AutomationIds.</summary>
    public int Index { get; init; }

    /// <summary>The tooltip and name of the edit button: 編輯「X」.</summary>
    public string EditText { get; init; } = string.Empty;

    /// <summary>What a screen reader says of the row.</summary>
    public string AccessibleName => Name + ", " + RepositoriesText;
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
