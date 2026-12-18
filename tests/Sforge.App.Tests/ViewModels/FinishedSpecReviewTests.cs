using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.DetailHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// 規格 of a finished workshop shows the archived spec read-only: the line comments and the review of a live workspace
/// (review bar, draft count, 送出 review) are not carried over when a finished workshop opens after a live one.
/// </summary>
public sealed class FinishedSpecReviewTests
{
    private static readonly TimeSpan Plus8 = TimeSpan.FromHours(8);

    private readonly DetailHarness _h = new();
    private readonly FakeArchiveReader _archive = new();
    private readonly FakeReviewStore _store = new();

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task AFinishedWorkshopOpenedAfterALiveOne_HasNoReview_AndShowsTheArchivedDecisions()
    {
        _h.List(Ws("20261218-live", "spec"));
        _h.Read("20261218-live", Req("Live goal", [Decision("live-choice")]), Verify());
        var task = new ArchivedTask(
            "20261217-merged",
            "Merged",
            "feat",
            "merged",
            new DateTimeOffset(2026, 12, 17, 13, 3, 0, Plus8),
            new DateTimeOffset(2026, 12, 17, 13, 53, 0, Plus8),
            null,
            null,
            "feat/20261217-merged");
        _archive.Details[task.Id] = new ArchivedTaskDetail(task, Req("Archived goal", [Decision("archived-choice")]), null);
        var page = new WorkspaceDetailViewModel(
            _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(AppLocale.TraditionalChinese), _h.Time,
            new FakeChatPanel(), null, null, null, _h.Motion, _archive, new RecordingFileOpener(), new FakeLinkOpener(), _store);

        page.Open("20261218-live");
        Assert.NotNull(page.Review.GoalLine);

        await page.OpenFinishedAsync(task.Id);

        Assert.True(page.IsFinished);
        Assert.Null(page.Review.GoalLine);
        Assert.Null(page.Review.TabCountText);
        Assert.Equal("Archived goal", page.Goal);
        Assert.Equal(["archived-choice"], page.Decisions.Select(d => d.Name));
    }
}
