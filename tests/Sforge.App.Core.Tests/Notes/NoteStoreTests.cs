using Sforge.App.Core.Notes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Notes;

/// <summary>Changing and deleting notes in the files (notes.edit).</summary>
public sealed class NoteStoreTests : IDisposable
{
    private readonly NotesFolder _notes = new(NotesFolder.Local(12, 15, 9, 0));
    private readonly string _first;
    private readonly string _second;

    // sforge-app.md holds two notes.
    public NoteStoreTests()
    {
        _first = _notes.Sorted(NotesFolder.Local(12, 15, 9, 0), "問 amy release 日期", "sforge-app", NoteCategory.ToDo, "Ask Amy for the release date");
        _second = _notes.Sorted(NotesFolder.Local(12, 15, 9, 5), "加搜尋", "sforge-app", NoteCategory.Feature, "Add a search to the notes page");
    }

    public void Dispose() => _notes.Dispose();

    [Fact]
    [Trait("AC", "notes.edit")]
    public void Move_ToBug_PutsItInTheBugSectionOfTheSameFile()
    {
        _notes.Store.Move(_first, "sforge-app", NoteCategory.Bug);

        var lines = _notes.Lines("sforge-app.md");
        var item = NoteLines.ItemIndex(lines, "Ask Amy for the release date");
        Assert.Equal("## Bug", NoteLines.SectionOf(lines, item));
        Assert.Equal(NoteCategory.Bug, _notes.Find(_first).Note.Category);
        Assert.DoesNotContain("## To do", lines);
    }

    [Fact]
    [Trait("AC", "notes.edit")]
    public void Move_ToANewProject_CreatesItsFile_TheOldFileKeepsTheOtherNote()
    {
        _notes.Store.Move(_first, "sforge-app", NoteCategory.Bug);

        _notes.Store.Move(_first, "家裡", NoteCategory.Bug);

        var home = _notes.Lines("家裡.md");
        Assert.Equal("# 家裡", home[0]);
        Assert.True(NoteLines.ItemIndex(home, "Ask Amy for the release date") >= 0);
        var app = _notes.Lines("sforge-app.md");
        Assert.True(NoteLines.ItemIndex(app, "Add a search to the notes page") >= 0);
        Assert.Equal(-1, NoteLines.ItemIndex(app, "Ask Amy for the release date"));
        Assert.Equal("家裡", _notes.Find(_first).Project);
    }

    [Fact]
    [Trait("AC", "notes.edit")]
    public void Delete_RemovesTheNote_AFileLeftWithoutNotesIsDeleted()
    {
        _notes.Store.Move(_first, "家裡", NoteCategory.Bug);

        var where = _notes.Store.Delete(_second);

        Assert.NotNull(where);
        Assert.False(File.Exists(_notes.FileOf("sforge-app.md")));
        Assert.DoesNotContain(_notes.Store.Load(), p => p.Notes.Any(n => n.Id == _second));
        Assert.True(File.Exists(_notes.FileOf("家裡.md")));
    }

    [Fact]
    [Trait("AC", "notes.edit")]
    public void Delete_OneOfTwo_TheFileKeepsTheOther()
    {
        _notes.Store.Delete(_second);

        var lines = _notes.Lines("sforge-app.md");
        Assert.Equal(-1, NoteLines.ItemIndex(lines, "Add a search to the notes page"));
        Assert.True(NoteLines.ItemIndex(lines, "Ask Amy for the release date") >= 0);
    }

    [Fact]
    [Trait("AC", "notes.edit")]
    public void Restore_PutsADeletedNoteBack_AsItWas()
    {
        var before = _notes.Find(_second);
        var where = _notes.Store.Delete(_second)!;

        _notes.Store.Restore(where);

        Assert.Equal(before, _notes.Find(_second));
    }

    [Fact]
    [Trait("AC", "notes.edit")]
    public void Changes_RaiseChanged()
    {
        var changes = 0;
        _notes.Store.Changed += (_, _) => changes++;

        _notes.Store.Move(_first, "sforge-app", NoteCategory.Bug);
        _notes.Store.Delete(_second);

        Assert.Equal(2, changes);
    }
}
