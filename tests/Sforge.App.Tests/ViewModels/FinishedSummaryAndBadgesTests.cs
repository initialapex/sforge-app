using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// The 概要 tab of a finished workshop shows its content although the status banner is absent (the result banner
/// replaces it), and the tab headers carry no "waits for you" badge: nothing of a finished workshop can be answered.
/// </summary>
public sealed class FinishedSummaryAndBadgesTests
{
    private static readonly TimeSpan Plus8 = TimeSpan.FromHours(8);

    private readonly DetailHarness _h = new();
    private readonly FakeArchiveReader _archive = new();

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

    private static ReqView Req(string phase, IReadOnlyList<OpenView>? open = null) =>
        DetailHarness.Req(open: open, steps: [DetailHarness.Step("1", "done")]) with
        {
            Frontmatter = new Dictionary<string, string> { ["phase"] = phase },
        };

    private WorkspaceDetailViewModel Create() => new(
        _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(AppLocale.TraditionalChinese), _h.Time,
        new FakeChatPanel(), null, null, null, _h.Motion, _archive, new RecordingFileOpener(), new FakeLinkOpener());

    [Theory]
    [InlineData("merged")]
    [InlineData("abandoned")]
    [Trait("AC", "finished.detail")]
    public async Task Finished_HasItsSummary_WithoutTheLiveBanner(string status)
    {
        _h.List();
        _archive.Details["20261217-x"] = new ArchivedTaskDetail(Task("20261217-x", status, "r"), Req("implement"), null);
        var page = Create();

        await page.OpenFinishedAsync("20261217-x");

        Assert.Null(page.Banner);
        Assert.True(page.HasSummary);
        Assert.Equal("The goal", page.Goal);
    }

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task FinishedThatFailedToRead_HasNoSummary()
    {
        _h.List();
        var page = Create();

        await page.OpenFinishedAsync("20261217-unknown");

        Assert.False(page.HasSummary);
        Assert.NotNull(page.ErrorText);
    }

    [Fact]
    public void Live_HasNoSummaryWhileLoading_AndOneOnceRead()
    {
        _h.List(DetailHarness.Ws("w1"));
        var page = _h.Create();
        page.Open("w1");

        Assert.True(page.IsLoading);
        Assert.False(page.HasSummary);

        _h.Read("w1", DetailHarness.Req(), null);

        Assert.NotNull(page.Banner);
        Assert.True(page.HasSummary);
    }

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task AbandonedWithOpenEntries_HasNoWaitingBadges()
    {
        _h.List();
        _archive.Details["20261217-dropped"] = new ArchivedTaskDetail(
            Task("20261217-dropped", "abandoned", "改用 quick notes"),
            Req("implement", [DetailHarness.Open("a")]),
            null);
        var page = Create();

        await page.OpenFinishedAsync("20261217-dropped");

        Assert.Null(page.SpecBadge);
        Assert.Null(page.ChecksWaitingBadge);
        Assert.Single(page.OpenCards);
    }
}
