using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Services;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>
/// An inbox item of a chat without a workspace links to the chat on the 對話 page, under the chat's title; a workspace's
/// item keeps its link to the panel (linked-chat).
/// </summary>
public sealed class InboxChatLinkTests
{
    private static readonly Guid Chat = Guid.Parse("c1000000-0000-0000-0000-000000000001");

    private readonly InboxHub _hub = new();
    private readonly FakeChatPanel _panel = new();
    private readonly FakeChatsPage _chats = new();

    private InboxViewModel Create() => new(
        _hub.Hub, new FakeAgentSessions(), new FakeWorkspaceCloser(), new FakeClipboard(), new FakeNotifications(), new FakeFolderOpener(),
        new Localizer(AppLocale.TraditionalChinese), TimeProvider.System, _panel, chats: _chats);

    private void OpenChat(string? workspaceId = null)
    {
        _hub.Hub.Apply(new AgentSessionOpened(Chat, workspaceId, "chat-c100", InboxHub.Now.AddMinutes(-3)) { IsChat = true });
        _hub.Hub.Apply(new MessageSent(Chat, "工作區清單加上篩選\n細節", InboxHub.Now.AddMinutes(-3)));
    }

    [Fact]
    public void APermissionOfAChat_LinksToTheChatOnTheChatsPage()
    {
        _hub.OpenRepository();
        _hub.List(InboxHub.W1);
        _hub.Read(InboxHub.W1);
        OpenChat();
        _hub.Hub.Apply(new PermissionRequested(InboxHub.Ask(Chat, "c1", "git status", PermissionRisk.Normal), InboxHub.Now.AddMinutes(-1)));
        var page = Create();

        var item = Assert.Single(page.Sections.SelectMany(s => s.Items).OfType<PermissionItemViewModel>());
        Assert.Equal("工作區清單加上篩選", item.WorkspaceTitle);
        Assert.Equal(Chat.ToString("D"), item.ChatLinkId);

        item.OpenChatCommand.Execute(null);

        Assert.Equal([Chat], _chats.Shown);
        Assert.Empty(_panel.Shown);
    }

    [Fact]
    public void AFailedChat_LinksToTheChatToo()
    {
        _hub.OpenRepository();
        _hub.List(InboxHub.W1);
        _hub.Read(InboxHub.W1);
        OpenChat();
        _hub.Hub.Apply(new AgentSessionEnded(Chat, false, 1, "claude not found", InboxHub.Now.AddMinutes(-2)));
        var page = Create();

        var item = Assert.Single(page.Sections.SelectMany(s => s.Items).OfType<FailedItemViewModel>());
        Assert.Equal("工作區清單加上篩選", item.WorkspaceTitle);

        item.ShowLogCommand.Execute(null);

        Assert.Equal([Chat], _chats.Shown);
    }

    [Fact]
    public void AChatThatOpenedAWorkspace_KeepsTheWorkspaceLinkToThePanel()
    {
        _hub.OpenRepository();
        _hub.List(InboxHub.W1);
        _hub.Read(InboxHub.W1);
        OpenChat(InboxHub.W1.Id);
        _hub.Hub.Apply(new PermissionRequested(InboxHub.Ask(Chat, "c1", "git status", PermissionRisk.Normal), InboxHub.Now.AddMinutes(-1)));
        var page = Create();

        var item = Assert.Single(page.Sections.SelectMany(s => s.Items).OfType<PermissionItemViewModel>());
        Assert.Equal(InboxHub.W1.Title, item.WorkspaceTitle);
        Assert.Equal(InboxHub.W1.Id, item.ChatLinkId);

        item.OpenChatCommand.Execute(null);

        Assert.Equal([(InboxHub.W1.Id, ChatFocus.None)], _panel.Shown);
        Assert.Empty(_chats.Shown);
    }

    [Fact]
    public void OnTheChatsPage_AWorkspaceLink_SelectsItsRowThere_NotTheHiddenPanel()
    {
        _hub.OpenRepository();
        _hub.List(InboxHub.W1);
        _hub.Read(InboxHub.W1);
        OpenChat(InboxHub.W1.Id);
        _hub.Hub.Apply(new PermissionRequested(InboxHub.Ask(Chat, "c1", "git status", PermissionRisk.Normal), InboxHub.Now.AddMinutes(-1)));
        var page = Create();
        var item = Assert.Single(page.Sections.SelectMany(s => s.Items).OfType<PermissionItemViewModel>());

        _chats.IsShown = true;
        item.OpenChatCommand.Execute(null);

        Assert.Equal([InboxHub.W1.Id], _chats.ShownWorkspaces);
        Assert.Empty(_panel.Shown);

        // A workspace the page has no row for falls back to the panel.
        _chats.HasRows = false;
        item.OpenChatCommand.Execute(null);

        Assert.Equal([(InboxHub.W1.Id, ChatFocus.None)], _panel.Shown);
    }

    private sealed class FakeChatsPage : IChatsPage
    {
        public List<Guid> Shown { get; } = [];

        public List<string> ShownWorkspaces { get; } = [];

        public bool IsShown { get; set; }

        public bool HasRows { get; set; } = true;

        public void Show(Guid sessionId) => Shown.Add(sessionId);

        public bool ShowWorkspace(string workspaceId)
        {
            if (HasRows)
            {
                ShownWorkspaces.Add(workspaceId);
            }

            return HasRows;
        }
    }
}
