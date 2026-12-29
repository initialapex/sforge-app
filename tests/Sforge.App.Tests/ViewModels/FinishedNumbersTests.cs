using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The orange 待決定 of the 規格 tab shows only while questions wait for the developer.</summary>
public sealed class FinishedNumbersTests
{
    private readonly DetailHarness _h = new();
    private readonly FakeArchiveReader _archive = new();

    private WorkspaceDetailViewModel Create() => new(
        _h.Hub, _h.Details, _h.Navigation, _h.Folders, _h.Terminal, new Localizer(AppLocale.TraditionalChinese), _h.Time,
        null, null, null, null, _h.Motion, _archive, new RecordingFileOpener(), new FakeLinkOpener());

    [Fact]
    [Trait("AC", "finished.detail")]
    public async Task AnAbandonedWorkshopsOpenEntries_AreCounted_WithoutAttention()
    {
        _h.List();
        var task = new ArchivedTask("20261217-gone", "Gone", "feat", "abandoned", _h.Time.GetUtcNow().AddHours(-1), _h.Time.GetUtcNow(), null, "reason", "feat/gone");
        var req = DetailHarness.Req(open: [DetailHarness.Open("export-folder")]) with
        {
            Frontmatter = new Dictionary<string, string> { ["phase"] = "implement" },
        };
        _archive.Details[task.Id] = new ArchivedTaskDetail(task, req, null);
        var page = Create();

        await page.OpenFinishedAsync(task.Id);

        Assert.Single(page.OpenCards);
        Assert.Null(page.SpecBadge);
    }

    [Fact]
    [Trait("AC", "finished.detail")]
    public void ALiveWorkspacesOpenEntries_AreOrange()
    {
        var ws = DetailHarness.Ws("20261217-live");
        _h.List(ws);
        _h.Read(ws.Id, DetailHarness.Req(open: [DetailHarness.Open("q")]), DetailHarness.Verify());
        var page = Create();

        page.Open(ws.Id);

        Assert.Equal("1 待決定", page.SpecBadge);
    }
}
