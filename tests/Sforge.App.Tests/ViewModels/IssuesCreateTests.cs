using Sforge.App.Core.Cli;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.IssuesHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The new-issue form (create-issue, issues-mockup).</summary>
public sealed class IssuesCreateTests
{
    private const string Url59 = "https://github.com/initialapex/sforge-app/issues/59";

    private readonly IssuesHarness _h = new();

    private async Task<IssuesViewModel> ShownAsync()
    {
        _h.List();
        _h.Returns(Issue(58, "Crash on reconnect"));
        var page = _h.Create();
        await page.ShowAsync();
        return page;
    }

    [Fact]
    [Trait("AC", "issues.create")]
    public async Task NewIssue_OpensTheForm_AndABlankTitleCannotBeCreated()
    {
        var page = await ShownAsync();

        Assert.False(page.IsNewIssueOpen);
        page.NewIssueCommand.Execute(null);

        Assert.True(page.IsNewIssueOpen);
        Assert.False(page.NewIssueCommand.CanExecute(null));
        Assert.False(page.CreateIssueCommand.CanExecute(null));
        Assert.False(page.CreateIssueAndStartCommand.CanExecute(null));

        page.NewIssueTitle = "   ";

        Assert.False(page.CreateIssueCommand.CanExecute(null));

        page.NewIssueTitle = "Crash on resume";

        Assert.True(page.CreateIssueCommand.CanExecute(null));
        Assert.True(page.CreateIssueAndStartCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "issues.create")]
    public async Task Create_SendsTitleAndBody_LocksTheFormWhileItRuns()
    {
        var page = await ShownAsync();
        page.NewIssueCommand.Execute(null);
        page.NewIssueTitle = "Crash on resume";
        page.NewIssueBody = "Steps: resume the laptop";
        _h.Source.HeldCreate = new();

        var create = page.CreateIssueCommand.ExecuteAsync(null);

        Assert.Equal([("Crash on resume", "Steps: resume the laptop")], _h.Source.Creates);
        Assert.True(page.IsCreating);
        Assert.Equal("正在建立 issue…", page.NewIssueStatusText);
        Assert.False(page.CreateIssueCommand.CanExecute(null));
        Assert.False(page.CreateIssueAndStartCommand.CanExecute(null));

        _h.Returns(Issue(59, "Crash on resume", minutesAgo: 0), Issue(58, "Crash on reconnect"));
        _h.Source.HeldCreate.SetResult(CliResult<CreatedIssue>.Ok(new CreatedIssue(59, Url59), string.Empty));
        await create;

        Assert.False(page.IsCreating);
        Assert.Null(page.NewIssueStatusText);
    }

    [Fact]
    [Trait("AC", "issues.create")]
    public async Task ACreatedIssue_ClosesTheForm_RereadsSelectsIt_AndSaysSo()
    {
        var page = await ShownAsync();
        page.NewIssueCommand.Execute(null);
        page.NewIssueTitle = "Crash on resume";
        page.NewIssueBody = "Steps";
        _h.Returns(Issue(59, "Crash on resume", minutesAgo: 0), Issue(58, "Crash on reconnect"));

        await page.CreateIssueCommand.ExecuteAsync(null);

        Assert.False(page.IsNewIssueOpen);
        Assert.Equal((string.Empty, string.Empty), (page.NewIssueTitle, page.NewIssueBody));
        Assert.Equal([59, 58], page.Rows.Select(r => r.Number));
        Assert.Equal(59, page.SelectedRow?.Number);
        var shown = Assert.Single(_h.Notifications.WithAction);
        Assert.Equal("已建立 #59", shown.Message);

        shown.Action();

        Assert.Equal([Url59], _h.Links.Opened);
    }

    [Fact]
    [Trait("AC", "issues.create")]
    public async Task AFailedCreate_SaysWhy_AndKeepsWhatWasTyped()
    {
        var page = await ShownAsync();
        page.NewIssueCommand.Execute(null);
        page.NewIssueTitle = "Crash on resume";
        page.NewIssueBody = "Steps";
        _h.Source.CreateResult = CliResult<CreatedIssue>.Failed("gh is not logged in to github.com.");

        await page.CreateIssueCommand.ExecuteAsync(null);

        Assert.Equal("無法建立 issue：gh is not logged in to github.com.", page.NewIssueErrorText);
        Assert.True(page.IsNewIssueOpen);
        Assert.Equal(("Crash on resume", "Steps"), (page.NewIssueTitle, page.NewIssueBody));
        Assert.True(page.CreateIssueCommand.CanExecute(null));
        Assert.Single(_h.Source.Lists);
        Assert.Empty(_h.Notifications.WithAction);
    }

    [Fact]
    [Trait("AC", "issues.create")]
    public async Task CreateAndStart_StartsTheNewIssuesTask()
    {
        var page = await ShownAsync();
        page.NewIssueCommand.Execute(null);
        page.NewIssueTitle = "Crash on resume";
        _h.Returns(Issue(59, "Crash on resume", minutesAgo: 0), Issue(58, "Crash on reconnect"));

        await page.CreateIssueAndStartCommand.ExecuteAsync(null);

        Assert.Equal([(59, "Crash on resume")], _h.Conversations.StartedIssues);
        Assert.Single(_h.Panel.ShownSessions);
    }

    [Fact]
    [Trait("AC", "issues.create")]
    public async Task CreateAndStart_ThatFailsToCreate_StartsNothing()
    {
        var page = await ShownAsync();
        page.NewIssueCommand.Execute(null);
        page.NewIssueTitle = "Crash on resume";
        _h.Source.CreateResult = CliResult<CreatedIssue>.Failed("offline");

        await page.CreateIssueAndStartCommand.ExecuteAsync(null);

        Assert.Empty(_h.Conversations.StartedIssues);
        Assert.True(page.IsNewIssueOpen);
    }

    [Fact]
    [Trait("AC", "issues.create")]
    public async Task CancelAnEmptyForm_ClosesIt()
    {
        var page = await ShownAsync();
        page.NewIssueCommand.Execute(null);

        page.CancelNewIssueCommand.Execute(null);

        Assert.False(page.IsNewIssueOpen);
        Assert.False(page.IsDiscardConfirmShown);
        Assert.True(page.NewIssueCommand.CanExecute(null));
    }

    [Fact]
    [Trait("AC", "issues.create")]
    public async Task CancelWithText_AsksFirst_KeepEditingKeepsIt_DiscardDropsIt()
    {
        var page = await ShownAsync();
        page.NewIssueCommand.Execute(null);
        page.NewIssueTitle = "Crash on resume";

        page.CancelNewIssueCommand.Execute(null);

        Assert.True(page.IsDiscardConfirmShown);
        Assert.True(page.IsNewIssueOpen);

        page.KeepEditingCommand.Execute(null);

        Assert.False(page.IsDiscardConfirmShown);
        Assert.Equal("Crash on resume", page.NewIssueTitle);

        page.CancelNewIssueCommand.Execute(null);
        page.DiscardNewIssueCommand.Execute(null);

        Assert.False(page.IsNewIssueOpen);
        Assert.Equal(string.Empty, page.NewIssueTitle);
        Assert.Empty(_h.Source.Creates);
    }
}
