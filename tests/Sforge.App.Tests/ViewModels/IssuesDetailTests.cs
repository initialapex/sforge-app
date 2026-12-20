using Sforge.App.Core.Cli;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.IssuesHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The body of the selected issue (issue-detail, issues-mockup).</summary>
public sealed class IssuesDetailTests
{
    private static readonly Core.Cli.IssueSummary I58 = Issue(58, "Inbox count does not update", labels: ["bug"], assignees: ["initialapex"]);
    private static readonly Core.Cli.IssueSummary I55 = Issue(55, "Dark theme phase bar");

    private readonly IssuesHarness _h = new();

    private static IssueRowViewModel Row(IssuesViewModel page, int number) => Assert.Single(page.Rows, r => r.Number == number);

    private async Task<IssuesViewModel> ShownAsync()
    {
        _h.Returns(I58, I55);
        _h.Source.ShowResults[58] = CliResult<IssueDetail>.Ok(Detail(I58, "## Steps\n1. Answer in the panel"), string.Empty);
        _h.Source.ShowResults[55] = CliResult<IssueDetail>.Ok(Detail(I55, "Segments look alike."), string.Empty);
        var page = _h.Create();
        await page.ShowAsync();
        return page;
    }

    [Fact]
    [Trait("AC", "issues.detail")]
    public async Task NothingSelected_AsksToSelectOne()
    {
        var page = await ShownAsync();

        Assert.Equal("none", page.DetailState);
        Assert.Equal("選一個 issue 看它的內文。", page.DetailNoneText);
        Assert.Empty(_h.Source.Shows);
    }

    [Fact]
    [Trait("AC", "issues.detail")]
    public async Task SelectingARow_ReadsAndShowsItsBody()
    {
        var page = await ShownAsync();
        _h.Source.HeldShows[58] = new();

        page.SelectedRow = Row(page, 58);

        Assert.Equal("loading", page.DetailState);
        Assert.Equal([58], _h.Source.Shows);

        _h.Source.HeldShows[58].SetResult(CliResult<IssueDetail>.Ok(Detail(I58, "## Steps\n1. Answer in the panel"), string.Empty));

        Assert.Equal("loaded", page.DetailState);
        Assert.Equal("#58 · 未關閉", page.DetailNumberText);
        Assert.Equal("Inbox count does not update", page.DetailTitle);
        Assert.Equal("## Steps\n1. Answer in the panel", page.DetailBody);
        Assert.Contains("scottchang", page.DetailMeta, StringComparison.Ordinal);
        Assert.Contains("@initialapex", page.DetailMeta, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("AC", "issues.detail")]
    public async Task AnEmptyBody_SaysThereIsNone()
    {
        var page = await ShownAsync();
        _h.Source.ShowResults[55] = CliResult<IssueDetail>.Ok(Detail(I55, "  "), string.Empty);

        page.SelectedRow = Row(page, 55);

        Assert.Equal("這個 issue 沒有內文。", page.DetailBody);
    }

    [Fact]
    [Trait("AC", "issues.detail")]
    public async Task AFailedRead_ShowsTheError_AndReloadReadsAgain()
    {
        var page = await ShownAsync();
        _h.Source.ShowResults[58] = CliResult<IssueDetail>.Failed("Issue 58 does not exist.");

        page.SelectedRow = Row(page, 58);

        Assert.Equal("error", page.DetailState);
        Assert.Equal("無法讀取內文：Issue 58 does not exist.", page.DetailErrorText);

        _h.Source.ShowResults[58] = CliResult<IssueDetail>.Ok(Detail(I58, "Body"), string.Empty);
        await page.ReloadDetailCommand.ExecuteAsync(null);

        Assert.Equal([58, 58], _h.Source.Shows);
        Assert.Equal(("loaded", "Body"), (page.DetailState, page.DetailBody));
    }

    [Fact]
    [Trait("AC", "issues.detail")]
    public async Task ALateAnswerOfTheOldSelection_DoesNotReplaceTheNewOne()
    {
        var page = await ShownAsync();
        _h.Source.HeldShows[58] = new();

        page.SelectedRow = Row(page, 58);
        page.SelectedRow = Row(page, 55);
        _h.Source.HeldShows[58].SetResult(CliResult<IssueDetail>.Ok(Detail(I58, "Old"), string.Empty));

        Assert.Equal(("Dark theme phase bar", "Segments look alike."), (page.DetailTitle, page.DetailBody));
    }

    [Fact]
    [Trait("AC", "issues.detail")]
    public async Task OpenInBrowser_OpensTheIssueUrl()
    {
        var page = await ShownAsync();
        page.SelectedRow = Row(page, 58);

        page.OpenInBrowserCommand.Execute(null);

        Assert.Equal(["https://github.com/initialapex/sforge-app/issues/58"], _h.Links.Opened);
    }
}
