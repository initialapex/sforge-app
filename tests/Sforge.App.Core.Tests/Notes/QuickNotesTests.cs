using Sforge.App.Core.Notes;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Notes;

/// <summary>Save first, then sort in the background, one note at a time.</summary>
public sealed class QuickNotesTests : IDisposable
{
    private const string Amy = "問 amy release 日期";

    private static readonly DateTimeOffset Now = NotesFolder.Local(12, 15, 14, 0);

    private readonly NotesFolder _notes = new(Now);
    private readonly FakeNoteSorter _sorter = new();
    private readonly List<string> _recent = [];

    public void Dispose() => _notes.Dispose();

    private QuickNotes Create() => new(_notes.Store, _sorter, () => _recent);

    private static NoteSorting AmyToDo => new("sforge-app", NoteCategory.ToDo, "Ask Amy for the release date");

    private bool InFile(string fileName, string text) =>
        File.Exists(_notes.FileOf(fileName)) && NoteLines.ItemIndex(_notes.Lines(fileName), text) >= 0;

    // ---- notes.save-first ----

    [Fact]
    [Trait("AC", "notes.save-first")]
    public async Task Submit_WritesUnsortedPending_BeforeTheSorterAnswers()
    {
        var quick = Create();

        var note = quick.Submit(Amy);

        Assert.True(InFile("Unsorted.md", Amy));
        Assert.Equal("# Unsorted", _notes.Lines("Unsorted.md")[0]);
        var (project, saved) = _notes.Find(note.Id);
        Assert.Equal(NoteProject.UnsortedName, project);
        Assert.True(saved.Pending);
        Assert.Equal(Amy, saved.Original);
        Assert.Equal(Now, saved.Created);

        (await _sorter.CallAsync(0)).Release(null);
        await quick.WhenIdleAsync().Within();
    }

    [Fact]
    [Trait("AC", "notes.save-first")]
    public async Task Submit_ReturnsBeforeTheSorterAnswers_AndOffersTheNote()
    {
        var quick = Create();

        var note = quick.Submit(Amy);
        var call = await _sorter.CallAsync(0);

        Assert.True(note.Pending);
        Assert.Equal(Amy, call.Note);
        call.Release(null);
        await quick.WhenIdleAsync().Within();
    }

    // ---- notes.sorted-move ----

    [Fact]
    [Trait("AC", "notes.sorted-move")]
    public async Task Answer_MovesTheNote_ToItsProjectAndCategory_WithTheOriginalUnderIt()
    {
        var quick = Create();
        var note = quick.Submit(Amy);

        (await _sorter.CallAsync(0)).Release(AmyToDo);
        await quick.WhenIdleAsync().Within();

        var lines = _notes.Lines("sforge-app.md");
        Assert.Equal("# sforge-app", lines[0]);
        var item = NoteLines.ItemIndex(lines, "Ask Amy for the release date");
        Assert.True(item >= 0);
        Assert.StartsWith("- [ ] ", lines[item], StringComparison.Ordinal);
        Assert.Equal("## To do", NoteLines.SectionOf(lines, item));
        Assert.True(NoteLines.HasQuoteAfter(lines, item, Amy));
        Assert.False(InFile("Unsorted.md", Amy));
        var (project, sorted) = _notes.Find(note.Id);
        Assert.Equal("sforge-app", project);
        Assert.False(sorted.Pending);
        Assert.Equal("Ask Amy for the release date", sorted.Text);
        Assert.Equal(Amy, sorted.Original);
        Assert.Equal(NoteCategory.ToDo, sorted.Category);
    }

    // ---- notes.unsure ----

    [Fact]
    [Trait("AC", "notes.unsure")]
    public async Task EmptyProject_StaysInUnsorted_InTheAnsweredCategory_NotPending()
    {
        var quick = Create();
        var note = quick.Submit("也許做個深色模式");

        (await _sorter.CallAsync(0)).Release(new NoteSorting(string.Empty, NoteCategory.Idea, "Maybe add a dark mode"));
        await quick.WhenIdleAsync().Within();

        var lines = _notes.Lines("Unsorted.md");
        var item = NoteLines.ItemIndex(lines, "Maybe add a dark mode");
        Assert.Equal("## Idea", NoteLines.SectionOf(lines, item));
        var (project, sorted) = _notes.Find(note.Id);
        Assert.Equal(NoteProject.UnsortedName, project);
        Assert.False(sorted.Pending);
        Assert.Equal(NoteCategory.Idea, sorted.Category);
    }

    [Fact]
    [Trait("AC", "notes.unsure")]
    public async Task ProjectWithCategoryUnsorted_IsInThatProjectUnderUnsorted()
    {
        var quick = Create();
        var note = quick.Submit("sforge-app 那個東西");

        (await _sorter.CallAsync(0)).Release(new NoteSorting("sforge-app", NoteCategory.Unsorted, "Something about sforge-app"));
        await quick.WhenIdleAsync().Within();

        var lines = _notes.Lines("sforge-app.md");
        var item = NoteLines.ItemIndex(lines, "Something about sforge-app");
        Assert.Equal("## Unsorted", NoteLines.SectionOf(lines, item));
        Assert.Equal("sforge-app", _notes.Find(note.Id).Project);
    }

    // ---- notes.sort-failed ----

