using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.NewTaskHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The 正在建立工作區… rows of new tasks whose chat has not linked yet (pending-row, pending-model).</summary>
public sealed class WorkspacesPendingRowTests
{
    private const string Request1 = "把 README 的標題改成中文\n標題下面的說明也一起改";
    private const string Title1 = "把 README 的標題改成中文";
    private const string Request2 = "工作區清單加上類型篩選";

    private static readonly Guid P1 = Guid.Parse("a1000000-0000-0000-0000-000000000001");
    private static readonly Guid P2 = Guid.Parse("a2000000-0000-0000-0000-000000000002");

    private readonly NewTaskHarness _h = new();

    private static WorkspaceInfo W1 => Ws("20261218-w1", AgentActivity.Running);

    private static WorkspaceInfo W2 => Ws("20261218-readme-zh");

    private static IEnumerable<PendingRowViewModel> AllPending(WorkspacesViewModel page) => page.Groups.SelectMany(g => g.PendingRows);

    private static WorkspaceGroupViewModel Group(WorkspacesViewModel page, string key) => Assert.Single(page.Groups, g => g.Key == key);

    private static PendingRowViewModel Pending(WorkspacesViewModel page, Guid id) => Assert.Single(AllPending(page), r => r.SessionId == id);

    [Fact]
    [Trait("AC", "workspaces.pending-row")]
    public void TwoNewTasks_AreOnTopOfRunning_NewestFirst_TitledWithTheRequest_AndCounted()
    {
        _h.List(W1);
        _h.OpenNewTask(P1, Request1, Now.AddSeconds(-40));
        _h.OpenNewTask(P2, Request2, Now.AddSeconds(-10));

        var page = _h.Create();

        var running = Group(page, "running");
        Assert.Equal([P2, P1], running.PendingRows.Select(r => r.SessionId));
        Assert.Equal([W1.Id], running.Rows.Select(r => r.Id));
        Assert.Equal(3, running.Count);
        Assert.Equal(3, page.Count);
        Assert.Equal(
            [("PendingRow-" + P2.ToString("D"), Request2, Request2), ("PendingRow-" + P1.ToString("D"), Title1, Request1)],
            running.PendingRows.Select(r => (r.AutomationId, r.Title, r.Request)));
        Assert.All(running.PendingRows, r =>
        {
            Assert.Equal(("running", "執行中", "正在建立工作區…", "剛剛送出"), (r.StateKey, r.StateText, r.StatusText, r.TimeText));
            Assert.Equal((false, false), (r.CanRetry, r.CanRemove));
        });
        Assert.Equal([P2, P1], AllPending(page).Select(r => r.SessionId));
    }

    [Fact]
    [Trait("AC", "workspaces.pending-row")]
    public void FiveMinutesLater_TheRowSaysSentFiveMinutesAgo()
    {
        _h.List(W1);
        _h.OpenNewTask(P1, Request1, Now.AddSeconds(-40));
        _h.OpenNewTask(P2, Request2, Now.AddSeconds(-10));
        var page = _h.Create();

        _h.Time.Advance(TimeSpan.FromMinutes(5));
        _h.List(W1);

        Assert.Equal(["5 分鐘前送出", "5 分鐘前送出"], AllPending(page).Select(r => r.TimeText));
    }

    [Fact]
    [Trait("AC", "workspaces.pending-row")]
    public void TheRunningRow_InEnglish()
    {
        _h.List(W1);
        _h.OpenNewTask(P1, Request1, Now.AddSeconds(-10));

        var page = _h.Create(AppLocale.English);

        var row = Pending(page, P1);
        Assert.Equal(("Running", "Creating the workspace…", "sent just now"), (row.StateText, row.StatusText, row.TimeText));

        _h.Time.Advance(TimeSpan.FromMinutes(5));
        _h.List(W1);

        Assert.Equal("sent 5 min ago", Pending(page, P1).TimeText);
    }

