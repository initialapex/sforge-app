using Sforge.App.Core.Localization;
using Sforge.App.Core.Notes;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.NotesFolder;

namespace Sforge.App.Tests.ViewModels;

/// <summary>Rows and groups of the Notes page, shared by its tests.</summary>
public static class NotesPage
{
    public static IEnumerable<NoteRowViewModel> RowsOf(NoteGroupViewModel group) =>
        group.Rows.Concat(group.Subgroups.SelectMany(RowsOf));

    /// <summary>Every row the page shows: the groups, then the done group.</summary>
    public static IEnumerable<NoteRowViewModel> Shown(NotesViewModel page) =>
        page.Groups.SelectMany(RowsOf).Concat(page.DoneGroup is null ? [] : RowsOf(page.DoneGroup));

    public static NoteGroupViewModel Group(NotesViewModel page, string title) => Assert.Single(page.Groups, g => g.Title == title);

    public static string[] Ids(IEnumerable<NoteRowViewModel> rows) => [.. rows.Select(r => r.Id)];

    public static NoteRowViewModel Row(NotesViewModel page, string id) => Assert.Single(Shown(page), r => r.Id == id);
}

/// <summary>
/// The tabs and the search of the Notes page (notes-page.tabs, notes-page.search). Now is 2026-12-15 14:00 (UTC+8).
/// Open notes in Unsorted, sforge-app (latest 10 min ago) and 家裡 (latest 1 min ago), created today, yesterday, 3 days
/// and 20 days ago; one done note (家裡); one pending note (Unsorted).
/// </summary>
public sealed class NotesPageTests : IDisposable
{
    private readonly NotesFolder _notes = new(Local(11, 25, 14, 0));
    private readonly FakeSnackbar _snackbar = new();

    private readonly string _old;        // 20 days ago, sforge-app, Idea
    private readonly string _milk;       // 3 days ago, 家裡, To do
    private readonly string _crash;      // yesterday 10:00, sforge-app, Bug
    private readonly string _jotted;     // yesterday 15:00, Unsorted, sort failed (no tidied text)
    private readonly string _pending;    // today 12:00, Unsorted, pending
    private readonly string _amy;        // today 13:00, sforge-app, To do
    private readonly string _landlord;   // today 13:30, 家裡, To confirm, done at 13:40
    private readonly string _bob;        // today 13:50, sforge-app, To confirm
    private readonly string _wall;       // today 13:59, 家裡, Feature

    public NotesPageTests()
    {
        _old = _notes.Sorted(Local(11, 25, 14, 0), "舊點子", "sforge-app", NoteCategory.Idea, "An old idea");
        _milk = _notes.Sorted(Local(12, 12, 14, 0), "買牛奶", "家裡", NoteCategory.ToDo, "Buy milk");
        _crash = _notes.Sorted(Local(12, 14, 10, 0), "啟動會當", "sforge-app", NoteCategory.Bug, "The app crashes at start");
        _notes.Time.SetUtcNow(Local(12, 14, 15, 0));
        _jotted = _notes.Store.Add("隨手記").Id;
        _notes.Store.Unpend(_jotted);
        _notes.Time.SetUtcNow(Local(12, 15, 12, 0));
        _pending = _notes.Store.Add("剛寫的").Id;
        _amy = _notes.Sorted(Local(12, 15, 13, 0), "問 amy release 日期", "sforge-app", NoteCategory.ToDo, "Ask Amy for the release date");
        _landlord = _notes.Sorted(Local(12, 15, 13, 30), "問房東交屋日期", "家裡", NoteCategory.ToConfirm, "Ask the landlord for the handover date");
        _notes.Time.SetUtcNow(Local(12, 15, 13, 40));
        _notes.Store.SetDone(_landlord, true);
        _bob = _notes.Sorted(Local(12, 15, 13, 50), "跟 bob 確認 API", "sforge-app", NoteCategory.ToConfirm, "Confirm the API with Bob");
        _wall = _notes.Sorted(Local(12, 15, 13, 59), "油漆牆壁", "家裡", NoteCategory.Feature, "Paint the wall");
        _notes.Time.SetUtcNow(Local(12, 15, 14, 0));
    }

    public void Dispose() => _notes.Dispose();

    private NotesViewModel Create()
    {
        var page = new NotesViewModel(_notes.Store, new Localizer(AppLocale.TraditionalChinese), _notes.Time, _snackbar, new FakeFolderOpener());
        page.Refresh();
        return page;
    }

    // ---- notes-page.tabs ----

