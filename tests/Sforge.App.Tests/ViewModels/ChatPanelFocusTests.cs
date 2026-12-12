using Sforge.App.Core.Bridge;
using Sforge.App.Core.Localization;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>Whose conversation the panel shows (panel-scope, entry-points, panel-gone).</summary>
public sealed class ChatPanelFocusTests : IDisposable
{
    private readonly ChatHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    [Trait("AC", "chat.focus")]
    public void NothingPicked_SaysToOpenAWorkspace()
    {
        Assert.Null(_h.Panel.WorkspaceId);
        Assert.Null(_h.Header.WorkspaceId);
        Assert.Equal("打開一個工作區就會在這裡看到它的 agent 對話", _h.Header.Notice);
        Assert.Null(_h.Header.Composer);
        Assert.Empty(_h.Entries);
    }

    [Fact]
    [Trait("AC", "chat.focus")]
    public void Follow_ShowsTheWorkspace_AndLeavesACollapsedPanelCollapsed()
    {
        _h.Panel.ToggleCommand.Execute(null);

        _h.Panel.Follow(A);

        Assert.Equal(A, _h.Panel.WorkspaceId);
        Assert.Equal((A, "量測匯出"), (_h.Header.WorkspaceId, _h.Header.Title));
        Assert.False(_h.Panel.IsExpanded);
    }

    [Fact]
    [Trait("AC", "chat.focus")]
    public void Show_Expands_AndSwitchesTheConversation()
    {
        _h.Open(SA, A);
        _h.Say(SA, "to a");
        _h.Open(SB, B);
        _h.Say(SB, "to b");
        _h.Panel.Follow(A);
        Assert.Equal("to a", Assert.Single(_h.Entries).Text);
        _h.Panel.ToggleCommand.Execute(null);

        _h.Panel.Show(B);

        Assert.True(_h.Panel.IsExpanded);
        Assert.Equal("設定視窗", _h.Header.Title);
        Assert.Equal("to b", Assert.Single(_h.Entries).Text);
    }

    [Theory]
    [InlineData(ChatFocus.Permission)]
    [InlineData(ChatFocus.End)]
    [Trait("AC", "chat.focus")]
    public void ShowWithAFocus_TellsThePage_AfterTheConversation(ChatFocus focus)
    {
        _h.Panel.Show(A, focus);

        Assert.Equal(new FocusMessage(focus), _h.Page.Posted[^1]);
        Assert.Contains(_h.Page.Posted, m => m is ConversationMessage { Header.WorkspaceId: A });
    }

    [Fact]
    [Trait("AC", "chat.focus")]
    public void OpeningADetailPage_Follows_AndTheRowsButton_Shows()
    {
        var chat = new FakeChatPanel();
        var localizer = new Localizer(AppLocale.TraditionalChinese);
        var detail = new WorkspaceDetailViewModel(
            _h.Hub, new FakeWorkspaceDetailSource(), new FakeNavigationService(), new RecordingFolderOpener(), new FakeTerminalLauncher(), localizer, _h.Time, chat);
        var list = new WorkspacesViewModel(_h.Hub, new FakeWorkspaceSource(), localizer, _h.Time, null, chat);

        detail.Open(A);
        Assert.Equal([A], chat.Followed);
        Assert.Empty(chat.Shown);

        Assert.Equal("對話", list.ChatLabel);
        list.ChatCommand.Execute(list.Groups.SelectMany(g => g.Rows).Single(r => r.Id == B));
        Assert.Equal([(B, ChatFocus.None)], chat.Shown);
    }

    [Fact]
    [Trait("AC", "chat.focus")]
    public void InboxItem_ShowsItsWorkspace()
    {
        var hub = new InboxHub().Sections();
        var chat = new FakeChatPanel();
        var page = new InboxViewModel(
            hub.Hub, _h.Sessions, new FakeWorkspaceCloser(), new FakeClipboard(), new FakeNotifications(), new FakeFolderOpener(),
            new Localizer(AppLocale.TraditionalChinese), _h.Time, chat);

        page.Sections.SelectMany(s => s.Items).OfType<VerifyItemViewModel>().Single().OpenChatCommand.Execute(null);

        Assert.Equal([(InboxHub.W5.Id, ChatFocus.None)], chat.Shown);
    }

    [Fact]
    [Trait("AC", "chat.focus")]
    public void WorkspaceThatLeftTheList_KeepsItsConversation_UntilAnotherIsPicked()
    {
        _h.Open(SB, B);
        _h.Say(SB, "to b");
        _h.Panel.Show(B);

        _h.List(Ws(A, "量測匯出"));

        Assert.Equal("設定視窗", _h.Header.Title);
        Assert.Equal("這個工作區已經結束（不在 sforge list 裡）", _h.Header.Notice);
        Assert.False(_h.Header.Composer!.IsEnabled);
        Assert.Equal("to b", Assert.Single(_h.Entries).Text);
        _h.Page.Receive(new SendMessage(B, "late"));
        Assert.Empty(_h.Conversations.Sent);

        _h.Panel.Show(A);
        Assert.Equal("量測匯出", _h.Header.Title);
        Assert.True(_h.Header.Composer!.IsEnabled);
    }
}
