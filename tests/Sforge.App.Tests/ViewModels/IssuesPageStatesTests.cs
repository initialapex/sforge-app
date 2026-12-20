using Sforge.App.Core.Cli;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.IssuesHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The page states of the Issues page (issues-mockup, cli-too-old).</summary>
public sealed class IssuesPageStatesTests
{
    private const string NotLoggedIn = "gh is not logged in to github.com. Run: gh auth login --hostname github.com";

    private readonly IssuesHarness _h = new();

    [Fact]
    [Trait("AC", "issues.page-states")]
    public async Task BeforeTheFirstReadEnds_ItLoads_WithoutACount()
    {
        _h.Source.HeldList = new();
        var page = _h.Create();

        var shown = page.ShowAsync();

        Assert.True(page.IsLoading);
        Assert.Equal("正在讀取 issue…", page.LoadingText);
        Assert.False(page.IsCountShown);

        _h.Source.HeldList.SetResult(CliResult<IssueList>.Ok(new IssueList("github", [Issue(58, "A")]), string.Empty));
        await shown;

        Assert.False(page.IsLoading);
        Assert.True(page.IsCountShown);
        Assert.Equal("1", page.CountText);
    }

    [Fact]
    [Trait("AC", "issues.page-states")]
    public async Task TitleAndLead_NameThePlatform()
    {
        _h.Returns(Issue(58, "A"));
        var page = _h.Create();

        await page.ShowAsync();

        Assert.Equal("Issues", page.Title);
        Assert.Equal("這個 repo 在 GitHub 上的 open issue，最近更新的在最上面。", page.Lead);
    }

    [Fact]
    [Trait("AC", "issues.page-states")]
    public async Task NoOpenIssue_IsEmpty()
    {
        _h.Returns();
        var page = _h.Create();

        await page.ShowAsync();

        Assert.True(page.IsEmpty);
        Assert.Equal("這個 repo 沒有 open issue。按「新增 issue」記下一個問題或需求。", page.EmptyText);
        Assert.Empty(page.Rows);
        Assert.Null(page.ErrorText);
    }

    [Fact]
    [Trait("AC", "issues.page-states")]
    public async Task AFailedFirstRead_ShowsTheCliMessage()
    {
        _h.Source.ListResult = CliResult<IssueList>.Failed(NotLoggedIn);
        var page = _h.Create();

        await page.ShowAsync();

        Assert.Equal("無法讀取 issue：" + NotLoggedIn, page.ErrorText);
        Assert.Empty(page.Rows);
        Assert.False(page.IsEmpty);
        Assert.False(page.IsLoading);
    }

    [Fact]
    [Trait("AC", "issues.page-states")]
    public async Task AFailedReread_KeepsTheOldList_AndShowsTheError()
    {
        _h.Returns(Issue(58, "A"), Issue(55, "B"));
        var page = _h.Create();
        await page.ShowAsync();

        _h.Source.ListResult = CliResult<IssueList>.Failed(NotLoggedIn);
        await page.RefreshCommand.ExecuteAsync(null);

        Assert.Equal([58, 55], page.Rows.Select(r => r.Number));
        Assert.Equal("無法讀取 issue：" + NotLoggedIn, page.ErrorText);
    }

    [Fact]
    [Trait("AC", "issues.page-states")]
    public async Task ACliWithoutTheIssueCommand_ShowsOnlyTheUpdateHint_AndRefresh()
    {
        _h.Source.ListResult = CliResult<IssueList>.TooOld("Unknown command 'issue'.");
        var page = _h.Create();

        await page.ShowAsync();

        Assert.True(page.IsTooOld);
        Assert.Equal(
            "目前的 sforge CLI 還沒有 issue 指令，不能列出或建立 issue。在 Claude Code 裡執行 /sforge:setup --cli 更新，然後按「重新整理」。",
            page.TooOldText);
        Assert.False(page.IsListShown);
        Assert.False(page.IsCountShown);
        Assert.False(page.IsEmpty);
        Assert.Null(page.ErrorText);
        Assert.True(page.RefreshCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "issues.page-states")]
    public async Task ExactlyTheLimit_ShowsTheLimitNote()
    {
        _h.Returns([.. Enumerable.Range(1, 100).Select(n => Issue(n, "Issue " + n))]);
        var page = _h.Create();

        await page.ShowAsync();

        Assert.True(page.IsLimitNoteShown);
        Assert.Equal("只列出最近更新的 100 個 issue。用搜尋或「只看指派給我」縮小範圍。", page.LimitNoteText);
    }

    [Fact]
    [Trait("AC", "issues.page-states")]
    public async Task UnderTheLimit_ShowsNoLimitNote()
    {
        _h.Returns([.. Enumerable.Range(1, 99).Select(n => Issue(n, "Issue " + n))]);
        var page = _h.Create();

        await page.ShowAsync();

        Assert.False(page.IsLimitNoteShown);
        Assert.True(page.IsListShown);
    }
}
