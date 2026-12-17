using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// Several unsent new-chat drafts on the 對話 page: Ctrl+N with a draft that holds text keeps it as its own row and
/// starts an empty one (fix new-chat-draft).
/// </summary>
public sealed class ChatsDraftsTests : IDisposable
{
    private static readonly Guid C1 = Guid.Parse("c1000000-0000-0000-0000-000000000001");
    private static readonly Guid C2 = Guid.Parse("c2000000-0000-0000-0000-000000000002");

    private readonly ChatHarness _h = new();
    private readonly ThemeService _theme = new(new FakeWindowsThemeSource(appsUseLightTheme: true), new NullThemeApplier());
    private readonly FakeClaudeTranscripts _transcripts = new();
    private readonly FakeWorkspaceOpener _workspaces = new();
    private readonly FakeNavigationService _navigation = new();
    private readonly FakeWebBridge _web = new();

    public ChatsDraftsTests() => _theme.Start();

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

    // 新對話, then the page tells the app what the prompt of the shown draft holds.
    private string NewDraft(ChatsViewModel chats, string text)
    {
        chats.NewChatCommand.Execute(null);
        var key = Header.Conversation!;
        _web.Receive(new DraftMessage(text, key));
        return key;
    }

    private static ChatRowViewModel Draft(ChatsViewModel chats, string key) => Assert.Single(chats.Rows, r => r.Key == key);

    [Fact]
    [Trait("AC", "chats.draft-new-empty")]
    public void NewChat_WithADraftThatHoldsText_SelectsANewEmptyDraftOnTop_AndKeepsTheOldOne()
    {
        OpenChat(C1, "Fix login", 30);
        var chats = Create();
        var first = NewDraft(chats, "fix login\nmore");

        chats.NewChatCommand.Execute(null);

        var selected = Assert.IsType<ChatRowViewModel>(chats.Selected);
        Assert.True(selected.IsDraft);
        Assert.Same(selected, chats.Rows[0]);
        Assert.NotEqual(first, selected.Key);
        Assert.Equal("新對話", selected.Title);
        Assert.Equal(string.Empty, chats.DraftText);
        Assert.Equal((selected.Key, true), (Header.Conversation, Header.Page?.IsNew));

        var old = Draft(chats, first);
        Assert.Equal(("fix login", "尚未送出", true), (old.Title, old.StateText, old.IsDraft));
        Assert.Same(old, chats.Rows[1]);
        Assert.Equal(Key(C1), chats.Rows[2].Key);
    }

    [Fact]
    [Trait("AC", "chats.draft-new-empty")]
    public void NewChat_AgainOnTheEmptyNewDraft_AddsNoRow()
    {
        OpenChat(C1, "Fix login", 30);
        var chats = Create();
        NewDraft(chats, "fix login");
        chats.NewChatCommand.Execute(null);
        var rows = chats.Rows.Count;
        var key = chats.Selected!.Key;

        chats.NewChatCommand.Execute(null);

        Assert.Equal(rows, chats.Rows.Count);
        Assert.Equal(key, chats.Selected!.Key);
        Assert.Equal(2, chats.Rows.Count(r => r.IsDraft));
    }

    [Fact]
    [Trait("AC", "chats.draft-new-empty")]
    public void TheFirstDraft_KeepsItsKey_AndLaterDraftsGetKeysOfTheirOwn()
    {
        var chats = Create();
        var first = NewDraft(chats, "a");
        var second = NewDraft(chats, "b");
        chats.NewChatCommand.Execute(null);
        var third = chats.Selected!.Key;

        Assert.Equal("ChatRow-draft", first);
        Assert.Equal(3, new[] { first, second, third }.Distinct().Count());
        Assert.All([second, third], k => Assert.StartsWith("ChatRow-draft", k, StringComparison.Ordinal));
    }

    [Fact]
    [Trait("AC", "chats.draft-switch")]
    public void SwitchingBetweenDrafts_KeepsEachOnesText()
    {
        var chats = Create();
        var a = NewDraft(chats, "a");
        var b = NewDraft(chats, "b");

        chats.Selected = Draft(chats, a);
        Assert.Equal("a", chats.DraftText);
        Assert.Equal((a, true), (Header.Conversation, Header.Page?.IsNew));

        chats.Selected = Draft(chats, b);
        Assert.Equal("b", chats.DraftText);
        Assert.Equal(("a", "b"), (Draft(chats, a).Title, Draft(chats, b).Title));
    }

