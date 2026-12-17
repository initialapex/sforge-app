using Sforge.App.Core.Notes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Notes;

/// <summary>The Markdown file of one project (notes.markdown).</summary>
public sealed class NoteMarkdownTests : IDisposable
{
    private static readonly DateTimeOffset Created = NotesFolder.Local(12, 15, 9, 30);

    // A project with notes in several categories, given out of order; one note has a two-line original.
    private static readonly Note Bug = new("id-bug-0001", Created, "啟動會當", "The app crashes at start", NoteCategory.Bug, false, null);
    private static readonly Note ToDo = new("id-todo-0002", Created.AddMinutes(5), "問 amy\n何時 release", "Ask Amy when the release is", NoteCategory.ToDo, false, null);
    private static readonly Note Confirmed = new("id-confirm-0003", Created.AddMinutes(10), "跟 bob 確認 API", "Confirm the API with Bob", NoteCategory.ToConfirm, false, Created.AddHours(2));
    private static readonly Note Pending = new("id-pending-0004", Created.AddMinutes(20), "剛寫的", null, NoteCategory.Unsorted, true, null);

    private static readonly NoteProject Project = new("sforge-app", [Bug, ToDo, Confirmed, Pending]);

    private readonly NotesFolder _notes = new(NotesFolder.Local(12, 15, 9, 0));

    public void Dispose() => _notes.Dispose();

    private static string[] LinesOf(string markdown) => markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

    [Fact]
    [Trait("AC", "notes.markdown")]
    public void Write_StartsWithTheProjectHeading()
    {
        var lines = LinesOf(NoteMarkdown.Write(Project));

        Assert.Equal("# sforge-app", lines[0]);
    }

    [Fact]
    [Trait("AC", "notes.markdown")]
    public void Write_OnlyNonEmptyCategories_InTheFixedOrder()
    {
        var lines = LinesOf(NoteMarkdown.Write(Project));

        Assert.Equal(["## To confirm", "## To do", "## Bug", "## Unsorted"], NoteLines.Headings(lines));
    }

    [Fact]
    [Trait("AC", "notes.markdown")]
    public void Write_EachNoteIsOneTaskItem_InItsCategory_DoneChecked()
    {
        var lines = LinesOf(NoteMarkdown.Write(Project));

        var bug = NoteLines.ItemIndex(lines, "The app crashes at start");
        var confirmed = NoteLines.ItemIndex(lines, "Confirm the API with Bob");
        var pending = NoteLines.ItemIndex(lines, "剛寫的");
        Assert.StartsWith("- [ ] ", lines[bug], StringComparison.Ordinal);
        Assert.Equal("## Bug", NoteLines.SectionOf(lines, bug));
        Assert.StartsWith("- [x] ", lines[confirmed], StringComparison.Ordinal);
        Assert.Equal("## To confirm", NoteLines.SectionOf(lines, confirmed));
        Assert.StartsWith("- [ ] ", lines[pending], StringComparison.Ordinal);
        Assert.Equal("## Unsorted", NoteLines.SectionOf(lines, pending));
    }

    [Fact]
    [Trait("AC", "notes.markdown")]
    public void Write_KeepsIdsInAHiddenComment()
    {
        var markdown = NoteMarkdown.Write(Project);

        Assert.Contains("<!--", markdown, StringComparison.Ordinal);
        Assert.Contains("-->", markdown, StringComparison.Ordinal);
        Assert.Contains("id-bug-0001", markdown, StringComparison.Ordinal);
        Assert.Contains("id-todo-0002", markdown, StringComparison.Ordinal);
        Assert.Contains("id-confirm-0003", markdown, StringComparison.Ordinal);
        Assert.Contains("id-pending-0004", markdown, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "notes.markdown")]
    public void Write_TheOriginalIsAnIndentedQuote_EveryLineOfIt()
    {
        var lines = LinesOf(NoteMarkdown.Write(Project));

        var item = NoteLines.ItemIndex(lines, "Ask Amy when the release is");
        Assert.True(NoteLines.HasQuoteAfter(lines, item, "問 amy"));
        Assert.True(NoteLines.HasQuoteAfter(lines, item, "何時 release"));
    }

    [Fact]
    [Trait("AC", "notes.markdown")]
    public void Read_GivesBackTheSameProjectAndNotes()
    {
        var read = NoteMarkdown.Read(NoteMarkdown.Write(Project), "other-name");

        Assert.Equal("sforge-app", read.Name);
        Assert.Equal(Project.Notes.OrderBy(n => n.Id, StringComparer.Ordinal), read.Notes.OrderBy(n => n.Id, StringComparer.Ordinal));
    }

