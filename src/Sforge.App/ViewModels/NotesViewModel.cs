using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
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
public sealed record CategoryOption(NoteCategory Value, string Name)
{
    // The drop-down's value as UI Automation reads it.
    public override string ToString() => Name;
}

/// <summary>
/// One group of the selected tab. <see cref="Key"/> is the category key (confirm, todo, ...), the project's file name
/// without .md, the time key (today, yesterday, week, older) or the status key (open, done). In 依專案 a project group
/// holds its categories as <see cref="Subgroups"/> and no <see cref="Rows"/>; every other group holds rows only.
/// </summary>
public sealed record NoteGroupViewModel(
    string Key,
    string Title,
    int Count,
    IReadOnlyList<NoteGroupViewModel> Subgroups,
    IReadOnlyList<NoteRowViewModel> Rows)
{
    /// <summary>The key of the project group a subgroup belongs to (NoteSubgroup-{project}-{category}); null otherwise.</summary>
    public string? ParentKey { get; init; }

    public bool HasSubgroups => Subgroups.Count > 0;
}

/// <summary>
/// One note on the page. Setting <see cref="Category"/> or <see cref="IsDone"/>, <see cref="MoveToProjectCommand"/>, and
/// <see cref="DeleteCommand"/> change the note in the store at once; all of them are disabled while it is pending.
/// </summary>
public sealed partial class NoteRowViewModel : ObservableObject
{
    private readonly NotesViewModel _page;
    private readonly Localizer _localizer;

    internal NoteRowViewModel(Note note, string project, NotesViewModel page, Localizer localizer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(note);
        _page = page;
        _localizer = localizer;
        Id = note.Id;
        Project = project;
        Note = note;
        TimeText = note.Done is { } done
            ? localizer.Format("notes.done.time", WorkspacesViewModel.Ago(localizer, time, done))
            : WorkspacesViewModel.Ago(localizer, time, note.Created);
        TimeToolTip = note.Done is { } at
            ? localizer.Format("notes.time.tooltipDone", Full(note.Created, time), Full(at, time))
            : localizer.Format("notes.time.tooltip", Full(note.Created, time));
    }

    public string Id { get; }

    public Note Note { get; }

    /// <summary>The project the note is in (Unsorted for none).</summary>
    public string Project { get; }

    /// <summary>The tidied sentence, or the original before sorting.</summary>
    public string Text => Note.Shown;

    /// <summary>原文：&lt;original&gt; when the note was tidied; null otherwise.</summary>
    public string? OriginalText => Note.Text is null ? null : _localizer.Format("notes.original", Note.Original);

    /// <summary>The relative time: of creation, or 完成於 … for a done note.</summary>
    public string TimeText { get; }

    /// <summary>The full creation time, and the done time of a done note.</summary>
    public string TimeToolTip { get; }

    public bool IsPending => Note.Pending;

    /// <summary>False while pending: the checkbox, both drop-downs, and delete are disabled.</summary>
    public bool CanEdit => !Note.Pending;

    /// <summary>整理中…, shown while pending.</summary>
    public string PendingText => _localizer.Get("notes.pending");

    /// <summary>The tooltip of the disabled controls while pending; null otherwise.</summary>
    public string? LockedText => Note.Pending ? _localizer.Get("notes.pending.locked") : null;

    /// <summary>The project's display name (未分類 for Unsorted).</summary>
    public string ProjectName => _page.DisplayName(Project);

    /// <summary>專案：&lt;name&gt;, the name of the project drop-down.</summary>
    public string ProjectLabel => _localizer.Format("notes.project", ProjectName);

    /// <summary>類別：&lt;name&gt;, the name of the category drop-down.</summary>
    public string CategoryLabel => _localizer.Format("notes.category", _page.CategoryName(Category));

    /// <summary>標記完成 or 標回未完成, the name of the checkbox.</summary>
    public string DoneLabel => _localizer.Get(Note.IsDone ? "notes.done.unmark" : "notes.done.mark");

    public string DeleteText => _localizer.Get("notes.delete");

    public string ProjectHint => _localizer.Get("notes.projectHint");

    public IReadOnlyList<CategoryOption> Categories => _page.Categories;

    public IReadOnlyList<string> ProjectNames => _page.ProjectNames;

    /// <summary>The note's category; setting it moves the note.</summary>
    public NoteCategory Category
    {
        get => Note.Category;
        set
        {
            if (value != Note.Category && CanEdit)
            {
                _page.Move(this, Project, value);
            }
        }
    }

