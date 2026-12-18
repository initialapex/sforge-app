using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.IssuesHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The rows of the Issues page, and an issue a workspace already has (issues-mockup, issue-task-link).</summary>
public sealed class IssuesRowsTests
{
    private readonly IssuesHarness _h = new();

    private static IssueRowViewModel Row(IssuesViewModel page, int number) => Assert.Single(page.Rows, r => r.Number == number);

    private async Task<IssuesViewModel> ShownAsync()
    {
        _h.Returns(
            Issue(58, "Inbox count does not update", labels: ["bug", "good first issue"], assignees: ["initialapex"]),
            Issue(57, "Show the PR link", labels: ["enhancement"], workshop: "20261218-pr-link", minutesAgo: 60));
        var page = _h.Create();
        await page.ShowAsync();
        return page;
    }

    [Fact]
    [Trait("AC", "issues.rows")]
    public async Task ARow_ShowsNumberTitleLabelsAssigneesTimeAndStart()
    {
        var page = await ShownAsync();

        Assert.Equal([58, 57], page.Rows.Select(r => r.Number));
        var row = Row(page, 58);
        Assert.Equal(("IssueRow-58", "#58", "Inbox count does not update"), (row.AutomationId, row.NumberText, row.Title));
        Assert.Equal(
            [("bug", "IssueLabel-58-bug"), ("good first issue", "IssueLabel-58-good-first-issue")],
            row.Labels.Select(l => (l.Name, l.AutomationId)));
        Assert.Equal("@initialapex", row.AssigneesText);
        Assert.Equal("12 分鐘前更新", row.TimeText);
        Assert.Equal(("none", true, true, "開工作"), (row.StateKey, row.IsStartShown, row.CanStart, row.StartText));
        Assert.Null(row.StatusText);
        Assert.False(row.IsWorkspaceShown);
        Assert.False(row.IsRetryShown);
        Assert.False(row.IsChatShown);
    }

    [Fact]
    [Trait("AC", "issues.rows")]
    public async Task AnIssueAWorkspaceHas_IsInProgress_AndGoesToTheWorkspace()
    {
        var page = await ShownAsync();

        var row = Row(page, 57);
        Assert.Equal(("working", "工作中 · 20261218-pr-link", "20261218-pr-link"), (row.StateKey, row.StatusText, row.WorkspaceId));
        Assert.True(row.IsWorkspaceShown);
        Assert.False(row.IsStartShown);
        Assert.Null(row.AssigneesText);

        page.OpenWorkspaceCommand.Execute(row);

        Assert.Equal(["20261218-pr-link"], _h.Opener.Opened);
    }

    [Fact]
    [Trait("AC", "issues.rows")]
    public async Task TheCount_IsTheNumberOfIssues()
    {
        var page = await ShownAsync();

        Assert.Equal("2", page.CountText);
    }
}
