using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// The conversation in the middle of the 對話 page: the chat web page shows the selected row by its key, or the
/// new-chat prompt (chat-page-layout).
/// </summary>
public sealed class ChatPageViewModelTests : IDisposable
{
    private const string W = "20261216-type-filter";

    private static readonly Guid C1 = Guid.Parse("c1000000-0000-0000-0000-000000000001");
    private static readonly Guid C2 = Guid.Parse("c2000000-0000-0000-0000-000000000002");

    private readonly ChatHarness _h = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly FakeClaudeTranscripts _transcripts = new();
    private readonly FakeWorkspaceOpener _workspaces = new();
    private readonly FakeNavigationService _navigation = new();
    private readonly FakeWebBridge _web = new();

    public ChatPageViewModelTests() => _theme.Start();

    public void Dispose()
    {
        _theme.Dispose();
        _h.Dispose();
    }

    private static string Key(Guid chat) => "ChatRow-" + chat.ToString("D");

    private HeaderView Header => _web.Posted.Select(m => m switch
    {
        ConversationMessage c => c.Header,
        HeaderMessage h => h.Header,
        _ => null,
    }).Last(h => h is not null)!;

    private ChatsViewModel Create()
    {
        var chats = new ChatsViewModel(
            _h.Hub, _h.Conversations, _h.Sessions, _transcripts, new Localizer(AppLocale.TraditionalChinese), _h.Time, _theme, _h.Links, _workspaces, _navigation);
        var page = Assert.IsType<ChatPageViewModel>(chats.Page);
        page.Attach(_web);
        _web.Receive(new ReadyMessage());
        _web.Receive(new InitAckMessage(AppTheme.Light, "zh-TW", 1));
        return chats;
    }

    private void OpenChat(Guid id, string text, int minutesAgo)
    {
        var at = Now.AddMinutes(-minutesAgo);
        _h.Hub.Apply(new AgentSessionOpened(id, null, "chat-" + id.ToString("N")[..4], at) { IsChat = true, WorkingDirectory = Repo });
        _h.Hub.Apply(new MessageSent(id, text, at));
    }

    private void Reply(Guid id, string text)
    {
        _h.Hub.Apply(new ChatEventReceived(new AssistantText(id, text), Now));
        _h.Hub.Apply(new ChatEventReceived(new TurnCompleted(id, "success", false, "ok", 0.1m, 0.1m), Now));
    }

    private static ChatRowViewModel Row(ChatsViewModel chats, Guid id) => Assert.Single(chats.Rows, r => r.Key == Key(id));

    [Fact]
    public void WithNothingSelected_ThePageShowsTheNewChatPrompt()
    {
        Create();

        var header = Header;
        Assert.Equal(("ChatRow-draft", true, true), (header.Conversation, header.Page?.IsNew, header.Composer?.IsEnabled));
        Assert.Equal(("例如：工作區清單加上依類型篩選", "Ctrl+Enter 送出 · 在 repo 的主目錄執行"), (header.Composer?.Placeholder, header.Composer?.Hint));
    }

    [Fact]
    public async Task SendingThePrompt_StartsAChat_AndThePageShowsIt()
    {
        var chats = Create();
        chats.NewChatCommand.Execute(null);
        Assert.Contains(new FocusMessage(ChatFocus.Composer), _web.Posted);
        _h.Conversations.NextChatIds.Enqueue(C1);
        _web.Receive(new DraftMessage("look at X"));
        Assert.Equal("look at X", chats.DraftText);

        _web.Receive(new SendMessage(null, "look at X\nmore", false, "ChatRow-draft"));
        await Task.Yield();
        OpenChat(C1, "look at X\nmore", 0);

        Assert.Equal(["look at X\nmore"], _h.Conversations.StartedChats);
        Assert.Contains(new SendResultMessage(null, true, "ChatRow-draft"), _web.Posted);
        Assert.Equal((Key(C1), "look at X", false, true), (Header.Conversation, Header.Title, Header.Page?.IsNew, Header.Page?.IsChat));
        Assert.Contains(_web.Posted.OfType<EntryMessage>(), m => m.Entry.Text == "look at X\nmore");
    }

    [Fact]
    public void ThePromptWithNoChatAtAll_StartsTheChatToo()
    {
        var chats = Create();
        Assert.Null(chats.Selected);

        _web.Receive(new SendMessage(null, "first question", false, "ChatRow-draft"));

        Assert.Equal(["first question"], _h.Conversations.StartedChats);
    }

    [Fact]
    public void AChat_IsSentToAndStoppedByItsKey_NotByAnother()
    {
        OpenChat(C1, "Fix login", 30);
        OpenChat(C2, "Review parser", 20);
        var chats = Create();
        chats.Selected = Row(chats, C1);

        Assert.Equal((Key(C1), "Fix login", (string?)null, true, true), (Header.Conversation, Header.Title, Header.WorkspaceId, Header.CanStop, Header.Page?.IsChat));

        _web.Receive(new SendMessage(null, "more", false, Key(C1)));
        _web.Receive(new SendMessage(null, "wrong", false, Key(C2)));
        _web.Receive(new StopTurnMessage(null, Key(C1)));
        _web.Receive(new StopTurnMessage(null, Key(C2)));

        Assert.Equal([(C1, "more")], _h.Conversations.SentToSessions);
        Assert.Contains(new SendResultMessage(null, false, Key(C2)), _web.Posted);
        Assert.Equal([C1], _h.Conversations.StoppedSessions);
    }

