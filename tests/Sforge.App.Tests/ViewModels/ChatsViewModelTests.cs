using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The 對話 page: the chat list, new chats, search, delete, retry and read-only chats (chat-page-layout).</summary>
public sealed class ChatsViewModelTests : IDisposable
{
    private const string W = "20261216-type-filter";

    private static readonly Guid C1 = Guid.Parse("c1000000-0000-0000-0000-000000000001");
    private static readonly Guid C2 = Guid.Parse("c2000000-0000-0000-0000-000000000002");
    private static readonly Guid C3 = Guid.Parse("c3000000-0000-0000-0000-000000000003");

    private readonly ChatHarness _h = new();
    private readonly FakeClaudeTranscripts _transcripts = new();
    private readonly Localizer _localizer = new(AppLocale.TraditionalChinese);

    public void Dispose() => _h.Dispose();

    private ChatsViewModel Create() => new(_h.Hub, _h.Conversations, _h.Sessions, _transcripts, _localizer, _h.Time);

    private static string RowId(Guid chat) => "ChatRow-" + chat.ToString("D");

    private static ChatRowViewModel Row(ChatsViewModel page, Guid chat) => Assert.Single(page.Rows, r => r.AutomationId == RowId(chat));

    // A chat as the conversations start it: no workspace, in the repository's root, its first message sent.
    private void OpenChat(Guid id, string text, int minutesAgo)
    {
        var at = Now.AddMinutes(-minutesAgo);
        _h.Hub.Apply(new AgentSessionOpened(id, null, "chat-" + id.ToString("N")[..4], at) { IsChat = true, WorkingDirectory = Repo });
        _h.Hub.Apply(new MessageSent(id, text, at));
    }

    private void Reply(Guid id, string text, int minutesAgo)
    {
        var at = Now.AddMinutes(-minutesAgo);
        _h.Hub.Apply(new ChatEventReceived(new AssistantText(id, text), at));
        _h.Hub.Apply(new ChatEventReceived(new TurnCompleted(id, "success", false, "ok", 0.1m, 0.1m), at));
    }

    // W as sforge list shows it once the chat's session entered its worktree.
    private static WorkspaceInfo Linking(Guid chat) =>
        Ws(W, "Filter the workspace list by type") with
        {
            Sessions = new ListedSessions([new ListedSession(chat.ToString(), AgentActivity.Running, Now)]),
        };

    private void ListWith(params WorkspaceInfo[] more) => _h.List([Ws(A, "量測匯出"), Ws(B, "設定視窗"), .. more]);

    [Fact]
    [Trait("AC", "chats.new-in-main")]
    public async Task SendingANewChat_StartsIt_AndItsRowIsTitledWithTheFirstLine_Running()
    {
        var page = Create();
        page.NewChatCommand.Execute(null);
        page.DraftText = "look at X\nmore";
        _h.Conversations.NextChatIds.Enqueue(C1);

        var sent = await page.SendAsync("look at X\nmore");
        OpenChat(C1, "look at X\nmore", 0);

        Assert.True(sent);
        Assert.Equal(["look at X\nmore"], _h.Conversations.StartedChats);
        Assert.Empty(_h.Conversations.Sent);
        var row = Assert.Single(page.Rows);
        Assert.Equal((RowId(C1), "look at X", "working", "執行中", false), (row.AutomationId, row.Title, row.StateKey, row.StateText, row.IsDraft));
        Assert.Same(row, page.Selected);
    }

    [Fact]
    [Trait("AC", "chats.new-in-main")]
    public async Task ASecondNewChat_WhileTheFirstRuns_StartsAtOnce_AndBothRowsRun()
    {
        OpenChat(C1, "first question", 1);
        var page = Create();
        page.NewChatCommand.Execute(null);
        _h.Conversations.NextChatIds.Enqueue(C2);

        var sent = await page.SendAsync("second question");
        OpenChat(C2, "second question", 0);

        Assert.True(sent);
        Assert.Equal(["second question"], _h.Conversations.StartedChats);
        Assert.Equal(
            [(RowId(C2), "working"), (RowId(C1), "working")],
            page.Rows.Select(r => (r.AutomationId, r.StateKey)));
    }

    [Fact]
    [Trait("AC", "chats.link-workspace")]
    public void AChatThatOpensAWorkspace_CarriesItsChip_NewUntilTheConversationIsOpened()
    {
        OpenChat(C1, "filter the workspace list by type", 5);
        var page = Create();

        ListWith(Linking(C1));

        var row = Assert.Single(page.Rows);
        Assert.Equal((RowId(C1), (string?)W), (row.AutomationId, row.WorkspaceId));
        Assert.NotNull(row.WorkspaceChip);
        Assert.Contains("type-filter", row.WorkspaceChip, StringComparison.Ordinal);
        Assert.True(row.IsChipNew);

        page.Selected = row;

        Assert.Equal(W, page.Selected?.WorkspaceId);
        Assert.False(Row(page, C1).IsChipNew);
    }

