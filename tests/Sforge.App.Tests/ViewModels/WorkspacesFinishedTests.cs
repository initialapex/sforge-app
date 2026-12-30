using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The 已結束 filter of the workspace list (finished-design, finished-search, archive-reads).</summary>
public sealed class WorkspacesFinishedTests
{
    private const string Repo = @"C:\work\repo";
    private static readonly TimeSpan Plus8 = TimeSpan.FromHours(8);

    // Thursday 2026-12-17 22:30 in UTC+8.
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 22, 30, 0, Plus8);

    private readonly FakeTimeProvider _time = new(Now);
    private readonly ForgeHub _hub = new(null);
    private readonly FakeWorkspaceSource _source = new();
    private readonly FakeArchiveReader _archive = new();
    private readonly FakeWorkspaceOpener _opener = new();

    public WorkspacesFinishedTests() =>
        _time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("UTC+8", Plus8, "UTC+8", "UTC+8"));

    private static ArchivedTask Merged => new(
        "20261217-chat-collapse",
        "Collapse long developer messages",
        "feat",
        "merged",
        new DateTimeOffset(2026, 12, 17, 16, 31, 0, Plus8),
        new DateTimeOffset(2026, 12, 17, 21, 54, 0, Plus8),
        "https://github.com/o/r/pull/29",
        null,
        "feat/chat-collapse");

    private static ArchivedTask Abandoned => new(
        "20261216-notes-export",
        "Export the sorted quick notes",
        "feat",
        "abandoned",
        new DateTimeOffset(2026, 12, 16, 14, 52, 0, Plus8),
        new DateTimeOffset(2026, 12, 16, 16, 2, 0, Plus8),
        null,
        "改用 quick notes",
        "feat/notes-export");

    private static ArchivedTask Released => new(
        "20261214-release-v0-1-0",
        "Release v0.1.0",
        "release",
        "released",
        new DateTimeOffset(2026, 12, 14, 15, 8, 0, Plus8),
        new DateTimeOffset(2026, 12, 14, 15, 13, 0, Plus8),
        null,
        null,
        "release/v0.1.0");

    private static ArchivedTask LastMonth => new(
        "20261120-old-task",
        "An old task",
        "fix",
        "merged",
        new DateTimeOffset(2026, 11, 20, 9, 0, 0, Plus8),
        new DateTimeOffset(2026, 11, 20, 10, 0, 0, Plus8),
        "https://github.com/o/r/pull/3",
        null,
        "fix/old-task");

    private static WorkspaceInfo Live(string id) =>
        new(id, "Title " + id, "feat", "implement", "feat/" + id, Repo + @"\.claude\worktrees\" + id, AgentActivity.Idle, null);

    private WorkspacesViewModel Create() =>
        new(_hub, _source, new Localizer(AppLocale.TraditionalChinese), _time, _opener, new FakeChatPanel(), _archive, null, null);

    private void List(params WorkspaceInfo[] workspaces)
    {
        if (_hub.State.RepositoryPath is null)
        {
            _hub.Apply(new RepositoryOpened(Repo, _time.GetUtcNow()));
        }

        _hub.Apply(new WorkspacesListed(workspaces, _time.GetUtcNow()));
    }

    private void Archive(params ArchivedTask[] tasks) =>
        _archive.ListResult = CliResult<IReadOnlyList<ArchivedTask>>.Ok(tasks, string.Empty);

    private static FinishedRowViewModel Row(WorkspacesViewModel page, string id) =>
        page.FinishedGroups.SelectMany(g => g.Rows).Single(r => r.Id == id);

    private static string[] RowIds(WorkspacesViewModel page) =>
        [.. page.FinishedGroups.SelectMany(g => g.Rows).Select(r => r.Id)];

    [Fact]
    [Trait("AC", "finished.filter")]
    public void Starts_OnTheLiveList_WithoutReadingTheArchive()
    {
        List(Live("w1"), Live("w2"));
        Archive(Merged, Abandoned, Released);

        var page = Create();

        Assert.False(page.ShowFinished);
        Assert.Equal("進行中", page.ActiveFilterText);
        Assert.Equal("已結束", page.FinishedFilterText);
        Assert.Equal(2, page.Count);
        Assert.NotEmpty(page.Groups);
        Assert.Equal(0, _archive.Lists);
    }

    [Fact]
    [Trait("AC", "finished.filter")]
    public void Finished_ReadsTheArchiveOnce_AndCountsItsWorkshops()
    {
        List(Live("w1"), Live("w2"));
        Archive(Merged, Abandoned, Released);
        var page = Create();

        page.ShowFinished = true;

        Assert.Equal(1, _archive.Lists);
        Assert.Equal(3, page.Count);

        page.ShowFinished = false;
        Assert.Equal(2, page.Count);
        Assert.Equal(["w1", "w2"], page.Groups.SelectMany(g => g.Rows).Select(r => r.Id));

        page.ShowFinished = true;
        Assert.Equal(1, _archive.Lists);
        Assert.Equal(3, page.Count);
    }

    [Fact]
    [Trait("AC", "finished.filter")]
    public void AWorkspaceLeavingTheLiveList_ReadsTheArchiveAgain_OnTheNextShowing()
    {
        List(Live("w1"), Live("w2"));
        Archive(Merged);
        var page = Create();
        page.ShowFinished = true;
        page.ShowFinished = false;

        List(Live("w1"));
        Archive(Merged, Abandoned);
        page.ShowFinished = true;

        Assert.Equal(2, _archive.Lists);
        Assert.Equal(2, page.Count);
    }

    [Fact]
    [Trait("AC", "finished.filter")]
    public void Refresh_WhileFinished_ReadsTheArchiveAgain()
    {
        List(Live("w1"));
        Archive(Merged);
        var page = Create();
        page.ShowFinished = true;

        page.RefreshCommand.Execute(null);

        Assert.Equal(2, _archive.Lists);
    }

    [Fact]
    [Trait("AC", "finished.list")]
    public void Groups_TodayYesterdayWeekMonth_NewestFirst()
    {
        List();
        Archive(LastMonth, Released, Merged, Abandoned);
        var page = Create();

        page.ShowFinished = true;

        Assert.Equal(["today", "yesterday", "week", "2026-11"], page.FinishedGroups.Select(g => g.Key));
        Assert.Equal(["今天", "昨天", "本週稍早"], page.FinishedGroups.Take(3).Select(g => g.Title));
        Assert.Contains("11", page.FinishedGroups[3].Title, StringComparison.Ordinal);
        Assert.Equal([1, 1, 1, 1], page.FinishedGroups.Select(g => g.Count));
        Assert.Equal(["WorkspaceGroup-today", "WorkspaceGroup-yesterday", "WorkspaceGroup-week", "WorkspaceGroup-2026-11"],
            page.FinishedGroups.Select(g => g.AutomationId));
        Assert.Equal([Merged.Id, Abandoned.Id, Released.Id, LastMonth.Id], RowIds(page));
    }

    [Fact]
    [Trait("AC", "finished.list")]
    public void MergedRow_ShowsResultPrClosingTimeAndDuration()
    {
        List();
        Archive(Merged, Abandoned, Released);
        var page = Create();

        page.ShowFinished = true;

        var row = Row(page, Merged.Id);
        Assert.Equal(Merged.Title, row.Title);
        Assert.Equal("feat", row.Type);
        Assert.Equal("merged", row.ResultKey);
        Assert.Equal("已合併", row.ResultText);
        Assert.Equal("#29", row.PrText);
        Assert.Equal("https://github.com/o/r/pull/29", row.PrUrl);
        Assert.Equal("21:54", row.ClosedText);
        Assert.Equal("歷時 5 小時 23 分", row.DurationText);
        Assert.Null(row.ReasonText);
    }

    [Theory]
    [Trait("AC", "detail.finished-mr-link")]
    [InlineData("https://github.com/o/r/pull/29", "feat · #29 · ")]
    [InlineData("https://gitlab.example.com/g/p/-/merge_requests/17", "feat · !17 · ")]
    [InlineData("https://example.com/changes/latest", "feat · PR/MR · ")]
    public void TheTooltip_NamesTheLinkAsItsPlatformDoes(string url, string text)
    {
        List();
        Archive(Merged with { Pr = url });
        var page = Create();

        page.ShowFinished = true;

        Assert.Contains(text, Row(page, Merged.Id).ToolTipText, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "finished.list")]
    public void AbandonedRow_ShowsItsReason_AndTheDayItClosed()
    {
        List();
        Archive(Merged, Abandoned);
        var page = Create();

        page.ShowFinished = true;

        var row = Row(page, Abandoned.Id);
        Assert.Equal("abandoned", row.ResultKey);
        Assert.Equal("已放棄", row.ResultText);
        Assert.Equal("原因：改用 quick notes", row.ReasonText);
        Assert.Equal("12/16（三）16:02", row.ClosedText);
        Assert.Equal("歷時 1 小時 10 分", row.DurationText);
        Assert.Null(row.PrText);
    }

    [Fact]
    [Trait("AC", "finished.list")]
    public void ReleasedRow_HasNoPrLink()
    {
        List();
        Archive(Released);
        var page = Create();

        page.ShowFinished = true;

        var row = Row(page, Released.Id);
        Assert.Equal("released", row.ResultKey);
        Assert.Equal("已發佈", row.ResultText);
        Assert.Null(row.PrText);
        Assert.Null(row.PrUrl);
        Assert.Equal("歷時 5 分", row.DurationText);
    }

    [Fact]
    [Trait("AC", "finished.list")]
    public void Open_GoesToTheReadOnlyDetail()
    {
        List();
        Archive(Merged);
        var page = Create();
        page.ShowFinished = true;
        var row = Row(page, Merged.Id);

        page.OpenCommand.Execute(row);

        Assert.Equal([Merged.Id], _opener.OpenedFinished);
        Assert.Empty(_opener.Opened);
    }

    [Fact]
    [Trait("AC", "finished.search")]
    public void Search_FiltersByTitleOrId_IgnoringCase_AndDropsEmptyGroups()
    {
        List();
        Archive(Merged, Abandoned, Released, LastMonth);
        var page = Create();
        page.ShowFinished = true;

        page.SearchText = "EXPORT";
        Assert.Equal([Abandoned.Id], RowIds(page));
        Assert.Equal(["yesterday"], page.FinishedGroups.Select(g => g.Key));
        Assert.False(page.IsNoMatch);

        page.SearchText = "release-v0";
        Assert.Equal([Released.Id], RowIds(page));
    }

    [Fact]
    [Trait("AC", "finished.search")]
    public void Search_WithoutMatch_ShowsNoMatch_AndClearBringsEveryRowBack()
    {
        List();
        Archive(Merged, Abandoned, Released, LastMonth);
        var page = Create();
        page.ShowFinished = true;

        page.SearchText = "zzz";
        Assert.True(page.IsNoMatch);
        Assert.Empty(RowIds(page));
        Assert.Equal("沒有標題或 ID 含「zzz」的已結束工作區。", page.NoMatchText);

        page.ClearSearchCommand.Execute(null);

        Assert.Equal(string.Empty, page.SearchText);
        Assert.False(page.IsNoMatch);
        Assert.Equal(4, RowIds(page).Length);
    }

    [Fact]
    [Trait("AC", "finished.states")]
    public void Loading_WhileTheFirstArchiveListRuns()
    {
        List(Live("w1"));
        var gate = new TaskCompletionSource<CliResult<IReadOnlyList<ArchivedTask>>>();
        _archive.ListGate = gate;
        var page = Create();

        page.ShowFinished = true;
        Assert.True(page.IsLoading);
        Assert.Equal("正在讀取已結束的工作區…", page.LoadingText);

        gate.SetResult(CliResult<IReadOnlyList<ArchivedTask>>.Ok([Merged], string.Empty));
        Assert.False(page.IsLoading);
        Assert.Equal(1, page.Count);
    }

    [Fact]
    [Trait("AC", "finished.states")]
    public void EmptyArchive_SaysWhatShowsHere()
    {
        List(Live("w1"));
        Archive();
        var page = Create();

        page.ShowFinished = true;

        Assert.True(page.IsEmpty);
        Assert.Equal("這個 repo 還沒有已結束的工作區。合併、發佈，或附上原因放棄的工作區會出現在這裡。", page.EmptyText);

        page.ShowFinished = false;
        Assert.False(page.IsEmpty);
    }

    [Fact]
    [Trait("AC", "finished.states")]
    public void FailedList_ShowsTheCliMessage()
    {
        List(Live("w1"));
        _archive.ListResult = CliResult<IReadOnlyList<ArchivedTask>>.Failed("sforge archive list exited with code 1.");
        var page = Create();

        page.ShowFinished = true;

        Assert.Equal("無法讀取已結束的工作區：sforge archive list exited with code 1.", page.ErrorText);
    }

    [Fact]
    [Trait("AC", "finished.states")]
    public void CliWithoutArchive_SaysItIsTooOld_AndHowToUpdate()
    {
        List(Live("w1"));
        _archive.ListResult = CliResult<IReadOnlyList<ArchivedTask>>.TooOld("Unknown command 'archive'.");
        var page = Create();

        page.ShowFinished = true;

        Assert.NotNull(page.ErrorText);
        Assert.Contains("已結束", page.ErrorText, StringComparison.Ordinal);
        Assert.Contains("/sforge:setup --cli", page.ErrorText, StringComparison.Ordinal);
    }
}