    [Fact]
    [Trait("AC", "notes.sort-failed")]
    public async Task SorterGivesNoAnswer_NoteStaysInUnsortedWithItsOriginal_NotPending()
    {
        var quick = Create();
        var note = quick.Submit(Amy);

        (await _sorter.CallAsync(0)).Release(null);
        await quick.WhenIdleAsync().Within();

        Assert.True(InFile("Unsorted.md", Amy));
        var (project, kept) = _notes.Find(note.Id);
        Assert.Equal(NoteProject.UnsortedName, project);
        Assert.False(kept.Pending);
        Assert.Equal(Amy, kept.Original);
    }

    [Fact]
    [Trait("AC", "notes.sort-failed")]
    public async Task SorterThrows_NoteStaysInUnsorted_NotPending()
    {
        var quick = Create();
        var note = quick.Submit(Amy);

        (await _sorter.CallAsync(0)).Fail(new InvalidOperationException("claude is not logged in"));
        await quick.WhenIdleAsync().Within();

        var (project, kept) = _notes.Find(note.Id);
        Assert.Equal(NoteProject.UnsortedName, project);
        Assert.False(kept.Pending);
        Assert.Equal(Amy, kept.Original);
    }

    [Fact]
    [Trait("AC", "notes.sort-failed")]
    public async Task AfterAFailure_TheNextNoteIsStillSorted()
    {
        var quick = Create();
        quick.Submit("第一則");
        (await _sorter.CallAsync(0)).Fail(new InvalidOperationException("boom"));
        await quick.WhenIdleAsync().Within();

        var second = quick.Submit(Amy);
        (await _sorter.CallAsync(1)).Release(AmyToDo);
        await quick.WhenIdleAsync().Within();

        Assert.Equal("sforge-app", _notes.Find(second.Id).Project);
    }

    // ---- notes.resume-pending ----

    [Fact]
    [Trait("AC", "notes.resume-pending")]
    public async Task Start_APendingNoteLeftBehind_IsSortedOnceAndMoved()
    {
        var left = _notes.Store.Add(Amy);
        var quick = new QuickNotes(new NoteStore(_notes.Folder, _notes.Time), _sorter, () => _recent);

        quick.ResumePending();
        var call = await _sorter.CallAsync(0);
        call.Release(AmyToDo);
        await quick.WhenIdleAsync().Within();

        Assert.Equal(Amy, call.Note);
        Assert.Single(_sorter.Calls);
        var (project, sorted) = _notes.Find(left.Id);
        Assert.Equal("sforge-app", project);
        Assert.False(sorted.Pending);
    }

    [Fact]
    [Trait("AC", "notes.resume-pending")]
    public async Task Start_NotesThatAreNotPending_AreNotSortedAgain()
    {
        var failed = _notes.Store.Add("沒整理好的");
        _notes.Store.Unpend(failed.Id);
        var quick = Create();

        quick.ResumePending();
        await quick.WhenIdleAsync().Within();

        Assert.Empty(_sorter.Calls);
    }

    // ---- notes.one-at-a-time ----

    [Fact]
    [Trait("AC", "notes.one-at-a-time")]
    public async Task TwoNotes_TheSecondStartsOnlyAfterTheFirstAnswered_BothEndInTheirProjects()
    {
        var quick = Create();
        var first = quick.Submit(Amy);
        var second = quick.Submit("買牛奶");

        var call0 = await _sorter.CallAsync(0);
        Assert.Single(_sorter.Calls);
        call0.Release(AmyToDo);
        var call1 = await _sorter.CallAsync(1);
        call1.Release(new NoteSorting("家裡", NoteCategory.ToDo, "Buy milk"));
        await quick.WhenIdleAsync().Within();

        Assert.Equal(1, _sorter.MostAtOnce);
        Assert.Equal([Amy, "買牛奶"], _sorter.Calls.Select(c => c.Note));
        Assert.Equal("sforge-app", _notes.Find(first.Id).Project);
        Assert.Equal("家裡", _notes.Find(second.Id).Project);
    }

    // ---- notes.candidates ----

    private void CandidatesGiven()
    {
        _recent.AddRange([@"C:\src\sforge-app", @"D:\x\sforge-cli"]);
        _notes.Sorted(Now, "買牛奶", "家裡", NoteCategory.ToDo, "Buy milk");
        var unsorted = _notes.Store.Add("隨手記");
        _notes.Store.Unpend(unsorted.Id);
    }

    [Fact]
    [Trait("AC", "notes.candidates")]
    public void Candidates_AreTheRecentFolderNamesAndTheNoteProjects_EachOnce_WithoutUnsorted()
    {
        CandidatesGiven();

        var candidates = Create().Candidates();

        Assert.Equal(["sforge-app", "sforge-cli", "家裡"], candidates.Order(StringComparer.Ordinal));
    }

    [Fact]
    [Trait("AC", "notes.candidates")]
    public async Task Sorting_OffersTheCandidates()
    {
        CandidatesGiven();
        var quick = Create();

        quick.Submit(Amy);
        var call = await _sorter.CallAsync(0);
        call.Release(null);
        await quick.WhenIdleAsync().Within();

        Assert.Equal(["sforge-app", "sforge-cli", "家裡"], call.Projects.Order(StringComparer.Ordinal));
    }

    [Fact]
    [Trait("AC", "notes.candidates")]
    public void Candidates_ARecentFolderThatAlsoHasNotes_IsOfferedOnce()
    {
        CandidatesGiven();
        _notes.Sorted(Now, "加搜尋", "sforge-app", NoteCategory.Feature, "Add a search");

        var candidates = Create().Candidates();

        Assert.Equal(["sforge-app", "sforge-cli", "家裡"], candidates.Order(StringComparer.Ordinal));
    }
}
