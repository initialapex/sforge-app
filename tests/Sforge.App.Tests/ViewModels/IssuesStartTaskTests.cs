using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.IssuesHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// A task started from an issue, and the row's state from its chat (start-from-issue, row-link-timing,
/// row-start-failed, issue-session-link).
/// </summary>
public sealed class IssuesStartTaskTests
{
    private const string Title58 = "Crash on reconnect";
    private static readonly Guid Chat = Guid.Parse("c1000000-0000-0000-0000-000000000001");
    private static readonly Guid Other = Guid.Parse("c2000000-0000-0000-0000-000000000002");

    private readonly IssuesHarness _h = new();

    private static IssueRowViewModel Row(IssuesViewModel page, int number) => Assert.Single(page.Rows, r => r.Number == number);

    private async Task<IssuesViewModel> ShownAsync()
    {
        _h.List();
        _h.Returns(Issue(58, Title58), Issue(55, "Dark theme"));
        var page = _h.Create();
        await page.ShowAsync();
        return page;
    }

    private static void AssertCreating(IssueRowViewModel row)
    {
        Assert.Equal(("creating", "正在建立工作區…"), (row.StateKey, row.StatusText));
        Assert.Equal((true, false, "建立中…"), (row.IsStartShown, row.CanStart, row.StartText));
        Assert.False(row.IsChatShown);
    }

    [Fact]
    [Trait("AC", "issues.start-task")]
    public async Task Start_StartsTheIssueTask_ShowsItsChat_AndKeepsThePage()
    {
        var page = await ShownAsync();
        _h.Conversations.NextIds.Enqueue(Chat);
        page.SelectedRow = Row(page, 55);

        await page.StartCommand.ExecuteAsync(Row(page, 58));

        Assert.Equal([(58, Title58)], _h.Conversations.StartedIssues);
        Assert.Empty(_h.Conversations.StartedTasks);
        Assert.Equal([Chat], _h.Panel.ShownSessions);
        Assert.Equal(55, page.SelectedRow?.Number);
    }

    [Fact]
    [Trait("AC", "issues.start-task")]
    public async Task RightAfterStart_TheRowIsCreating_AndCannotStartAgain()
    {
        var page = await ShownAsync();
        _h.Conversations.NextIds.Enqueue(Chat);

        await page.StartCommand.ExecuteAsync(Row(page, 58));

        AssertCreating(Row(page, 58));
        Assert.False(page.StartCommand.CanExecute(Row(page, 58)));

        _h.OpenIssueTask(Chat, 58, Title58);

        AssertCreating(Row(page, 58));
        Assert.Equal(Chat, Row(page, 58).SessionId);
    }

    [Fact]
    [Trait("AC", "issues.start-task")]
    public async Task AStartThatFails_LeavesTheRowStartable()
    {
        var page = await ShownAsync();
        _h.Conversations.Result = false;

        await page.StartCommand.ExecuteAsync(Row(page, 58));

        Assert.Equal(("none", true), (Row(page, 58).StateKey, Row(page, 58).CanStart));
    }

    [Fact]
    [Trait("AC", "issues.start-task")]
    public async Task ATurnThatEndsWithoutAWorkspace_SaysSo_AndShowsTheChat()
    {
        var page = await ShownAsync();
        _h.OpenIssueTask(Chat, 58, Title58);

        _h.EndTurn(Chat);

        var row = Row(page, 58);
        Assert.Equal(("paused", "agent 停下來了，還沒有建立工作區"), (row.StateKey, row.StatusText));
        Assert.Equal((true, false, "建立中…"), (row.IsStartShown, row.CanStart, row.StartText));
        Assert.True(row.IsChatShown);

        page.ShowChatCommand.Execute(row);

        Assert.Equal([Chat], _h.Panel.ShownSessions);
    }