    /// <summary>Whether the note is done; setting it checks or unchecks it.</summary>
    public bool IsDone
    {
        get => Note.IsDone;
        set
        {
            if (value != Note.IsDone && CanEdit)
            {
                _page.SetDone(this, value);
            }
        }
    }

    /// <summary>專案名稱不能有 … after a name a project cannot have; null otherwise.</summary>
    [ObservableProperty]
    private string? _projectError;

    /// <summary>Moves the note to the named project (an existing one or a new name).</summary>
    [RelayCommand]
    private void MoveToProject(string name)
    {
        name = name?.Trim() ?? string.Empty;
        if (name.Length == 0 || !CanEdit)
        {
            return;
        }

        if (NoteMarkdown.InvalidCharactersIn(name) is { } invalid)
        {
            ProjectError = _localizer.Format("notes.projectInvalid", invalid);
            return;
        }

        ProjectError = null;
        var project = _page.ProjectOf(name);
        if (!string.Equals(project, Project, StringComparison.Ordinal))
        {
            _page.Move(this, project, Category);
        }
    }

    [RelayCommand]
    private void Delete()
    {
        if (CanEdit)
        {
            _page.Delete(this);
        }
    }

    private static string Full(DateTimeOffset at, TimeProvider time) =>
        TimeZoneInfo.ConvertTime(at, time.LocalTimeZone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}

/// <summary>
/// The Notes page (筆記): the notes grouped by the selected tab, a search over every tab, done notes in a last collapsed
/// group, and the edits of each note. It follows the store: a sort that ends in the background shows without any action.
/// </summary>
public sealed partial class NotesViewModel : ObservableObject
{
    private readonly INoteStore _store;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;
    private readonly INotificationService _notifications;
    private readonly IFolderOpener _folders;

    // The thread the page lives on: the store may change on another one (the sorter), and the groups follow there.
    private readonly SynchronizationContext? _context;
    private readonly int _thread = Environment.CurrentManagedThreadId;

    private IReadOnlyList<NoteProject> _projects = [];

    // The done group's open state the developer chose, kept for the run; a search opens it without changing this.
    private bool _doneExpandedByDeveloper;
    private bool _applyingSearch;

    public NotesViewModel(
        INoteStore store,
        Localizer localizer,
        TimeProvider time,
        INotificationService notifications,
        IFolderOpener folders)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(localizer);
        _store = store;
        _localizer = localizer;
        _time = time;
        _notifications = notifications;
        _folders = folders;
        _context = SynchronizationContext.Current;
        Categories = [.. NoteCategories.All.Select(c => new CategoryOption(c, CategoryName(c)))];
        store.Changed += OnStoreChanged;
    }

    public string Title => _localizer.Get("nav.notes");

    public string LeadText => _localizer.Get("notes.lead");

    public string BackText => _localizer.Get("notes.back");

    public string OpenFolderText => _localizer.Get("notes.openFolder");

    public string EmptyText => _localizer.Get("notes.empty");

    public string AllDoneText => _localizer.Get("notes.allDone");

    public string SearchPlaceholder => _localizer.Get("notes.search.placeholder");

    public string ClearSearchText => _localizer.Get("notes.search.clear");

    public string CategoryTabText => _localizer.Get("notes.tab.category");

    public string ProjectTabText => _localizer.Get("notes.tab.project");

    public string TimeTabText => _localizer.Get("notes.tab.time");

    public string StatusTabText => _localizer.Get("notes.tab.status");

    /// <summary>沒有符合「…」的筆記。</summary>
    public string NoResultsText => _localizer.Format("notes.noResults", SearchText.Trim());

    /// <summary>The number of open notes; "&lt;shown&gt; / &lt;open&gt;" while a search filters them.</summary>
    [ObservableProperty]
    private string _countText = string.Empty;

