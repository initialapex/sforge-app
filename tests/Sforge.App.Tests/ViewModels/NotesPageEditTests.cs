using Sforge.App.Core.Localization;
using Sforge.App.Core.Notes;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.NotesFolder;

namespace Sforge.App.Tests.ViewModels;

/// <summary>Checking, moving and deleting a note on the Notes page (notes-page.done, notes-page.edit, notes-page.pending).</summary>
public sealed class NotesPageEditTests : IDisposable
{
    private const string Amy = "Ask Amy for the release date";

    private static readonly DateTimeOffset Created = Local(12, 15, 13, 0);
    private static readonly DateTimeOffset Now = Local(12, 15, 14, 0);

    private readonly NotesFolder _notes = new(Created);
    private readonly FakeSnackbar _snackbar = new();
    private readonly string _id;

    // An open sorted note in sforge-app, To do.
    public NotesPageEditTests()
    {
        _id = _notes.Sorted(Created, "問 amy release 日期", "sforge-app", NoteCategory.ToDo, Amy);
        _notes.Time.SetUtcNow(Now);
    }

    public void Dispose() => _notes.Dispose();

    private NotesViewModel Create()
    {
        var page = new NotesViewModel(_notes.Store, new Localizer(AppLocale.TraditionalChinese), _notes.Time, _snackbar, new FakeFolderOpener());
        page.Refresh();
        return page;
    }

    private (string Project, Note Note) Stored(string id) => _notes.Find(id) ?? throw new InvalidOperationException($"{id} is gone.");

    private static bool InGroups(NotesViewModel page, string id) =>
        page.Groups.SelectMany(NotesPage.RowsOf).Any(r => r.Id == id);

    private static bool InDoneGroup(NotesViewModel page, string id) =>
        page.DoneGroup is not null && NotesPage.RowsOf(page.DoneGroup).Any(r => r.Id == id);

    // ---- notes-page.done ----

    [Fact]
    [Trait("AC", "notes-page.done")]
    public void Check_WritesADoneItemWithTheDoneTime()
    {
        var page = Create();

        NotesPage.Row(page, _id).IsDone = true;

        var lines = _notes.Lines("sforge-app.md");
        Assert.Contains(lines, l => l.StartsWith("- [x] ", StringComparison.Ordinal) && l.Contains(Amy, StringComparison.Ordinal));
        Assert.Equal(Now, Stored(_id).Note.Done);
    }

    [Fact]
    [Trait("AC", "notes-page.done")]
    public void Check_MovesTheNoteToDone_AndOffersUndo()
    {
        var page = Create();

        NotesPage.Row(page, _id).IsDone = true;

        Assert.False(InGroups(page, _id));
        Assert.True(InDoneGroup(page, _id));
        Assert.Contains(_snackbar.WithAction, m => m.Message == "已標記完成" && m.ActionText == "復原");
    }

    [Fact]
    [Trait("AC", "notes-page.done")]
    public void Check_Undo_MakesItOpenAgain()
    {
        var page = Create();
        NotesPage.Row(page, _id).IsDone = true;

        _snackbar.Press("已標記完成");

        Assert.Null(Stored(_id).Note.Done);
        Assert.Contains(_id, NotesPage.Ids(NotesPage.Group(page, "待辦").Rows));
        Assert.False(InDoneGroup(page, _id));
    }

    [Fact]
    [Trait("AC", "notes-page.done")]
    public void Uncheck_ADoneNote_IsOpenAgainInItsCategory()
    {
        _notes.Store.SetDone(_id, true);
        var page = Create();
        Assert.True(InDoneGroup(page, _id));

        NotesPage.Row(page, _id).IsDone = false;

        Assert.Null(Stored(_id).Note.Done);
        Assert.Contains(_id, NotesPage.Ids(NotesPage.Group(page, "待辦").Rows));
        Assert.False(InDoneGroup(page, _id));
    }

    // ---- notes-page.edit ----

