using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// Progress and the 驗收 note of a finished workshop as the accepted mockup shows them (finished-design): a merged or
/// released one folds every step into one line, an abandoned one shows where it stopped; the results of an abandoned
/// one carry a note that they are its last before it was dropped.
/// </summary>
public sealed class FinishedProgressAndNoteTests
{
    private static readonly TimeSpan Plus8 = TimeSpan.FromHours(8);

    private readonly DetailHarness _h = new();
    private readonly FakeArchiveReader _archive = new();

    public FinishedProgressAndNoteTests() => _h.List();

    private static ArchivedTask Task(string id, string status, string? reason = null) => new(
        id,
        "Title " + id,
        "feat",
        status,
        new DateTimeOffset(2026, 12, 17, 13, 3, 0, Plus8),
        new DateTimeOffset(2026, 12, 17, 13, 53, 0, Plus8),
        null,
        reason,
        "feat/" + id);

    private static ReqView Req(string phase, IReadOnlyList<StepView> steps, IReadOnlyList<CaseView>? cases = null) =>
        DetailHarness.Req(steps: steps, cases: cases) with { Frontmatter = new Dictionary<string, string> { ["phase"] = phase } };

    private static VerifyList Results(params string[] ids) => new(
        "1a2b3c4d",
        [.. ids.Select(id => new CaseVerification(id, "auto", new LatestResult("PASS", "1a2b3c4d", "verifier", null, null, new DateTimeOffset(2026, 12, 17, 13, 40, 0, Plus8)), true, true, null))],
        new VerifySummary(ids.Length, ids.Length, 0, 0, 0, 0));

    private WorkspaceDetailViewModel Create() => new(
        _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(AppLocale.TraditionalChinese), _h.Time,
        new FakeChatPanel(), null, null, null, _h.Motion, _archive, new RecordingFileOpener(), new FakeLinkOpener());

    private async Task<WorkspaceDetailViewModel> OpenAsync(ArchivedTask task, ReqView req, VerifyList? verify = null)
    {
        _archive.Details[task.Id] = new ArchivedTaskDetail(task, req, verify);
        var page = Create();
        await page.OpenFinishedAsync(task.Id);
        return page;
    }

    private static IReadOnlyList<StepView> Steps(int count, string status = "done") =>
        [.. Enumerable.Range(1, count).Select(k => DetailHarness.Step(k.ToString(System.Globalization.CultureInfo.InvariantCulture), status))];

    [Theory]
    [InlineData("merged")]
    [InlineData("released")]
    [Trait("AC", "finished.detail")]
    public async Task MergedOrReleased_FoldsEveryStepIntoOneLine_ThatExpandsOnClick(string status)
    {
        var page = await OpenAsync(Task("20261217-done", status), Req("pr", Steps(17)));

        Assert.Empty(page.Progress);
        Assert.Equal("17 步都已完成", page.ProgressFoldText);
        Assert.Null(page.ProgressTodoText);

        page.ToggleProgressFoldCommand.Execute(null);
        Assert.Equal(17, page.Progress.Count);
        Assert.Equal("收起較早的步驟", page.ProgressFoldText);

        page.ToggleProgressFoldCommand.Execute(null);
        Assert.Empty(page.Progress);
        Assert.Equal("17 步都已完成", page.ProgressFoldText);
    }

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task Abandoned_ShowsTheStepItStoppedAt_WithTheUsualFoldsAroundIt()
    {
        var steps = Enumerable.Range(1, 16)
            .Select(k => DetailHarness.Step(k.ToString(System.Globalization.CultureInfo.InvariantCulture), k < 8 ? "done" : k == 8 ? "doing" : "todo"))
            .ToArray();

        var page = await OpenAsync(Task("20261217-dropped", "abandoned", "改用 quick notes"), Req("implement", steps));

        var stopped = Assert.Single(page.Progress, p => p.IsCurrent);
        Assert.Equal("8", stopped.Id);
        Assert.Equal("停在這裡", stopped.StateText);
        Assert.Equal("前面 4 步已完成", page.ProgressFoldText);
        Assert.Equal("後面還有 6 步", page.ProgressTodoText);
        Assert.Equal(["5", "6", "7", "8", "9", "10"], page.Progress.Select(p => p.Id));
    }

    [Fact]
    [Trait("AC", "finished.checks")]
    public async Task AbandonedWithResults_ShowsTheLastResultsNote()
    {
        var page = await OpenAsync(
            Task("20261217-dropped", "abandoned", "改用 quick notes"),
            Req("verify", Steps(3), [DetailHarness.Case("x.a")]),
            Results("x.a"));

        Assert.Equal("放棄前最後一次驗收的結果；放棄的工作區沒有通過全部驗收。", page.ArchiveNoteText);
    }

    [Fact]
    [Trait("AC", "finished.checks")]
    public async Task AbandonedWithoutResults_KeepsTheOldArchiveNote_AndMergedWithResultsHasNone()
    {
        var abandoned = await OpenAsync(Task("20261217-dropped", "abandoned", "r"), Req("verify", Steps(3), [DetailHarness.Case("x.a")]));
        Assert.Equal("這個工作區在 sforge 開始封存驗收結果之前就結束了：每個案例只有它的證據欄位，沒有結果。", abandoned.ArchiveNoteText);

        var merged = await OpenAsync(Task("20261217-done", "merged"), Req("pr", Steps(3), [DetailHarness.Case("x.a")]), Results("x.a"));
        Assert.Null(merged.ArchiveNoteText);
    }
}