    [Fact]
    [Trait("AC", "workspaces.pending-row")]
    public void ChatOfARow_ShowsItsChatInThePanel()
    {
        _h.List(W1);
        _h.OpenNewTask(P1, Request1, Now);
        var page = _h.Create();

        page.ChatPendingCommand.Execute(Pending(page, P1));

        Assert.Equal([P1], _h.Panel.ShownSessions);
    }

    [Fact]
    [Trait("AC", "workspaces.pending-to-workspace")]
    public void WhenTheChatLinks_TheRowBecomesTheWorkspaceRow_AndThePanelKeepsTheSession()
    {
        _h.List(W1);
        _h.OpenNewTask(P1, Request1, Now);
        var page = _h.Create();
        page.ChatPendingCommand.Execute(Pending(page, P1));
        _h.List(W1, W2);

        _h.EnterWorktree(P1, W2);

        Assert.Empty(AllPending(page));
        Assert.Single(page.Groups.SelectMany(g => g.Rows), r => r.Id == W2.Id);
        Assert.Equal(2, page.Count);
        Assert.All(_h.Panel.ShownSessions, s => Assert.Equal(P1, s));
        Assert.All(_h.Panel.Shown, s => Assert.Equal(W2.Id, s.WorkspaceId));
    }

    [Fact]
    [Trait("AC", "workspaces.pending-failed")]
    public void AFailedStart_IsOnTopOfWaiting_StoppedWithTheError_WithRetryChatRemove()
    {
        _h.List(W1, Ws("20261218-w3", AgentActivity.Waiting));
        _h.FailNewTask(P1, Request1, "boom", Now);

        var page = _h.Create();

        var waiting = Group(page, "waiting");
        var row = waiting.PendingRows[0];
        Assert.Equal(P1, row.SessionId);
        Assert.Equal(2, waiting.Count);
        Assert.Equal(("failed", "已停止（錯誤）", "無法建立工作區：boom", Title1), (row.StateKey, row.StateText, row.StatusText, row.Title));
        Assert.Equal((true, true), (row.CanRetry, row.CanRemove));
        Assert.DoesNotContain(Group(page, "running").PendingRows, r => r.SessionId == P1);
    }

    [Fact]
    [Trait("AC", "workspaces.pending-failed")]
    public async Task Retry_RestartsTheSameSession_AndOnSuccessTheRowRunsAgain()
    {
        _h.List(W1);
        _h.FailNewTask(P1, Request1, "boom", Now);
        var page = _h.Create();

        await page.RetryPendingCommand.ExecuteAsync(Pending(page, P1));

        Assert.Equal([P1], _h.Sessions.Restarts);

        // What a restart that succeeds puts on the hub: the session opens again (as RestartAsync opens a chat) and its
        // claude reports its init line.
        _h.Time.Advance(TimeSpan.FromSeconds(5));
        _h.Hub.Apply(new AgentSessionOpened(P1, null, "chat-a100", _h.Time.GetUtcNow()));
        _h.Hub.Apply(new ChatEventReceived(new SessionInitialized(P1, P1.ToString(), "claude-opus"), _h.Time.GetUtcNow()));

        var row = Assert.Single(Group(page, "running").PendingRows);
        Assert.Equal((P1, "running", "正在建立工作區…"), (row.SessionId, row.StateKey, row.StatusText));
        Assert.DoesNotContain(page.Groups.Where(g => g.Key != "running").SelectMany(g => g.PendingRows), r => r.SessionId == P1);
    }

    [Fact]
    [Trait("AC", "workspaces.pending-waiting")]
    public void AFirstTurnWithoutAWorkspace_SaysSo_WithChatAndRemove_AndDoesNotWait()
    {
        _h.List(W2);
        _h.OpenNewTask(P1, Request1, Now.AddMinutes(-2));
        _h.EndTurn(P1, Now.AddMinutes(-1));

        var page = _h.Create();

        Assert.DoesNotContain(page.Groups, g => g.Key == "waiting");
        var row = Assert.Single(Group(page, "paused").PendingRows);
        Assert.Equal(
            (P1, "paused", "停下來了", "agent 停下來了，還沒有建立工作區"),
            (row.SessionId, row.StateKey, row.StateText, row.StatusText));
        Assert.Equal((false, false, true), (row.IsWaiting, row.CanRetry, row.CanRemove));
        Assert.Empty(InboxBuilder.Build(_h.Hub.State).Sections.SelectMany(s => s.Items));
    }