    [Fact]
    [Trait("AC", "chats.link-workspace")]
    public async Task AMessageToALinkedChat_GoesToItsSession_NotToTheWorkspace()
    {
        OpenChat(C1, "filter the workspace list by type", 5);
        Reply(C1, "工作區已開好", 4);
        _h.Hub.Apply(new AgentSessionEnded(C1, true, 0, null, Now.AddMinutes(-3)));
        var page = Create();
        ListWith(Linking(C1));
        page.Selected = Row(page, C1);

        var sent = await page.SendAsync("next");

        Assert.True(sent);
        Assert.Equal([(C1, "next")], _h.Conversations.SentToSessions);
        Assert.Empty(_h.Conversations.Sent);
    }

    [Fact]
    [Trait("AC", "chats.list")]
    public void TheList_HasOneRowForEach_NewestActivityFirst_AWorkspaceConversationWithoutDelete()
    {
        OpenChat(C1, "Fix login", 30);
        OpenChat(C2, "Review parser", 20);
        OpenChat(C3, "filter the workspace list by type", 10);
        _h.Hub.Apply(new AgentSessionOpened(SA, A, A + "-lead", Now.AddMinutes(-15)));
        _h.Hub.Apply(new MessageSent(SA, "/sforge:forge", Now.AddMinutes(-15)));
        var page = Create();

        ListWith(Linking(C3));

        Assert.Equal([RowId(C3), "ChatRow-ws-" + A, RowId(C2), RowId(C1)], page.Rows.Select(r => r.AutomationId));
        var workspace = page.Rows[1];
        Assert.Equal(("量測匯出", false), (workspace.Title, workspace.CanDelete));
        Assert.All(new[] { page.Rows[0], page.Rows[2], page.Rows[3] }, r => Assert.True(r.CanDelete));
        Assert.Equal(["filter the workspace list by type", "Review parser", "Fix login"], new[] { page.Rows[0], page.Rows[2], page.Rows[3] }.Select(r => r.Title));
        Assert.False(page.IsEmpty);
    }

    [Fact]
    [Trait("AC", "chats.list")]
    public void AChatThatWaitsForAPermission_KeepsItsPlace_ShowsWaiting_AndTheInboxCountsIt()
    {
        OpenChat(C1, "Fix login", 30);
        OpenChat(C2, "Review parser", 20);
        var page = Create();
        Assert.Equal([RowId(C2), RowId(C1)], page.Rows.Select(r => r.AutomationId));

        _h.Hub.Apply(new PermissionRequested(InboxHub.Ask(C1, "p1", "sforge start feat login-fix", PermissionRisk.Normal), Now));

        Assert.Equal([RowId(C2), RowId(C1)], page.Rows.Select(r => r.AutomationId));
        var waiting = Row(page, C1);
        Assert.Equal((true, "waiting", "等你允許"), (waiting.IsWaiting, waiting.StateKey, waiting.StateText));
        Assert.False(Row(page, C2).IsWaiting);
        var inbox = InboxBuilder.Build(_h.Hub.State);
        Assert.Contains(inbox.Sections.SelectMany(s => s.Items), i => i is PermissionItem p && p.Permission.Ask.RequestId == "p1");
        Assert.Equal(1, inbox.Count);
    }

    [Fact]
    [Trait("AC", "chats.list")]
    public void NoChat_ShowsTheEmptyText()
    {
        var page = Create();

        Assert.True(page.IsEmpty);
        Assert.Empty(page.Rows);
        Assert.Equal("還沒有對話。在右邊寫下要做的事，按 Ctrl+Enter 開始。", _localizer.Get("chats.empty"));
    }

    [Fact]
    [Trait("AC", "chats.draft")]
    public void CtrlN_OnAnyPage_ShowsTheChatPage_WithASelectedDraftOnTop()
    {
        OpenChat(C1, "Fix login", 30);
        var page = Create();
        var navigation = new FakeNavigationService();
        var shell = new MainViewModel(navigation, _localizer, _h.Panel, _h.Hub, page);
        shell.SelectedNavigationItem = shell.NavigationItems[0];

        shell.NewChatCommand.Execute(null);

        Assert.Equal(typeof(ChatsViewModel), navigation.Requested[^1]);
        Assert.Same(shell.NavigationItems.Single(i => i.AutomationId == "NavChat"), shell.SelectedNavigationItem);
        var draft = page.Rows[0];
        Assert.Equal(("ChatRow-draft", true, "新對話", "尚未送出", false), (draft.AutomationId, draft.IsDraft, draft.Title, draft.StateText, draft.CanDelete));
        Assert.Same(draft, page.Selected);
        Assert.Equal([RowId(C1)], page.Rows.Skip(1).Select(r => r.AutomationId));
        Assert.Equal("要做什麼？", _localizer.Get("chat.new.title"));
    }

