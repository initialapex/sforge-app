using Sforge.App.Core.Issues;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.IssuesHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>Search, label and 只看指派給我 of the Issues page (list-filters, mine-only-remembered).</summary>
public sealed class IssuesFiltersTests
{
    private readonly IssuesHarness _h = new();

    private async Task<IssuesViewModel> ShownAsync()
    {
        _h.Returns(
            Issue(58, "Inbox count does not update", labels: ["bug"]),
            Issue(57, "Show the PR link", labels: ["enhancement"]),
            Issue(55, "Dark theme phase bar", labels: ["bug", "ui"]),
            Issue(53, "GitLab merge request links", labels: ["enhancement", "gitlab"]),
            Issue(51, "Chat panel scroll jumps", labels: ["bug"]),
            Issue(49, "Shortcut to fold the chat panel", labels: ["enhancement"]),
            Issue(46, "Search all notes", labels: ["enhancement"]),
            Issue(44, "Slow with 300 finished workspaces", labels: ["performance"]));
        var page = _h.Create();
        await page.ShowAsync();
        return page;
    }

    [Fact]
    [Trait("AC", "issues.filters")]
    public async Task Search_ByLabel_KeepsTheMatchingRows_WithoutANewRead()
    {
        var page = await ShownAsync();

        page.SearchText = "bug";

        Assert.Equal([58, 55, 51], page.Rows.Select(r => r.Number));
        Assert.Equal("3 / 8", page.CountText);
        Assert.Single(_h.Source.Lists);
    }

    [Theory]
    [Trait("AC", "issues.filters")]
    [InlineData("#58")]
    [InlineData("58")]
    public async Task Search_ByNumber_KeepsThatIssue(string text)
    {
        var page = await ShownAsync();

        page.SearchText = text;

        Assert.Equal([58], page.Rows.Select(r => r.Number));
    }

    [Fact]
    [Trait("AC", "issues.filters")]
    public async Task Search_ByTitle_IgnoresCase()
    {
        var page = await ShownAsync();

        page.SearchText = "dark THEME";

        Assert.Equal([55], page.Rows.Select(r => r.Number));
    }

    [Fact]
    [Trait("AC", "issues.filters")]
    public async Task ASearchWithoutMatch_SaysSo_AndClearShowsAllAgain()
    {
        var page = await ShownAsync();

        page.SearchText = "zzz";

        Assert.Empty(page.Rows);
        Assert.True(page.IsNoMatch);
        Assert.Equal("沒有標題、編號或標籤含「zzz」的 issue。", page.NoMatchText);
        Assert.False(page.IsEmpty);

        page.ClearSearchCommand.Execute(null);

        Assert.Equal(string.Empty, page.SearchText);
        Assert.Equal(8, page.Rows.Count);
        Assert.False(page.IsNoMatch);
        Assert.Equal("8", page.CountText);
    }

    [Fact]
    [Trait("AC", "issues.filters")]
    public async Task ALabel_FiltersByIt_AndAgainOrClearRemovesIt()
    {
        var page = await ShownAsync();

        page.FilterByLabelCommand.Execute("bug");

        Assert.Equal([58, 55, 51], page.Rows.Select(r => r.Number));
        Assert.Equal(("bug", "標籤：bug"), (page.LabelFilter, page.LabelFilterText));
        Assert.Equal("3 / 8", page.CountText);

        page.FilterByLabelCommand.Execute("bug");

        Assert.Null(page.LabelFilter);
        Assert.Null(page.LabelFilterText);
        Assert.Equal(8, page.Rows.Count);

        page.FilterByLabelCommand.Execute("enhancement");
        page.ClearLabelFilterCommand.Execute(null);

        Assert.Null(page.LabelFilter);
        Assert.Equal(8, page.Rows.Count);
        Assert.Single(_h.Source.Lists);
    }

    [Fact]
    [Trait("AC", "issues.filters")]
    public async Task LabelAndSearch_Together_KeepRowsThatMatchBoth()
    {
        var page = await ShownAsync();

        page.FilterByLabelCommand.Execute("enhancement");
        page.SearchText = "link";

        Assert.Equal([57, 53], page.Rows.Select(r => r.Number));
    }

    [Fact]
    [Trait("AC", "issues.filters")]
    public async Task MineOnly_ReadsWithAssigneeMe_AndIsRemembered()
    {
        var page = await ShownAsync();

        page.MineOnly = true;
        await WaitForAsync(() => _h.Source.Lists.Count == 2);

        Assert.Equal([false, true], _h.Source.Lists);
        Assert.True(new IssueSettings(DataDir, _h.Files).LoadMineOnly(Repo));

        var again = _h.Create();
        Assert.True(again.MineOnly);
        await again.ShowAsync();

        Assert.True(_h.Source.Lists[^1]);
    }

    [Fact]
    [Trait("AC", "issues.filters")]
    public async Task MineOnly_Off_ReadsWithoutAssignee()
    {
        new IssueSettings(DataDir, _h.Files).SaveMineOnly(Repo, true);
        var page = await ShownAsync();

        page.MineOnly = false;
        await WaitForAsync(() => _h.Source.Lists.Count == 2);

        Assert.Equal([true, false], _h.Source.Lists);
        Assert.False(new IssueSettings(DataDir, _h.Files).LoadMineOnly(Repo));
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition());
    }
}
