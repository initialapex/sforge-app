using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The read-only detail page of a finished workshop (finished-design, archived-evidence, open-archived-files).</summary>
public sealed class FinishedDetailTests
{
    private const string ArchiveRoot = FakeArchiveReader.Repo + @"\.sforge\archive\";
    private const string Commit = "1a2b3c4d5e6f7a8b9c0d1e2f3a4b5c6d7e8f9a0b";
    private static readonly TimeSpan Plus8 = TimeSpan.FromHours(8);

    private readonly DetailHarness _h = new();
    private readonly FakeArchiveReader _archive = new();
    private readonly RecordingFileOpener _files = new();
    private readonly FakeLinkOpener _links = new();
    private readonly FakeChatPanel _chat = new();

    public FinishedDetailTests() =>
        _h.Time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("UTC+8", Plus8, "UTC+8", "UTC+8"));

    private static ArchivedTask Task(string id, string status, string? pr = null, string? reason = null) => new(
        id,
        "Title " + id,
        "feat",
        status,
        new DateTimeOffset(2026, 12, 17, 13, 3, 0, Plus8),
        new DateTimeOffset(2026, 12, 17, 13, 53, 0, Plus8),
        pr,
        reason,
        "feat/" + id);

    private static ReqView Req(string phase, IReadOnlyList<OpenView>? open = null, IReadOnlyList<StepView>? steps = null, IReadOnlyList<DecisionView>? decisions = null, IReadOnlyList<CaseView>? cases = null) =>
        DetailHarness.Req(goal: "The goal", decisions: decisions, cases: cases, open: open, steps: steps) with
        {
            Frontmatter = new Dictionary<string, string> { ["phase"] = phase },
        };

    private void Archive(ArchivedTask task, ReqView req, VerifyList? verify = null) =>
        _archive.Details[task.Id] = new ArchivedTaskDetail(task, req, verify);

    private WorkspaceDetailViewModel Create() => new(
        _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(AppLocale.TraditionalChinese), _h.Time,
        _chat, null, null, null, _h.Motion, _archive, _files, _links);

    private static ArchivedTask MergedTask => Task("20261217-merged", "merged", pr: "https://github.com/o/r/pull/25");

    private static ArchivedTask AbandonedTask => Task("20261217-dropped", "abandoned", reason: "改用 quick notes");

    private static IReadOnlyList<StepView> StoppedSteps =>
        [DetailHarness.Step("9", "done"), DetailHarness.Step("10", "done"), DetailHarness.Step("11", "doing"), DetailHarness.Step("12", "todo")];

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task Merged_ShowsAGreenResultBanner_AllPhasesDone_AndNoWorkspaceActions()
    {
        _h.List();
        Archive(MergedTask, Req("pr"));
        var page = Create();

        await page.OpenFinishedAsync(MergedTask.Id);

        Assert.Equal([MergedTask.Id], _archive.Shows);
        Assert.True(page.IsFinished);
        Assert.Equal(MergedTask.Id, page.WorkspaceId);
        Assert.Equal(MergedTask.Title, page.Title);
        Assert.Equal("feat/" + MergedTask.Id, page.Branch);
        Assert.Equal("feat", page.Type);
        Assert.Equal("The goal", page.Goal);

        var result = Assert.IsType<FinishedResultViewModel>(page.Result);
        Assert.Equal("merged", result.ResultKey);
        Assert.Equal("已合併", result.ResultText);
        Assert.True(result.IsSuccess);
        Assert.Equal("12/17（四）13:53", result.ClosedText);
        Assert.Contains("歷時 50 分", result.DurationText, StringComparison.Ordinal);
        Assert.Equal("https://github.com/o/r/pull/25", result.PrUrl);
        Assert.Null(result.ReasonText);
        Assert.Null(page.Banner);

        Assert.All(page.Phases, p => Assert.Equal(PhaseSegment.Done, p.Segment));
        Assert.False(page.OpenFolderCommand.CanExecute(null));
        Assert.False(page.OpenTerminalCommand.CanExecute(null));
        Assert.False(page.AbandonCommand.CanExecute(null));
        Assert.Empty(_chat.Followed);
        Assert.Contains(typeof(WorkspaceDetailViewModel), _h.Navigation.Requested);

        page.OpenPrCommand.Execute(null);
        Assert.Equal(["https://github.com/o/r/pull/25"], _links.Opened);
    }

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task Abandoned_ShowsAMutedBannerWithReasonAndStopPoint_AndThePhaseBarStopsThere()
    {
        _h.List();
        Archive(AbandonedTask, Req("implement", steps: StoppedSteps));
        var page = Create();

        await page.OpenFinishedAsync(AbandonedTask.Id);

        var result = Assert.IsType<FinishedResultViewModel>(page.Result);
        Assert.Equal("abandoned", result.ResultKey);
        Assert.Equal("已放棄", result.ResultText);
        Assert.False(result.IsSuccess);
        Assert.Equal("原因：改用 quick notes", result.ReasonText);
        Assert.Equal("停在 implement", result.StoppedText);
        Assert.Null(result.PrUrl);

        Assert.Equal(
            [PhaseSegment.Done, PhaseSegment.Done, PhaseSegment.Current, PhaseSegment.Todo, PhaseSegment.Todo, PhaseSegment.Todo],
            page.Phases.Select(p => p.Segment));
        Assert.Contains(page.Progress, p => p.Id == "11" && p.Mark == StepMark.Current);
    }

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task Abandoned_OpenEntries_AreReadOnlyCards()
    {
        _h.List();
        Archive(AbandonedTask, Req("implement", open: [DetailHarness.Open("export-folder", "Where do the files go?", ["notes/", "ask"])]));
        var page = Create();

        await page.OpenFinishedAsync(AbandonedTask.Id);

        Assert.Null(page.OpenGroup);
        var card = Assert.Single(page.OpenCards);
        Assert.Equal("export-folder", card.Name);
        Assert.True(card.IsLocked);
        Assert.Equal("已結束，不能再回答", card.LockedText);
    }

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task Back_GoesToTheWorkspaceList()
    {
        _h.List();
        Archive(MergedTask, Req("pr"));
        var page = Create();
        await page.OpenFinishedAsync(MergedTask.Id);

        page.BackCommand.Execute(null);

        Assert.Equal(typeof(WorkspacesViewModel), _h.Navigation.Requested[^1]);
    }

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task OpeningALiveWorkspaceAfterwards_LeavesTheReadOnlyMode()
    {
        _h.List(DetailHarness.Ws("20261217-live"));
        Archive(MergedTask, Req("pr"));
        var page = Create();
        await page.OpenFinishedAsync(MergedTask.Id);

        page.Open("20261217-live");

        Assert.False(page.IsFinished);
        Assert.Null(page.Result);
        Assert.True(page.OpenFolderCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "finished.checks")]
    public async Task ArchivedResults_ShowResultVerifierAndCommit_AndOpenTheirEvidence()
    {
        _h.List();
        var cases = new[] { DetailHarness.Case("x.a", "agent"), DetailHarness.Case("x.b", "auto") };
        var at = new DateTimeOffset(2026, 12, 17, 13, 40, 0, Plus8);
        var verify = new VerifyList(
            Commit,
            [
                new CaseVerification("x.a", "agent", new LatestResult("PASS", Commit, "verifier", "evidence/x.a/tree.png", null, at), true, true, null),
                new CaseVerification("x.b", "auto", new LatestResult("PASS", Commit, "verifier", "evidence/x.b", null, at), true, true, null),
            ],
            new VerifySummary(2, 2, 0, 0, 0, 0));
        Archive(MergedTask, Req("pr", cases: cases), verify);
        var page = Create();

        await page.OpenFinishedAsync(MergedTask.Id);

        var all = page.ManualCases.Concat(page.AutoCases).ToArray();
        Assert.Equal(2, all.Length);
        Assert.All(all, c => Assert.Equal(CaseResult.Pass, c.Result));
        Assert.All(all, c => Assert.Equal("通過", c.ResultText));
        Assert.All(all, c => Assert.Contains("verifier", c.ByText, StringComparison.Ordinal));
        Assert.All(all, c => Assert.Contains("1a2b3c4", c.ByText, StringComparison.Ordinal));
        Assert.Null(page.ArchiveNoteText);

        page.OpenEvidenceCommand.Execute(all.Single(c => c.Id == "x.a"));
        page.OpenEvidenceCommand.Execute(all.Single(c => c.Id == "x.b"));
        Assert.Equal(
            [ArchiveRoot + MergedTask.Id + @"\evidence\x.a\tree.png", ArchiveRoot + MergedTask.Id + @"\evidence\x.b"],
            _files.Opened);
    }

    [Fact]
    [Trait("AC", "finished.checks")]
    public async Task AnArchiveWithoutResults_ShowsTheNote_AndNoResultPerCase()
    {
        _h.List();
        var cases = new[] { DetailHarness.Case("x.a", "agent", evidence: "screenshots per step"), DetailHarness.Case("x.b", "auto", evidence: "XTests") };
        Archive(MergedTask, Req("pr", cases: cases));
        var page = Create();

        await page.OpenFinishedAsync(MergedTask.Id);

        Assert.Equal("這個工作區在 sforge 開始封存驗收結果之前就結束了：每個案例只有它的證據欄位，沒有結果。", page.ArchiveNoteText);
        var all = page.ManualCases.Concat(page.AutoCases).ToArray();
        Assert.Equal(2, all.Length);
        Assert.All(all, c => Assert.Equal("沒有結果紀錄", c.ResultText));
        Assert.All(all, c => Assert.Null(c.EvidencePath));
        Assert.Equal("screenshots per step", all.Single(c => c.Id == "x.a").Evidence);
    }

    [Fact]
    [Trait("AC", "finished.checks")]
    public async Task ADecisionSource_OpensTheArchivedMeetingRecord()
    {
        _h.List();
        var thread = "20261217-1635-askuserquestion-card";
        var decision = DetailHarness.Decision("card-look") with
        {
            Source = new ReqSource(thread + "#20261217083501000-abc123", thread, "20261217083501000-abc123", null),
        };
        Archive(MergedTask, Req("pr", decisions: [decision, DetailHarness.Decision("plain")]));
        var page = Create();

        await page.OpenFinishedAsync(MergedTask.Id);

        var item = page.Decisions.Single(d => d.Name == "card-look");
        Assert.Equal(ArchiveRoot + MergedTask.Id + @"\meetings\" + thread + ".md", item.SourcePath);
        Assert.Null(page.Decisions.Single(d => d.Name == "plain").SourcePath);

        page.OpenSourceCommand.Execute(item);
        Assert.Equal([item.SourcePath!], _files.Opened);
    }
}
