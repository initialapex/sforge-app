using Sforge.App.Core.Cli;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The 待決定 number of the 概要 tab is orange only while questions wait for the developer.</summary>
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

        var open = page.Numbers.Single(n => n.Key == "open");
        Assert.Equal("1", open.Value);
        Assert.False(open.IsAttention);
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

        Assert.True(page.Numbers.Single(n => n.Key == "open").IsAttention);
    }
}