    [Fact]
    [Trait("AC", "notes-page.edit")]
    public void Category_Bug_MovesIt_SaysWhere_AndShowsItUnderBug()
    {
        var page = Create();

        NotesPage.Row(page, _id).Category = NoteCategory.Bug;

        Assert.Equal(("sforge-app", NoteCategory.Bug), (Stored(_id).Project, Stored(_id).Note.Category));
        Assert.Contains("已移到 sforge-app · Bug", _snackbar.Messages);
        Assert.Contains(_id, NotesPage.Ids(NotesPage.Group(page, "Bug").Rows));
        Assert.DoesNotContain(page.Groups, g => g.Title == "待辦");
    }

    [Fact]
    [Trait("AC", "notes-page.edit")]
    public void Project_TypedANewName_MovesItToThatNewProject()
    {
        var page = Create();

        NotesPage.Row(page, _id).MoveToProjectCommand.Execute("家裡");

        var (project, note) = Stored(_id);
        Assert.Equal("家裡", project);
        Assert.Equal(NoteCategory.ToDo, note.Category);
        Assert.Contains("家裡", page.ProjectNames);
        Assert.Equal("家裡", NotesPage.Row(page, _id).Project);
    }

    [Fact]
    [Trait("AC", "notes-page.edit")]
    public void Project_WithASlash_MovesNothing_AndSaysWhy()
    {
        var page = Create();
        var row = NotesPage.Row(page, _id);

        row.MoveToProjectCommand.Execute("a/b");

        Assert.Equal("sforge-app", Stored(_id).Project);
        Assert.Equal("專案名稱不能有 /", row.ProjectError);
    }

    [Fact]
    [Trait("AC", "notes-page.edit")]
    public void InvalidCharactersIn_ASlash_IsTheSlash()
    {
        Assert.Equal("/", NoteMarkdown.InvalidCharactersIn("a/b"));
        Assert.Null(NoteMarkdown.InvalidCharactersIn("家裡"));
    }

    [Fact]
    [Trait("AC", "notes-page.edit")]
    public void Delete_RemovesIt_AndOffersUndo()
    {
        var page = Create();

        NotesPage.Row(page, _id).DeleteCommand.Execute(null);

        Assert.Null(_notes.Find(_id));
        Assert.DoesNotContain(_id, NotesPage.Ids(NotesPage.Shown(page)));
        Assert.Contains(_snackbar.WithAction, m => m.Message == "已刪除筆記" && m.ActionText == "復原");
    }

    [Fact]
    [Trait("AC", "notes-page.edit")]
    public void Delete_Undo_BringsItBackAsItWas()
    {
        var before = Stored(_id);
        var page = Create();
        NotesPage.Row(page, _id).DeleteCommand.Execute(null);

        _snackbar.Press("已刪除筆記");

        var after = Stored(_id);
        Assert.Equal(before.Project, after.Project);
        Assert.Equal(before.Note.Original, after.Note.Original);
        Assert.Equal(before.Note.Text, after.Note.Text);
        Assert.Equal(before.Note.Created, after.Note.Created);
        Assert.Equal(before.Note.Category, after.Note.Category);
        Assert.Contains(_id, NotesPage.Ids(NotesPage.Group(page, "待辦").Rows));
    }

    // ---- notes-page.pending ----

    [Fact]
    [Trait("AC", "notes-page.pending")]
    public void PendingNote_IsShownPending_WithEverythingDisabled()
    {
        var pending = _notes.Store.Add("剛寫的");
        var page = Create();

        var row = NotesPage.Row(page, pending.Id);

        Assert.True(row.IsPending);
        Assert.False(row.CanEdit);
        Assert.Equal("剛寫的", row.Text);
        Assert.Equal("未分類", row.ProjectName);
    }

    [Fact]
    [Trait("AC", "notes-page.pending")]
    public void SorterAnswers_TheNoteShowsInItsProject_Enabled_WithoutAnyAction()
    {
        var pending = _notes.Store.Add("買牛奶");
        var page = Create();
        page.SelectedTab = NotesTab.Project;

        _notes.Store.Sort(pending.Id, "家裡", NoteCategory.ToDo, "Buy milk");

        Assert.Equal(["家裡", "sforge-app"], page.Groups.Select(g => g.Title));
        var row = Assert.Single(NotesPage.RowsOf(NotesPage.Group(page, "家裡")));
        Assert.Equal(pending.Id, row.Id);
        Assert.False(row.IsPending);
        Assert.True(row.CanEdit);
    }
}