    [Fact]
    [Trait("AC", "notes.markdown")]
    public void Store_Load_GivesBackTimesDoneStatesAndPendingMarks()
    {
        _notes.Time.SetUtcNow(NotesFolder.Local(12, 15, 9, 0));
        var pending = _notes.Store.Add("剛寫的");
        var done = _notes.Sorted(NotesFolder.Local(12, 15, 9, 10), "跟 bob 確認 API", "sforge-app", NoteCategory.ToConfirm, "Confirm the API with Bob");
        _notes.Time.SetUtcNow(NotesFolder.Local(12, 15, 11, 0));
        _notes.Store.SetDone(done, true);

        var reopened = new NoteStore(_notes.Folder, _notes.Time).Load();

        var unsorted = Assert.Single(reopened, project => project.IsUnsorted);
        var p = Assert.Single(unsorted.Notes);
        Assert.Equal(pending.Id, p.Id);
        Assert.True(p.Pending);
        Assert.Equal("剛寫的", p.Original);
        Assert.Equal(NotesFolder.Local(12, 15, 9, 0), p.Created);
        var app = Assert.Single(reopened, project => project.Name == "sforge-app");
        var d = Assert.Single(app.Notes);
        Assert.Equal(done, d.Id);
        Assert.False(d.Pending);
        Assert.Equal(NoteCategory.ToConfirm, d.Category);
        Assert.Equal("Confirm the API with Bob", d.Text);
        Assert.Equal("跟 bob 確認 API", d.Original);
        Assert.Equal(NotesFolder.Local(12, 15, 9, 10), d.Created);
        Assert.Equal(NotesFolder.Local(12, 15, 11, 0), d.Done);
    }

    [Theory]
    [Trait("AC", "notes.markdown")]
    [InlineData("a/b")]
    [InlineData("a:b")]
    [InlineData("a*b?c")]
    [InlineData("<a|b>")]
    public void FileNameOf_ForbiddenCharacters_GivesAValidFileName(string name)
    {
        var fileName = NoteMarkdown.FileNameOf(name);

        Assert.EndsWith(".md", fileName, StringComparison.Ordinal);
        Assert.Equal(-1, fileName.IndexOfAny(Path.GetInvalidFileNameChars()));
    }

    [Theory]
    [Trait("AC", "notes.markdown")]
    [InlineData("sforge-app", "sforge-app.md")]
    [InlineData("家裡", "家裡.md")]
    [InlineData("Unsorted", "Unsorted.md")]
    public void FileNameOf_PlainName_IsTheNameDotMd(string name, string fileName)
    {
        Assert.Equal(fileName, NoteMarkdown.FileNameOf(name));
    }

    [Fact]
    [Trait("AC", "notes.markdown")]
    public void Store_ProjectWithForbiddenCharacters_GetsAValidFile_AndTheHeadingKeepsTheName()
    {
        _notes.Sorted(NotesFolder.Local(12, 15, 9, 0), "x", "a:b", NoteCategory.Idea, "An idea");

        var file = Assert.Single(Directory.GetFiles(_notes.Folder, "*.md"));
        Assert.Equal(-1, Path.GetFileName(file).IndexOfAny(Path.GetInvalidFileNameChars()));
        Assert.Equal("# a:b", LinesOf(File.ReadAllText(file))[0]);
        Assert.Equal("a:b", Assert.Single(_notes.Store.Load()).Name);
    }

    [Theory]
    [Trait("AC", "notes.markdown")]
    [InlineData(NoteCategory.ToConfirm, "To confirm", "confirm")]
    [InlineData(NoteCategory.ToDo, "To do", "todo")]
    [InlineData(NoteCategory.Idea, "Idea", "idea")]
    [InlineData(NoteCategory.Bug, "Bug", "bug")]
    [InlineData(NoteCategory.Feature, "Feature", "feature")]
    [InlineData(NoteCategory.Other, "Other", "other")]
    [InlineData(NoteCategory.Unsorted, "Unsorted", "unsorted")]
    public void Categories_HaveFixedEnglishHeadingsAndKeys(NoteCategory category, string heading, string key)
    {
        Assert.Equal(heading, NoteCategories.Heading(category));
        Assert.Equal(category, NoteCategories.FromHeading(heading));
        Assert.Equal(category, NoteCategories.FromHeading(heading.ToUpperInvariant()));
        Assert.Equal(key, NoteCategories.Key(category));
    }

    [Fact]
    [Trait("AC", "notes.markdown")]
    public void FromHeading_UnknownText_IsNull()
    {
        Assert.Null(NoteCategories.FromHeading("Someday"));
    }
}