    [Fact]
    [Trait("AC", "chats.draft-switch")]
    public void ADraftMessage_ChangesOnlyTheDraftItNames()
    {
        var chats = Create();
        var a = NewDraft(chats, "a");
        var b = NewDraft(chats, "b");

        _web.Receive(new DraftMessage("b2", b));
        _web.Receive(new DraftMessage("stale", a));

        Assert.Equal(("a", "b2"), (Draft(chats, a).Title, Draft(chats, b).Title));
        Assert.Equal("b2", chats.DraftText);
    }

    [Fact]
    [Trait("AC", "chats.draft-switch")]
    public void LeavingADraftWhoseTextWasCleared_RemovesOnlyThatDraft()
    {
        OpenChat(C1, "Fix login", 30);
        var chats = Create();
        var a = NewDraft(chats, "a");
        var b = NewDraft(chats, "b");
        _web.Receive(new DraftMessage(string.Empty, b));

        chats.Selected = Assert.Single(chats.Rows, r => r.Key == Key(C1));

        Assert.DoesNotContain(chats.Rows, r => r.Key == b);
        Assert.Equal("a", Draft(chats, a).Title);
    }

    [Fact]
    [Trait("AC", "chats.draft-order")]
    public void Drafts_AreOnTop_NewestFirst_AboveTheChats()
    {
        OpenChat(C1, "Fix login", 0);
        var chats = Create();
        var a = NewDraft(chats, "a");
        var b = NewDraft(chats, "b");
        var c = NewDraft(chats, "c");
        OpenChat(C2, "Later chat", 0);

        Assert.Equal([c, b, a], chats.Rows.Take(3).Select(r => r.Key));
        Assert.All(chats.Rows.Skip(3), r => Assert.False(r.IsDraft));
        Assert.Equal(5, chats.Rows.Count);
    }

    [Fact]
    [Trait("AC", "chats.draft-delete")]
    public async Task DeletingADraftWithText_AsksInTheRow_AndRemovesOnlyThatDraft()
    {
        OpenChat(C1, "Fix login", 30);
        var chats = Create();
        var a = NewDraft(chats, "first line\nsecond");
        var b = NewDraft(chats, "other");
        var row = Draft(chats, a);
        Assert.True(row.CanDelete);

        chats.DeleteCommand.Execute(row);

        Assert.True(row.IsConfirmingDelete);
        Assert.Equal(("刪除「first line」？", "未送出的文字會被丟掉，不能復原。"), (row.DeleteQuestion, row.DeleteNote));

        await chats.ConfirmDeleteCommand.ExecuteAsync(row);

        Assert.DoesNotContain(chats.Rows, r => r.Key == a);
        Assert.Equal("other", Draft(chats, b).Title);
        Assert.Contains(chats.Rows, r => r.Key == Key(C1));
        Assert.Empty(_h.Conversations.StartedChats);
    }

    [Fact]
    [Trait("AC", "chats.draft-delete")]
    public void CancellingTheDraftsQuestion_BringsTheRowBack()
    {
        var chats = Create();
        var a = NewDraft(chats, "keep me");
        NewDraft(chats, "other");
        var row = Draft(chats, a);

        chats.DeleteCommand.Execute(row);
        chats.CancelDeleteCommand.Execute(row);

        Assert.False(row.IsConfirmingDelete);
        Assert.Equal("keep me", Draft(chats, a).Title);
    }

    [Fact]
    [Trait("AC", "chats.draft-delete")]
    public void AnEmptyDraft_HasNoDelete()
    {
        var chats = Create();
        chats.NewChatCommand.Execute(null);

        Assert.False(chats.Selected!.CanDelete);
    }

    [Fact]
    [Trait("AC", "chats.draft-send")]
    public async Task SendingFromOneDraft_StartsItsChat_AndKeepsTheOtherDraft()
    {
        var chats = Create();
        var first = NewDraft(chats, "first q");
        var second = NewDraft(chats, "second q");
        _h.Conversations.NextChatIds.Enqueue(C1);

        _web.Receive(new SendMessage(null, "second q", false, second));
        await Task.Yield();
        OpenChat(C1, "second q", 0);

        Assert.Equal(["second q"], _h.Conversations.StartedChats);
        Assert.Contains(new SendResultMessage(null, true, second), _web.Posted);
        Assert.DoesNotContain(chats.Rows, r => r.Key == second);
        Assert.Equal("first q", Draft(chats, first).Title);
        Assert.Equal(Key(C1), chats.Selected?.Key);
    }
}