    [Fact]
    [Trait("AC", "notes-page.tabs")]
    public void Shows_ByCategory_CategoriesInTheFixedOrder_OnlyNonEmptyOnes()
    {
        var page = Create();

        Assert.Equal(NotesTab.Category, page.SelectedTab);
        Assert.Equal(["待確認", "待辦", "新想法", "Bug", "Feature", "未分類"], page.Groups.Select(g => g.Title));
        Assert.Equal(["confirm", "todo", "idea", "bug", "feature", "unsorted"], page.Groups.Select(g => g.Key));
    }

    [Fact]
    [Trait("AC", "notes-page.tabs")]
    public void ByCategory_NewestFirstInEachGroup()
    {
        var page = Create();

        Assert.Equal([_amy, _milk], NotesPage.Ids(NotesPage.Group(page, "待辦").Rows));
        Assert.Equal(2, NotesPage.Group(page, "待辦").Count);
        Assert.Equal([_pending, _jotted], NotesPage.Ids(NotesPage.Group(page, "未分類").Rows));
    }

    [Fact]
    [Trait("AC", "notes-page.tabs")]
    public void ByCategory_TheDoneNote_IsOnlyInTheLastCollapsedGroup()
    {
        var page = Create();

        Assert.DoesNotContain(_landlord, NotesPage.Ids(page.Groups.SelectMany(NotesPage.RowsOf)));
        Assert.NotNull(page.DoneGroup);
        Assert.Equal("已完成 1 則", page.DoneGroup.Title);
        Assert.Equal([_landlord], NotesPage.Ids(NotesPage.RowsOf(page.DoneGroup)));
        Assert.False(page.IsDoneExpanded);
    }

    [Fact]
    [Trait("AC", "notes-page.tabs")]
    public void Count_IsTheNumberOfOpenNotes()
    {
        var page = Create();

        Assert.Equal("8", page.CountText);
    }

    [Fact]
    [Trait("AC", "notes-page.tabs")]
    public void ByProject_UnsortedFirst_ThenByLatestNote_EachWithItsCategories()
    {
        var page = Create();

        page.SelectedTab = NotesTab.Project;

        Assert.Equal(["未分類", "家裡", "sforge-app"], page.Groups.Select(g => g.Title));
        Assert.Equal(["未分類"], NotesPage.Group(page, "未分類").Subgroups.Select(s => s.Title));
        Assert.Equal(["待辦", "Feature"], NotesPage.Group(page, "家裡").Subgroups.Select(s => s.Title));
        Assert.Equal(["待確認", "待辦", "新想法", "Bug"], NotesPage.Group(page, "sforge-app").Subgroups.Select(s => s.Title));
        Assert.Equal([_landlord], NotesPage.Ids(NotesPage.RowsOf(page.DoneGroup!)));
    }

    [Fact]
    [Trait("AC", "notes-page.tabs")]
    public void ByTime_TodayYesterdayLast7DaysOlder_ByCreationTime()
    {
        var page = Create();

        page.SelectedTab = NotesTab.Time;

        Assert.Equal(["今天", "昨天", "7 天內", "更早"], page.Groups.Select(g => g.Title));
        Assert.Equal(
            new[] { _wall, _bob, _amy, _pending }.Order(StringComparer.Ordinal),
            NotesPage.Ids(NotesPage.Group(page, "今天").Rows).Order(StringComparer.Ordinal));
        Assert.Equal(
            new[] { _jotted, _crash }.Order(StringComparer.Ordinal),
            NotesPage.Ids(NotesPage.Group(page, "昨天").Rows).Order(StringComparer.Ordinal));
        Assert.Equal([_milk], NotesPage.Ids(NotesPage.Group(page, "7 天內").Rows));
        Assert.Equal([_old], NotesPage.Ids(NotesPage.Group(page, "更早").Rows));
        Assert.Equal([_landlord], NotesPage.Ids(NotesPage.RowsOf(page.DoneGroup!)));
    }

    [Fact]
    [Trait("AC", "notes-page.tabs")]
    public void ByStatus_OpenWithThePendingNoteFirst_ThenDone()
    {
        var page = Create();

        page.SelectedTab = NotesTab.Status;

        Assert.Equal(["未完成", "已完成"], page.Groups.Select(g => g.Title));
        var open = NotesPage.Ids(NotesPage.Group(page, "未完成").Rows);
        Assert.Equal(_pending, open[0]);
        Assert.Equal(
            new[] { _pending, _wall, _bob, _amy, _jotted, _crash, _milk, _old }.Order(StringComparer.Ordinal),
            open.Order(StringComparer.Ordinal));
        Assert.Equal([_landlord], NotesPage.Ids(NotesPage.Group(page, "已完成").Rows));
        Assert.Null(page.DoneGroup);
    }