    [Fact]
    [Trait("AC", "chats.draft")]
    public void NewChat_Twice_KeepsOneDraft()
    {
        OpenChat(C1, "Fix login", 30);
        var page = Create();

        page.NewChatCommand.Execute(null);
        page.NewChatCommand.Execute(null);

        Assert.Single(page.Rows, r => r.IsDraft);
        Assert.True(page.Rows[0].IsDraft);
    }

    [Fact]
    [Trait("AC", "chats.draft")]
    public void SelectingAnotherRow_WithoutTyping_RemovesTheDraft()
    {
        OpenChat(C1, "Fix login", 30);
        var page = Create();
        page.NewChatCommand.Execute(null);
        Assert.True(page.Rows[0].IsDraft);

        page.Selected = Row(page, C1);

        Assert.DoesNotContain(page.Rows, r => r.IsDraft);
        Assert.Equal([RowId(C1)], page.Rows.Select(r => r.AutomationId));
    }

    [Fact]
    [Trait("AC", "chats.kept")]
    public void RestoredChats_AreListed_AlsoOneWhoseWorkspaceIsClosed()
    {
        _h.Hub.Apply(new SessionRestored(C1, null, "chat-c1", [new MessageSent(C1, "explain sforge guard", Now.AddDays(-2))], Now.AddDays(-2))
        {
            IsChat = true,
            WorkingDirectory = Repo,
        });
        _h.Hub.Apply(new SessionRestored(C2, W, "chat-c2", [new MessageSent(C2, "filter the workspace list by type", Now.AddDays(-1))], Now.AddDays(-1))
        {
            IsChat = true,
            WorkingDirectory = Repo,
        });

        var page = Create();

        Assert.Equal(
            [(RowId(C2), "filter the workspace list by type"), (RowId(C1), "explain sforge guard")],
            page.Rows.Select(r => (r.AutomationId, r.Title)));
    }

    [Fact]
    [Trait("AC", "chats.delete")]
    public async Task DeletingAFinishedChat_AsksInTheRow_EscRestoresIt_ConfirmDeletesIt()
    {
        OpenChat(C1, "review PR #18 的 release zip 腳本", 60);
        Reply(C1, "整體可以合併。", 59);
        var page = Create();

        page.DeleteCommand.Execute(Row(page, C1));

        var asking = Row(page, C1);
        Assert.True(asking.IsConfirmingDelete);
        Assert.Equal("刪除「review PR #18 的 release zip 腳本」？", asking.DeleteQuestion);
        Assert.Contains("對話內容會從 app 移除，不能復原。", asking.DeleteNote, StringComparison.Ordinal);
        Assert.DoesNotContain("先停止", asking.DeleteNote, StringComparison.Ordinal);

        page.CancelDeleteCommand.Execute(asking);

        Assert.False(Row(page, C1).IsConfirmingDelete);
        Assert.Empty(_h.Conversations.DeletedChats);

        page.DeleteCommand.Execute(Row(page, C1));
        await page.ConfirmDeleteCommand.ExecuteAsync(Row(page, C1));
        _h.Hub.Apply(new ChatDeleted(C1, Now));

        Assert.Equal([C1], _h.Conversations.DeletedChats);
        Assert.DoesNotContain(page.Rows, r => r.AutomationId == RowId(C1));
    }

    [Fact]
    [Trait("AC", "chats.delete")]
    public async Task DeletingARunningChat_SaysItStopsItFirst_ThenDeletesIt()
    {
        OpenChat(C2, "分析 ForgeHub 的事件順序", 1);
        var page = Create();

        page.DeleteCommand.Execute(Row(page, C2));

        var asking = Row(page, C2);
        Assert.True(asking.IsConfirmingDelete);
        Assert.Contains("這段對話還在執行，刪除會先停止它。", asking.DeleteNote, StringComparison.Ordinal);

        await page.ConfirmDeleteCommand.ExecuteAsync(asking);

        Assert.Equal([C2], _h.Conversations.DeletedChats);
    }

    [Fact]
    [Trait("AC", "chats.delete")]
    public async Task DeletingALinkedChat_LeavesTheList_AndItsWorkspaceConversationRowAppears()
    {
        OpenChat(C3, "filter the workspace list by type", 10);
        Reply(C3, "工作區已開好", 9);
        var page = Create();
        ListWith(Linking(C3));
        Assert.Equal([RowId(C3)], page.Rows.Select(r => r.AutomationId));

        page.DeleteCommand.Execute(Row(page, C3));
        await page.ConfirmDeleteCommand.ExecuteAsync(Row(page, C3));
        _h.Hub.Apply(new ChatHidden(C3, Now));

        Assert.Equal([C3], _h.Conversations.DeletedChats);
        var workspace = Assert.Single(page.Rows);
        Assert.Equal(("ChatRow-ws-" + W, false), (workspace.AutomationId, workspace.CanDelete));
    }