    [Fact]
    [Trait("AC", "issues.start-task")]
    public async Task AChatThatLinksToItsWorkspace_MakesTheRowWorking()
    {
        var workspace = Ws("20261218-reconnect");
        var page = await ShownAsync();
        _h.OpenIssueTask(Chat, 58, Title58);
        _h.List(workspace);

        _h.EnterWorktree(Chat, workspace);

        var row = Row(page, 58);
        Assert.Equal(("working", "工作中 · 20261218-reconnect", "20261218-reconnect"), (row.StateKey, row.StatusText, row.WorkspaceId));
        Assert.True(row.IsWorkspaceShown);
        Assert.False(row.IsStartShown);

        page.OpenWorkspaceCommand.Execute(row);

        Assert.Equal(["20261218-reconnect"], _h.Opener.Opened);
    }

    [Fact]
    [Trait("AC", "issues.start-task")]
    public async Task AClaudeThatDidNotStart_SaysWhy_AndRetryRestartsTheSameChat()
    {
        var page = await ShownAsync();
        _h.OpenIssueTask(Other, 55, "Dark theme");

        _h.FailIssueTask(Other, "claude.exe was not found");

        var row = Row(page, 55);
        Assert.Equal(("failed", "沒有開始：claude.exe was not found"), (row.StateKey, row.StatusText));
        Assert.True(row.IsRetryShown);
        Assert.True(row.IsChatShown);
        Assert.False(row.IsStartShown);

        await page.RetryCommand.ExecuteAsync(row);

        Assert.Equal([Other], _h.Sessions.Restarts);
        Assert.Empty(_h.Conversations.StartedIssues);
    }

    [Fact]
    [Trait("AC", "issues.start-task")]
    public async Task RemovingThePendingRow_MakesTheIssueStartableAgain()
    {
        var page = await ShownAsync();
        _h.OpenIssueTask(Chat, 58, Title58);
        _h.EndTurn(Chat);

        _h.RemovePending(Chat);

        var row = Row(page, 58);
        Assert.Equal(("none", true, "開工作"), (row.StateKey, row.CanStart, row.StartText));
        Assert.False(row.IsChatShown);
    }

    [Fact]
    [Trait("AC", "issues.start-task")]
    public async Task ANewPageOverTheSameChats_ShowsTheSameStates()
    {
        _h.List();
        _h.OpenIssueTask(Chat, 58, Title58);
        _h.EndTurn(Chat);
        _h.OpenIssueTask(Other, 55, "Dark theme");
        _h.FailIssueTask(Other, "claude.exe was not found");
        _h.Returns(Issue(58, Title58), Issue(55, "Dark theme"));

        var page = _h.Create();
        await page.ShowAsync();

        Assert.Equal("paused", Row(page, 58).StateKey);
        Assert.Equal("failed", Row(page, 55).StateKey);
    }

    [Fact]
    [Trait("AC", "issues.start-task")]
    public async Task APlainNewTaskChat_DoesNotMarkAnyIssue()
    {
        var page = await ShownAsync();

        _h.Hub.Apply(new Core.Hub.AgentSessionOpened(Chat, null, "chat-x", Now) { IsChat = true, IsNewTask = true, WorkingDirectory = Repo });
        _h.Hub.Apply(new Core.Hub.MessageSent(Chat, Core.Hub.NewTaskPrompt.Compose("fix #58"), Now));

        Assert.All(page.Rows, r => Assert.Equal("none", r.StateKey));
    }

    [Fact]
    [Trait("AC", "issues.start-task")]
    public async Task WithoutClaudeCode_NothingCanStart()
    {
        _h.Claude.Set(false);
        var page = await ShownAsync();

        Assert.False(page.IsStartAvailable);
        Assert.Equal("找不到 Claude Code，不能從這裡開工作。到「檢查」頁看原因。", page.StartUnavailableText);
        Assert.All(page.Rows, r => Assert.False(r.CanStart));
        Assert.False(page.StartCommand.CanExecute(Row(page, 58)));
        page.NewIssueCommand.Execute(null);
        page.NewIssueTitle = "T";
        Assert.False(page.CreateIssueAndStartCommand.CanExecute(null));
        Assert.True(page.CreateIssueCommand.CanExecute(null));

        _h.Claude.Set(true);

        Assert.Null(page.StartUnavailableText);
        Assert.True(Row(page, 58).CanStart);
        Assert.True(page.CreateIssueAndStartCommand.CanExecute(null));
    }
}
