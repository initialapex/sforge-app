using Sforge.App.Core.Cli;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.IssuesHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>When the Issues page reads the list again (refresh-trigger, row-link-timing).</summary>
public sealed class IssuesRefreshTests
{
    private static readonly Guid Chat = Guid.Parse("b1000000-0000-0000-0000-000000000001");

    private readonly IssuesHarness _h = new();

    private async Task<IssuesViewModel> ShownAsync()
    {
        _h.Returns(Issue(58, "Crash on reconnect"), Issue(55, "Dark theme"));
        var page = _h.Create();
        await page.ShowAsync();
        return page;
    }

    [Fact]
    [Trait("AC", "issues.refresh-triggers")]
    public async Task ShowingThePageAndRefresh_EachReadOnce()
    {
        var page = await ShownAsync();

        await page.ShowAsync();
        await page.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(3, _h.Source.Lists.Count);
    }

    [Fact]
    [Trait("AC", "issues.refresh-triggers")]
    public async Task WhileARereadRuns_TheOldRowsStay_AndItSaysUpdating()
    {
        var page = await ShownAsync();
        _h.Source.HeldList = new();

        var refresh = page.RefreshCommand.ExecuteAsync(null);

        Assert.Equal([58, 55], page.Rows.Select(r => r.Number));
        Assert.Equal("正在更新…", page.RefreshText);
        Assert.False(page.IsLoading);

        _h.Source.HeldList.SetResult(CliResult<IssueList>.Ok(new IssueList("github", [Issue(58, "Crash on reconnect")]), string.Empty));
        await refresh;

        Assert.Equal([58], page.Rows.Select(r => r.Number));
        Assert.NotEqual("正在更新…", page.RefreshText);
    }

    [Fact]
    [Trait("AC", "issues.refresh-triggers")]
    public async Task ACreatedIssue_ReadsOnce()
    {
        var page = await ShownAsync();
        page.NewIssueCommand.Execute(null);
        page.NewIssueTitle = "T";

        await page.CreateIssueCommand.ExecuteAsync(null);

        Assert.Equal(2, _h.Source.Lists.Count);
    }

    [Fact]
    [Trait("AC", "issues.refresh-triggers")]
    public async Task AnIssueChatThatLinksToItsWorkspace_ReadsOnce()
    {
        var workspace = Ws("20261218-reconnect");
        _h.List();
        var page = await ShownAsync();
        _h.OpenIssueTask(Chat, 58, "Crash on reconnect");
        _h.List(workspace);
        var before = _h.Source.Lists.Count;

        _h.EnterWorktree(Chat, workspace);

        Assert.Equal(before + 1, _h.Source.Lists.Count);
    }

    [Fact]
    [Trait("AC", "issues.refresh-triggers")]
    public async Task OtherChangesAndTime_ReadNothing()
    {
        _h.List();
        await ShownAsync();

        _h.List(Ws("20261218-other"));
        _h.Time.Advance(TimeSpan.FromMinutes(30));

        Assert.Single(_h.Source.Lists);
    }
}