    [Fact]
    [Trait("AC", "notes-page.tabs")]
    public void ByStatus_DoneNotes_NewestDoneFirst()
    {
        // Done in the other order than created: the bug (created earlier) is done last.
        _notes.Store.SetDone(_wall, true);
        _notes.Time.SetUtcNow(Local(12, 15, 14, 5));
        _notes.Store.SetDone(_crash, true);
        var page = Create();

        page.SelectedTab = NotesTab.Status;

        Assert.Equal([_crash, _wall, _landlord], NotesPage.Ids(NotesPage.Group(page, "已完成").Rows));
    }

    [Fact]
    [Trait("AC", "notes-page.tabs")]
    public void Row_WithATidiedText_ShowsItAndTheOriginal()
    {
        var row = NotesPage.Row(Create(), _amy);

        Assert.Equal("Ask Amy for the release date", row.Text);
        Assert.Equal("原文：問 amy release 日期", row.OriginalText);
    }

    [Fact]
    [Trait("AC", "notes-page.tabs")]
    public void Row_WithoutATidiedText_ShowsTheOriginalOnly()
    {
        var row = NotesPage.Row(Create(), _jotted);

        Assert.Equal("隨手記", row.Text);
        Assert.Null(row.OriginalText);
    }

    // ---- notes-page.search ----

    [Theory]
    [Trait("AC", "notes-page.search")]
    [InlineData(NotesTab.Category)]
    [InlineData(NotesTab.Project)]
    [InlineData(NotesTab.Time)]
    [InlineData(NotesTab.Status)]
    public void Search_EveryTab_ShowsOnlyNotesWithAllWords_AnyCase(NotesTab tab)
    {
        var page = Create();
        page.SelectedTab = tab;

        page.SearchText = "AMY 日期";

        Assert.Equal([_amy], NotesPage.Ids(NotesPage.Shown(page)));
    }

    [Fact]
    [Trait("AC", "notes-page.search")]
    public void Search_MatchesTheProjectName()
    {
        var page = Create();

        page.SearchText = "家裡";

        Assert.Equal(
            new[] { _milk, _landlord, _wall }.Order(StringComparer.Ordinal),
            NotesPage.Ids(NotesPage.Shown(page)).Order(StringComparer.Ordinal));
    }

    [Fact]
    [Trait("AC", "notes-page.search")]
    public void Search_CountReadsShownOverOpen()
    {
        var page = Create();

        page.SearchText = "amy 日期";

        Assert.Equal("1 / 8", page.CountText);
    }

    [Fact]
    [Trait("AC", "notes-page.search")]
    public void Search_OpensTheDoneGroup()
    {
        var page = Create();

        page.SearchText = "房東";

        Assert.True(page.IsDoneExpanded);
        Assert.Equal([_landlord], NotesPage.Ids(NotesPage.RowsOf(page.DoneGroup!)));
        Assert.False(page.HasNoResults);
    }

    [Fact]
    [Trait("AC", "notes-page.search")]
    public void Search_NoMatch_ShowsNoResults()
    {
        var page = Create();

        page.SearchText = "kubernetes";

        Assert.True(page.HasNoResults);
        Assert.Empty(NotesPage.Shown(page));
    }

    [Fact]
    [Trait("AC", "notes-page.search")]
    public void ClearSearch_ShowsEveryNoteAgain()
    {
        var page = Create();
        page.SearchText = "kubernetes";

        page.ClearSearchCommand.Execute(null);

        Assert.Equal(string.Empty, page.SearchText);
        Assert.False(page.HasNoResults);
        Assert.Equal("8", page.CountText);
        Assert.Equal(9, NotesPage.Shown(page).Count());
    }
}

/// <summary>An empty notes folder shows NotesEmpty (notes-page.tabs).</summary>
public sealed class NotesPageEmptyTests : IDisposable
{
    private readonly NotesFolder _notes = new(Local(12, 15, 14, 0));

    public void Dispose() => _notes.Dispose();

    [Fact]
    [Trait("AC", "notes-page.tabs")]
    public void NoNotes_IsEmpty_WithoutGroups()
    {
        var page = new NotesViewModel(_notes.Store, new Localizer(AppLocale.TraditionalChinese), _notes.Time, new FakeSnackbar(), new FakeFolderOpener());
        page.Refresh();

        Assert.True(page.IsEmpty);
        Assert.Empty(page.Groups);
        Assert.Null(page.DoneGroup);
    }
}
