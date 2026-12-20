using System.Collections.Specialized;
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
/// The selection of the 對話 page as a list box holds it (chat-page-layout, chats.page): it stays on its conversation
/// while the rows change, a sent draft hands it to its new chat, and the page in the middle follows without a reload.
/// </summary>
public sealed class ChatsSelectionTests : IDisposable
{
    private static readonly Guid C1 = Guid.Parse("c1000000-0000-0000-0000-000000000001");
    private static readonly Guid C2 = Guid.Parse("c2000000-0000-0000-0000-000000000002");
    private static readonly Guid C3 = Guid.Parse("c3000000-0000-0000-0000-000000000003");

    private readonly ChatHarness _h = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly FakeWebBridge _web = new();

    public ChatsSelectionTests() => _theme.Start();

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

    private int ConversationsSent => _web.Posted.OfType<ConversationMessage>().Count();

    // The page with its web page connected, and its list bound like the view's list box.
    private ChatsViewModel Create()
    {
        var chats = new ChatsViewModel(
            _h.Hub, _h.Conversations, _h.Sessions, new FakeClaudeTranscripts(), new Localizer(AppLocale.TraditionalChinese), _h.Time, _theme,
            _h.Links, new FakeWorkspaceOpener(), new FakeNavigationService());
        ListBoxStandIn.Bind(chats);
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASentDraft_SelectsItsNewChat_AndTheReplyStreamsInTheMiddle(bool listedBeforeTheStartReturns)
    {
        OpenChat(C2, "an older chat", 30);
        var chats = Create();
        chats.NewChatCommand.Execute(null);
        _h.Conversations.NextChatIds.Enqueue(C1);
        if (listedBeforeTheStartReturns)
        {
            // The app's conversations put the session in the hub before StartChatAsync returns.
            OpenChat(C1, "Reply with exactly the word: pong", 0);
        }

        _web.Receive(new SendMessage(null, "Reply with exactly the word: pong", false, "ChatRow-draft"));
        await Task.Yield();
        if (!listedBeforeTheStartReturns)
        {
            OpenChat(C1, "Reply with exactly the word: pong", 0);
        }

        Assert.Equal(Key(C1), chats.Selected?.Key);
        Assert.Equal(Key(C1), Header.Conversation);
        var shown = ConversationsSent;

        Reply(C1, "pong");

        Assert.Same(Row(chats, C1), chats.Selected);
        Assert.Equal(("pong", "idle"), (chats.Selected?.LastReply, chats.Selected?.StateKey));
        Assert.Equal((Key(C1), "idle"), (Header.Conversation, Header.StateKey));
        Assert.Equal(shown, ConversationsSent);
        Assert.Contains(_web.Posted.OfType<EntryMessage>(), m => m.Entry.Text == "pong");
    }

    [Fact]
    public void ShowWorkspace_SelectsTheWorkspaceRow_AndClearsTheSearch()
    {
        OpenChat(C1, "Fix login", 30);
        _h.Hub.Apply(new AgentSessionOpened(SA, A, A + "-lead", Now.AddMinutes(-15)));
        _h.Hub.Apply(new MessageSent(SA, "/sforge:forge", Now.AddMinutes(-15)));
        var chats = Create();
        _h.List([Ws(A, "量測匯出")]);
        chats.SearchText = "login";

        Assert.True(chats.ShowWorkspace(A));

        Assert.Equal(string.Empty, chats.SearchText);
        Assert.Equal("ChatRow-ws-" + A, chats.Selected?.Key);
        Assert.False(chats.ShowWorkspace(B));
        Assert.Equal("ChatRow-ws-" + A, chats.Selected?.Key);
    }

    [Fact]
    public void TheShell_TellsThePage_WhetherItIsShown()
    {
        var chats = Create();
        var shell = new MainViewModel(new FakeNavigationService(), new Localizer(AppLocale.TraditionalChinese), _h.Panel, _h.Hub, chats);

        shell.CurrentViewModel = chats;
        Assert.True(chats.IsShown);

        shell.CurrentViewModel = new object();
        Assert.False(chats.IsShown);
    }

    [Fact]
    public void TheSelectedChat_StaysSelected_AsTheSameRow_WhileItsStateChanges_AndItMovesToTheTop()
    {
        OpenChat(C1, "Fix login", 30);
        OpenChat(C2, "Review parser", 20);
        var chats = Create();
        var row = Row(chats, C1);
        chats.Selected = row;
        var shown = ConversationsSent;

        _h.Hub.Apply(new MessageSent(C1, "go on", Now));
        Assert.Equal("working", chats.Selected?.StateKey);
        Reply(C1, "done");

        Assert.Same(row, chats.Selected);
        Assert.Same(row, chats.Rows[0]);
        Assert.Equal(("done", "idle"), (row.LastReply, row.StateKey));
        Assert.Equal(shown, ConversationsSent);
    }

    [Fact]
    public void TheDraft_StaysSelected_WhileOtherChatsChange()
    {
        OpenChat(C1, "Fix login", 30);
        var chats = Create();
        chats.NewChatCommand.Execute(null);
        var draft = chats.Selected;

        Reply(C1, "done");
        OpenChat(C3, "started elsewhere", 0);

        Assert.True(draft?.IsDraft);
        Assert.Same(draft, chats.Selected);
        Assert.Same(draft, chats.Rows[0]);
        Assert.Equal("ChatRow-draft", Header.Conversation);
    }

    [Fact]
    public void AnErasedDraft_IsRemoved_WhenAnotherRowIsSelected_AfterThePageWasLeftAndShownAgain_InTheSameView()
    {
        OpenChat(C1, "Fix login", 30);
        var chats = Create();
        var navigation = new ShellNavigation(chats);
        var shell = new MainViewModel(navigation, new Localizer(AppLocale.TraditionalChinese), _h.Panel, _h.Hub, chats);
        navigation.Shell = shell;
        shell.NewChatCommand.Execute(null);
        _web.Receive(new DraftMessage("half a thought"));
        _web.Receive(new DraftMessage(string.Empty));

        // The window keeps the 對話 page (Chats) and shows another page beside it hidden (OtherPage).
        shell.SelectedNavigationItem = shell.NavigationItems[1];
        Assert.Equal(nameof(WorkspacesViewModel), shell.OtherPage);
        Assert.Same(chats, shell.Chats);
        Reply(C1, "done");
        shell.SelectedNavigationItem = shell.NavigationItems.Single(i => i.AutomationId == "NavChat");
        Assert.Null(shell.OtherPage);
        Assert.True(chats.Selected?.IsDraft);
        chats.Selected = Row(chats, C1);

        Assert.DoesNotContain(chats.Rows, r => r.IsDraft);
        Assert.Equal(Key(C1), Header.Conversation);
    }

    // What a WPF list box does with its two-way SelectedItem: a selected row that leaves the list clears the selection.
    private static class ListBoxStandIn
    {
        public static void Bind(ChatsViewModel chats) =>
            chats.Rows.CollectionChanged += (_, e) =>
            {
                var removed = e.Action == NotifyCollectionChangedAction.Reset || e.OldItems?.Contains(chats.Selected) == true;
                if (e.Action != NotifyCollectionChangedAction.Move && removed && chats.Selected is not null)
                {
                    chats.Selected = null;
                }
            };
    }

    // The app's navigation: the shell shows the page of the rail item.
    private sealed class ShellNavigation(ChatsViewModel chats) : Sforge.App.Services.INavigationService
    {
        public MainViewModel? Shell { get; set; }

        public void NavigateTo<TViewModel>()
            where TViewModel : class
        {
            if (Shell is not null)
            {
                Shell.CurrentViewModel = typeof(TViewModel) == typeof(ChatsViewModel) ? chats : typeof(TViewModel).Name;
            }
        }
    }
}