    [Fact]
    [Trait("AC", "chats.search")]
    public void Search_MatchesTheTitleAndTheLastReply_IgnoringCase()
    {
        OpenChat(C1, "Fix login", 30);
        Reply(C1, "Done.", 29);
        OpenChat(C2, "Review parser", 20);
        Reply(C2, "Found 3 issues\nFirst: the tokenizer.", 19);
        var page = Create();
        Assert.Equal("Found 3 issues", Row(page, C2).LastReply);

        page.SearchText = "login";
        Assert.Equal(["Fix login"], page.Rows.Select(r => r.Title));

        page.SearchText = "issues";
        Assert.Equal(["Review parser"], page.Rows.Select(r => r.Title));

        page.SearchText = "LOGIN";
        Assert.Equal(["Fix login"], page.Rows.Select(r => r.Title));
        Assert.False(page.IsNoMatch);
    }

    [Fact]
    [Trait("AC", "chats.search")]
    public void ASearchWithoutMatch_SaysSo_AndClearingShowsAllRows()
    {
        OpenChat(C1, "Fix login", 30);
        OpenChat(C2, "Review parser", 20);
        Reply(C2, "Found 3 issues", 19);
        var page = Create();

        page.SearchText = "zzz";

        Assert.Empty(page.Rows);
        Assert.True(page.IsNoMatch);
        Assert.Equal("沒有符合「zzz」的對話。", page.NoMatchText);
        Assert.Equal("清除搜尋", _localizer.Get("chats.clearSearch"));

        page.ClearSearchCommand.Execute(null);

        Assert.Equal(string.Empty, page.SearchText);
        Assert.False(page.IsNoMatch);
        Assert.Equal(["Review parser", "Fix login"], page.Rows.Select(r => r.Title));
    }

    [Fact]
    [Trait("AC", "chats.search-without-chats")]
    public void ASearch_WithoutAnyChat_ShowsOnlyTheEmptyText()
    {
        var page = Create();

        page.SearchText = "abc";

        Assert.True(page.IsEmpty);
        Assert.False(page.IsNoMatch);
        Assert.Equal(string.Empty, page.NoMatchText);
    }

    [Fact]
    [Trait("AC", "chats.search-without-chats")]
    public void ASearch_WithOnlyTheDraft_NeverSaysNoMatch()
    {
        var page = Create();
        page.NewChatCommand.Execute(null);

        page.SearchText = "abc";

        Assert.True(page.IsEmpty);
        Assert.False(page.IsNoMatch);
    }

    [Fact]
    [Trait("AC", "chats.failed-readonly")]
    public async Task AFailedChat_ShowsFailed_AndRetryResumesTheSameSession()
    {
        OpenChat(C1, "為什麼 WebView2 在 200% 縮放下文字會糊", 180);
        _h.Hub.Apply(new AgentSessionEnded(C1, false, 1, "API Error: 529 overloaded_error", Now.AddMinutes(-179)));
        var page = Create();

        var failed = Row(page, C1);
        Assert.Equal((true, "failed", "失敗", false), (failed.IsFailed, failed.StateKey, failed.StateText, failed.IsReadOnly));

        page.Selected = failed;
        await page.RetryCommand.ExecuteAsync(null);

        Assert.Equal([C1], _h.Sessions.Restarts);
    }

    [Fact]
    [Trait("AC", "chats.failed-readonly")]
    public void AChatWhoseTranscriptIsGone_IsReadOnly_AndItsConversationStillShows()
    {
        OpenChat(C1, "Fix login", 60);
        Reply(C1, "Done.", 59);
        _h.Hub.Apply(new AgentSessionEnded(C1, true, 0, null, Now.AddMinutes(-58)));
        OpenChat(C2, "解釋 sforge guard 的風險分級", 50);
        Reply(C2, "guard 分三級", 49);
        _h.Hub.Apply(new AgentSessionEnded(C2, true, 0, null, Now.AddMinutes(-48)));
        _transcripts.Missing.Add(C2.ToString());
        var page = Create();

        var gone = Row(page, C2);
        Assert.Equal((true, "只能閱讀"), (gone.IsReadOnly, gone.StateText));
        Assert.False(Row(page, C1).IsReadOnly);

        page.Selected = gone;

        Assert.Same(gone, page.Selected);
        Assert.True(page.Selected?.IsReadOnly);
        Assert.Equal("開新對話", _localizer.Get("chat.readOnly.new"));
    }
}