    [ObservableProperty]
    private NotesTab _selectedTab = NotesTab.Category;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoResultsText))]
    [NotifyPropertyChangedFor(nameof(IsSearching))]
    private string _searchText = string.Empty;

    public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);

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

    /// <summary>Every note is done (and no search filters them): 所有筆記都完成了。</summary>
    [ObservableProperty]
    private bool _isAllDone;

    /// <summary>無法讀取筆記：… when the files could not be read; null otherwise.</summary>
    [ObservableProperty]
    private string? _errorText;

    /// <summary>The categories of the rows' drop-down, in the fixed order.</summary>
    public IReadOnlyList<CategoryOption> Categories { get; }

    /// <summary>The projects of the rows' drop-down: Unsorted first, then the others.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _projectNames = [];

    /// <summary>True when shown full-window from the start screen: ‹ 返回 shows.</summary>
    [ObservableProperty]
    private bool _canGoBack;

    public event EventHandler? BackRequested;

    /// <summary>Reads the store again and rebuilds the groups.</summary>
    public void Refresh()
    {
        try
        {
            _projects = _store.Load();
            ErrorText = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _projects = [];
            ErrorText = _localizer.Format("notes.error", e.Message);
        }

        ProjectNames =
        [
            DisplayName(NoteProject.UnsortedName),
            .. _projects.Where(p => !p.IsUnsorted).Select(p => p.Name).Order(StringComparer.CurrentCultureIgnoreCase),
        ];
        Rebuild();
    }

    /// <summary>The name the page shows for a project: 未分類 for Unsorted.</summary>
    internal string DisplayName(string project) =>
        string.Equals(project, NoteProject.UnsortedName, StringComparison.OrdinalIgnoreCase) ? _localizer.Get("notes.project.unsorted") : project;

    /// <summary>The project a typed or picked name means: 未分類 (any case) is Unsorted.</summary>
    internal string ProjectOf(string name) =>
        string.Equals(name, DisplayName(NoteProject.UnsortedName), StringComparison.CurrentCultureIgnoreCase) ? NoteProject.UnsortedName : name;

    internal string CategoryName(NoteCategory category) => _localizer.Get("notes.category." + NoteCategories.Key(category));

    internal void Move(NoteRowViewModel row, string project, NoteCategory category)
    {
        var (oldProject, oldCategory) = (row.Project, row.Category);
        if (Change(() => _store.Move(row.Id, project, category)))
        {
            _notifications.Show(
                _localizer.Format("notes.moved", DisplayName(project), CategoryName(category)),
                _localizer.Get("notes.undo"),
                () => Change(() => _store.Move(row.Id, oldProject, oldCategory)));
        }
    }

    internal void SetDone(NoteRowViewModel row, bool done)
    {
        if (Change(() => _store.SetDone(row.Id, done)))
        {
            _notifications.Show(
                _localizer.Get(done ? "notes.done.marked" : "notes.done.unmarked"),
                _localizer.Get("notes.undo"),
                () => Change(() => _store.SetDone(row.Id, !done)));
        }
    }

    internal void Delete(NoteRowViewModel row)
    {
        NoteLocation? location = null;
        if (Change(() => location = _store.Delete(row.Id)) && location is { } deleted)
        {
            _notifications.Show(_localizer.Get("notes.deleted"), _localizer.Get("notes.undo"), () => Change(() => _store.Restore(deleted)));
        }
    }

    [RelayCommand]
    private void Back() => BackRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void OpenFolder()
    {
        try
        {
            // The store creates the folder with the first note; File Explorer needs it before that.
            Directory.CreateDirectory(_store.Folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // File Explorer says itself that the folder is missing.
        }

        _folders.Open(_store.Folder);
    }

    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    partial void OnSelectedTabChanged(NotesTab value) => Rebuild();

    partial void OnSearchTextChanged(string value)
    {
        // A search may find a done note: the done group opens while it filters, and goes back to the developer's
        // choice when the search is cleared.
        _applyingSearch = true;
        try
        {
            IsDoneExpanded = IsSearching || _doneExpandedByDeveloper;
        }
        finally
        {
            _applyingSearch = false;
        }

        Rebuild();
    }

    partial void OnIsDoneExpandedChanged(bool value)
    {
        if (!_applyingSearch && !IsSearching)
        {
            _doneExpandedByDeveloper = value;
        }
    }

    // Runs a change of the store; a failed write says why and shows the files as they are. The store's Changed
    // rebuilds the page after a change that worked.
    private bool Change(Action change)
    {
        try
        {
            change();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _notifications.Show(_localizer.Format("notes.changeFailed", e.Message));
            Refresh();
            return false;
        }
    }

    private void OnStoreChanged(object? sender, EventArgs e)
    {
        // On the page's thread (a change of the page itself, or no context as in tests) at once; from another thread
        // (the sorter changes the store on the thread pool) through the page's context.
        if (_context is null || Environment.CurrentManagedThreadId == _thread)
        {
            Refresh();
        }
        else
        {
            _context.Post(_ => Refresh(), null);
        }
    }

    private void Rebuild()
    {
        var words = SearchText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var all = _projects.SelectMany(p => p.Notes.Select(n => (Project: p.Name, Note: n))).ToList();
        var shown = all.Where(n => Matches(n.Project, n.Note, words)).Select(n => new NoteRowViewModel(n.Note, n.Project, this, _localizer, _time)).ToList();
        var open = shown.Where(r => !r.IsDone).ToList();
        var done = shown.Where(r => r.IsDone).OrderByDescending(r => r.Note.Done).ToList();
        var openTotal = all.Count(n => !n.Note.IsDone);

        IsEmpty = all.Count == 0;
        HasNoResults = words.Length > 0 && shown.Count == 0;
        IsAllDone = words.Length == 0 && all.Count > 0 && openTotal == 0;
        CountText = words.Length > 0
            ? _localizer.Format("notes.countFiltered", open.Count, openTotal)
            : openTotal.ToString(CultureInfo.CurrentCulture);

        IEnumerable<NoteGroupViewModel> groups = SelectedTab switch
        {
            NotesTab.Project => ByProject(open),
            NotesTab.Time => ByTime(open),
            NotesTab.Status => ByStatus(open, done),
            _ => ByCategory(open, null),
        };

        Groups.Clear();
        foreach (var group in groups)
        {
            Groups.Add(group);
        }

        DoneGroup = SelectedTab != NotesTab.Status && done.Count > 0
            ? new NoteGroupViewModel("done", _localizer.Format("notes.doneGroup", done.Count), done.Count, [], done)
            : null;
    }

    // Every word in the tidied text, the original, or the project's name or display name, any case.
    private bool Matches(string project, Note note, string[] words)
    {
        if (words.Length == 0)
        {
            return true;
        }

        var haystack = string.Join('\n', note.Text ?? string.Empty, note.Original, project, DisplayName(project));
        return words.All(w => haystack.Contains(w, StringComparison.CurrentCultureIgnoreCase));
    }

    private static List<NoteRowViewModel> NewestFirst(IEnumerable<NoteRowViewModel> rows) => [.. rows.OrderByDescending(r => r.Note.Created)];

    // The non-empty categories in the fixed order, newest first in each.
    private IEnumerable<NoteGroupViewModel> ByCategory(List<NoteRowViewModel> rows, string? parentKey) =>
        from category in NoteCategories.All
        let inCategory = NewestFirst(rows.Where(r => r.Category == category))
        where inCategory.Count > 0
        select new NoteGroupViewModel(NoteCategories.Key(category), CategoryName(category), inCategory.Count, [], inCategory) { ParentKey = parentKey };

    // Unsorted first, then the projects by their latest note, each with its categories.
    private IEnumerable<NoteGroupViewModel> ByProject(List<NoteRowViewModel> rows) =>
        from project in rows.GroupBy(r => r.Project, StringComparer.OrdinalIgnoreCase)
        orderby !NoteProject.UnsortedName.Equals(project.Key, StringComparison.OrdinalIgnoreCase), project.Max(r => r.Note.Created) descending
        let key = Path.GetFileNameWithoutExtension(NoteMarkdown.FileNameOf(project.Key))
        select new NoteGroupViewModel(key, DisplayName(project.Key), project.Count(), [.. ByCategory([.. project], key)], []);

    // 今天, 昨天, 7 天內 (2 to 6 days ago), 更早, by the local creation date.
    private IEnumerable<NoteGroupViewModel> ByTime(List<NoteRowViewModel> rows)
    {
        var today = TimeZoneInfo.ConvertTime(_time.GetUtcNow(), _time.LocalTimeZone).Date;
        string KeyOf(NoteRowViewModel row) => (today - TimeZoneInfo.ConvertTime(row.Note.Created, _time.LocalTimeZone).Date).Days switch
        {
            <= 0 => "today",
            1 => "yesterday",
            < 7 => "week",
            _ => "older",
        };

        return
            from key in new[] { "today", "yesterday", "week", "older" }
            let inGroup = NewestFirst(rows.Where(r => KeyOf(r) == key))
            where inGroup.Count > 0
            select new NoteGroupViewModel(key, _localizer.Get("notes.time." + key), inGroup.Count, [], inGroup);
    }

    // 未完成 with the pending notes first, then 已完成 by done time.
    private IEnumerable<NoteGroupViewModel> ByStatus(List<NoteRowViewModel> open, List<NoteRowViewModel> done)
    {
        if (open.Count > 0)
        {
            List<NoteRowViewModel> rows = [.. open.OrderByDescending(r => r.IsPending).ThenByDescending(r => r.Note.Created)];
            yield return new NoteGroupViewModel("open", _localizer.Get("notes.status.open"), rows.Count, [], rows);
        }

        if (done.Count > 0)
        {
            yield return new NoteGroupViewModel("done", _localizer.Get("notes.status.done"), done.Count, [], done);
        }
    }
}