    [Fact]
    [Trait("AC", "workspaces.pending-waiting")]
    public void ARunningTurnThatAsksForPermission_WaitsForYou()
    {
        _h.List(W2);
        _h.OpenNewTask(P1, Request1, Now.AddMinutes(-2));
        _h.Hub.Apply(new PermissionRequested(InboxHub.Ask(P1, "p1", "git status", PermissionRisk.Normal), Now.AddMinutes(-1)));

        var page = _h.Create();

        var row = Assert.Single(Group(page, "waiting").PendingRows);
        Assert.Equal((P1, "waiting", "等你"), (row.SessionId, row.StateKey, row.StateText));
        Assert.DoesNotContain(page.Groups, g => g.Key == "running" && g.PendingRows.Count > 0);
    }

    [Fact]
    [Trait("AC", "workspaces.pending-waiting")]
    public void AWaitingRow_BecomesTheWorkspaceRow_WhenTheChatLinksLater()
    {
        _h.List(W1);
        _h.OpenNewTask(P1, Request1, Now.AddMinutes(-2));
        _h.EndTurn(P1, Now.AddMinutes(-1));
        var page = _h.Create();
        Assert.Single(AllPending(page));

        _h.List(W1, W2);
        _h.Hub.Apply(new MessageSent(P1, "README.md", Now));
        _h.EnterWorktree(P1, W2);

        Assert.Empty(AllPending(page));
        Assert.Single(page.Groups.SelectMany(g => g.Rows), r => r.Id == W2.Id);
    }

    [Fact]
    [Trait("AC", "workspaces.pending-remove")]
    public void Remove_TakesTheRowAwayAtOnce_AndTheChatStaysOnTheChatsPage()
    {
        _h.List(W1);
        _h.OpenNewTask(P1, Request1, Now.AddMinutes(-2));
        _h.EndTurn(P1, Now.AddMinutes(-1));
        var page = _h.Create();

        page.RemovePendingCommand.Execute(Pending(page, P1));

        Assert.Empty(AllPending(page));
        Assert.Equal(1, page.Count);
        Assert.True(Assert.Single(_h.Hub.State.Sessions, s => s.SessionId == P1).HiddenFromPending);
        var chats = new ChatsViewModel(
            _h.Hub, _h.Conversations, _h.Sessions, new FakeClaudeTranscripts(), new Localizer(AppLocale.TraditionalChinese), _h.Time);
        Assert.Contains(chats.Rows, r => r.AutomationId == "ChatRow-" + P1.ToString("D"));
    }

    [Fact]
    [Trait("AC", "workspaces.pending-kept")]
    public void RestoredNewTasks_TheUnlinkedOneHasItsRow_TheLinkedOneOnlyItsWorkspaceRow()
    {
        _h.OpenRepository();
        _h.Hub.Apply(new SessionRestored(P1, null, "chat-a100", [new MessageSent(P1, NewTaskPrompt.Compose(Request1), Now.AddDays(-1))], Now.AddDays(-1))
        {
            IsChat = true,
            IsNewTask = true,
            WorkingDirectory = Repo,
        });
        _h.Hub.Apply(new SessionRestored(P2, W2.Id, "chat-a200", [new MessageSent(P2, NewTaskPrompt.Compose(Request2), Now.AddHours(-2))], Now.AddHours(-2))
        {
            IsChat = true,
            IsNewTask = true,
            WorkingDirectory = Repo,
        });
        _h.List(W1, W2);

        var page = _h.Create();

        var row = Assert.Single(AllPending(page));
        Assert.Equal((P1, Title1), (row.SessionId, row.Title));
        Assert.Single(page.Groups.SelectMany(g => g.Rows), r => r.Id == W2.Id);
        Assert.Equal(3, page.Count);
    }
}
