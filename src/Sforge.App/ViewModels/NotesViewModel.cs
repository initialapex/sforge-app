using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Notes;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>The grouping views of the Notes page (notes-views).</summary>
public enum NotesTab
{
    /// <summary>依類別, the default.</summary>
    Category,

    /// <summary>依專案.</summary>
    Project,

    /// <summary>依時間: 今天, 昨天, 7 天內, 更早.</summary>
    Time,

    /// <summary>依狀態: 未完成, 已完成.</summary>
    Status,
}

/// <summary>A category in the row's drop-down: the value and its localized name.</summary>
public sealed record CategoryOption(NoteCategory Value, string Name);

/// <summary>
/// One group of the selected tab. <see cref="Key"/> is the category key (confirm, todo, ...), the project name, the
/// time key (today, yesterday, week, older) or the status key (open, done). In 依專案 a project group holds its
/// categories as <see cref="Subgroups"/> and no <see cref="Rows"/>; every other group holds rows only.
/// </summary>
public sealed record NoteGroupViewModel(
    string Key,
    string Title,
    int Count,
    IReadOnlyList<NoteGroupViewModel> Subgroups,
    IReadOnlyList<NoteRowViewModel> Rows);

/// <summary>
/// One note on the page. Setting <see cref="Category"/> or <see cref="IsDone"/>, <see cref="MoveToProjectCommand"/>, and
/// <see cref="DeleteCommand"/> change the note in the store at once; all of them are disabled while it is pending.
/// </summary>
public sealed partial class NoteRowViewModel : ObservableObject
{
    internal NoteRowViewModel(Note note, string project)
    {
        ArgumentNullException.ThrowIfNull(note);
        Id = note.Id;
        Project = project;
        Note = note;
    }

    public string Id { get; }

    public Note Note { get; }

    /// <summary>The project the note is in (Unsorted for none).</summary>
    public string Project { get; }

    /// <summary>The tidied sentence, or the original before sorting.</summary>
    public string Text => throw new NotImplementedException();

    /// <summary>原文：&lt;original&gt; when the note was tidied; null otherwise.</summary>
    public string? OriginalText => throw new NotImplementedException();

    /// <summary>The relative time: of creation, or 完成於 … for a done note.</summary>
    public string TimeText => throw new NotImplementedException();

    public bool IsPending => Note.Pending;

    /// <summary>False while pending: the checkbox, both drop-downs, and delete are disabled.</summary>
    public bool CanEdit => !Note.Pending;

    /// <summary>The project's display name (未分類 for Unsorted).</summary>
    public string ProjectName => throw new NotImplementedException();

    /// <summary>The note's category; setting it moves the note.</summary>
    public NoteCategory Category
    {
        get => Note.Category;
        set => throw new NotImplementedException();
    }

    /// <summary>Whether the note is done; setting it checks or unchecks it.</summary>
    public bool IsDone
    {
        get => Note.IsDone;
        set => throw new NotImplementedException();
    }

    /// <summary>專案名稱不能有 … after a name a project cannot have; null otherwise.</summary>
    [ObservableProperty]
    private string? _projectError;

    /// <summary>Moves the note to the named project (an existing one or a new name).</summary>
    [RelayCommand]
    private void MoveToProject(string name) => throw new NotImplementedException();

    [RelayCommand]
    private void Delete() => throw new NotImplementedException();
}

/// <summary>
/// The Notes page (筆記): the notes grouped by the selected tab, a search over every tab, done notes in a last collapsed
/// group, and the edits of each note. It follows the store: a sort that ends in the background shows without any action.
/// </summary>
public sealed partial class NotesViewModel : ObservableObject
{
    public NotesViewModel(
        INoteStore store,
        Localizer localizer,
        TimeProvider time,
        INotificationService notifications,
        IFolderOpener folders)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(localizer);
        _ = (time, notifications, folders);
        throw new NotImplementedException();
    }

    public string Title => throw new NotImplementedException();

    /// <summary>The number of open notes; "&lt;shown&gt; / &lt;open&gt;" while a search filters them.</summary>
    [ObservableProperty]
    private string _countText = string.Empty;

    [ObservableProperty]
    private NotesTab _selectedTab = NotesTab.Category;

    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>The groups of the selected tab, in order; done notes are not among them except in 依狀態.</summary>
    public ObservableCollection<NoteGroupViewModel> Groups { get; } = [];

    /// <summary>The last group 已完成 N 則 of 依類別, 依專案 and 依時間; null in 依狀態 or when no done note is shown.</summary>
    [ObservableProperty]
    private NoteGroupViewModel? _doneGroup;

    /// <summary>Whether the done group is open; a search opens it.</summary>
    [ObservableProperty]
    private bool _isDoneExpanded;

    /// <summary>No notes at all: the search box and the tabs hide.</summary>
    [ObservableProperty]
    private bool _isEmpty;

    /// <summary>The search matches nothing.</summary>
    [ObservableProperty]
    private bool _hasNoResults;

    /// <summary>The categories of the rows' drop-down, in the fixed order.</summary>
    public IReadOnlyList<CategoryOption> Categories => throw new NotImplementedException();

    /// <summary>The projects of the rows' drop-down: Unsorted first, then the others.</summary>
    public IReadOnlyList<string> ProjectNames => throw new NotImplementedException();

    /// <summary>True when shown full-window from the start screen: ‹ 返回 shows.</summary>
    [ObservableProperty]
    private bool _canGoBack;

    public event EventHandler? BackRequested;

    /// <summary>Reads the store again and rebuilds the groups.</summary>
    public void Refresh() => throw new NotImplementedException();

    [RelayCommand]
    private void Back() => BackRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void OpenFolder() => throw new NotImplementedException();

    [RelayCommand]
    private void ClearSearch() => throw new NotImplementedException();
}