    [Fact]
    public void ALinkedChat_ShowsItsWorkspaceCard_AfterTheLastEntryWhenItLinked_AndGoesToTheWorkspace()
    {
        OpenChat(C1, "filter the workspace list by type", 10);
        var chats = Create();
        chats.Selected = Row(chats, C1);
        var before = _h.Hub.State.Transcripts[C1].Entries[^1].Id;

        _h.List(Ws(A, "量測匯出"), Ws(B, "設定視窗"), Ws(W, "Filter the workspace list by type") with
        {
            Sessions = new ListedSessions([new ListedSession(C1.ToString(), AgentActivity.Running, Now)]),
        });
        Reply(C1, "工作區已開好");

        var card = Header.Page?.Workspace;
        Assert.Equal(new OpenedWorkspaceView(W, "Filter the workspace list by type", W + " · feat · implement", false, before), card);
        Assert.Equal((W, Key(C1)), (Header.WorkspaceId, Header.Conversation));

        _web.Receive(new OpenWorkspaceMessage(W));
        Assert.Equal([W], _workspaces.Opened);
    }

    [Fact]
    public void AFailedChat_OffersRetry_WhichResumesIt()
    {
        OpenChat(C1, "why", 10);
        _h.Hub.Apply(new AgentSessionEnded(C1, false, 1, "API Error", Now));
        var chats = Create();
        chats.Selected = Row(chats, C1);

        Assert.True(Header.Page?.CanRetry);
        _web.Receive(new RetryMessage(Key(C2)));
        Assert.Empty(_h.Sessions.Restarts);
        _web.Receive(new RetryMessage(Key(C1)));

        Assert.Equal([C1], _h.Sessions.Restarts);
    }

    [Fact]
    [Trait("AC", "chats.dismiss-failure")]
    public void AFailedChat_OffersToDismissIt_WhichTakesTheOfferAway()
    {
        OpenChat(C1, "why", 10);
        _h.Hub.Apply(new AgentSessionEnded(C1, false, 1, "API Error", Now));
        var chats = Create();
        chats.Selected = Row(chats, C1);

        _web.Receive(new DismissFailureMessage(Key(C2)));
        Assert.True(Header.Page?.CanRetry);
        _web.Receive(new DismissFailureMessage(Key(C1)));

        Assert.False(Header.Page?.CanRetry);
        Assert.Equal(AgentSessionState.Stopped, _h.Hub.State.Sessions.Single(s => s.SessionId == C1).State);
        Assert.Empty(_h.Sessions.Restarts);
    }

    [Fact]
    public void AReadOnlyChat_HasNoComposer_AndNewChatOpensTheDraft()
    {
        OpenChat(C1, "explain guard", 50);
        Reply(C1, "guard 分三級");
        _h.Hub.Apply(new AgentSessionEnded(C1, true, 0, null, Now));
        _transcripts.Missing.Add(C1.ToString());
        var chats = Create();
        chats.Selected = Row(chats, C1);

        Assert.Equal((true, (ComposerView?)null, "readonly"), (Header.Page?.IsReadOnly, Header.Composer, Header.StateKey));

        _web.Receive(new NewChatMessage());

        Assert.True(chats.Selected?.IsDraft);
        Assert.Equal("ChatRow-draft", Header.Conversation);
    }

    [Fact]
    public void AWorkspaceConversation_IsNotAChat_AndIsStoppedByItsWorkspace()
    {
        _h.Open(SA, A);
        _h.Say(SA, "/sforge:forge");
        var chats = Create();
        chats.Selected = Assert.Single(chats.Rows, r => r.Key == "ChatRow-ws-" + A);

        Assert.Equal(("ChatRow-ws-" + A, A, false, (OpenedWorkspaceView?)null), (Header.Conversation, Header.WorkspaceId, Header.Page?.IsChat, Header.Page?.Workspace));

        _web.Receive(new StopTurnMessage(A, "ChatRow-ws-" + A));
        _web.Receive(new SendMessage(A, "go on", false, "ChatRow-ws-" + A));

        Assert.Equal([A], _h.Conversations.Stopped);
        Assert.Equal([(A, "go on")], _h.Conversations.Sent);
    }

    [Fact]
    public void Show_SelectsTheChat_ClearsTheSearch_AndOpensThePage()
    {
        OpenChat(C1, "Fix login", 30);
        OpenChat(C2, "Review parser", 20);
        var chats = Create();
        chats.SearchText = "parser";

        chats.Show(C1);

        Assert.Equal((string.Empty, Key(C1)), (chats.SearchText, chats.Selected?.Key));
        Assert.Equal(typeof(ChatsViewModel), _navigation.Requested[^1]);
        Assert.Equal(Key(C1), Header.Conversation);
    }
}
