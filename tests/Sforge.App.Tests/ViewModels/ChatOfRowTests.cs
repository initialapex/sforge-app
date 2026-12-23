using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.OneListHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>Where the conversation of a waiting row shows: a chat without a workspace on the 對話 page, any other in the panel (linked-chat).</summary>
public sealed class ChatOfRowTests : IDisposable
{
    private readonly OneListHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task AFailedChat_OpensOnTheChatsPage_Selected()
    {
        await _h.OpenGroupAsync();
        _h.Put(A);
        _h.Put(B);
        _h.Put(C);
        var chat = _h.Chat(A, "工作區清單加上篩選\n細節");
        _h.Fail(chat);

        var row = Assert.Single(_h.Overview.Workspaces);
        Assert.Equal("工作區清單加上篩選", row.Title);
        row.OpenCommand.Execute(null);

        Assert.Same(_h.Chats, _h.Shell.CurrentViewModel);
        Assert.Equal(chat, _h.Chats.Selected?.SessionId);
        Assert.Empty(_h.Panel.Shown);
    }

    [Fact]
    public async Task AChatThatOpenedAWorkspace_IsTheWorkspacesRow_AndShowsInThePanel()
    {
        await _h.OpenSingleAsync();
        _h.Put(A, new Shop("w1"));
        var chat = Guid.NewGuid();
        _h.Hub.Apply(new AgentSessionOpened(chat, "w1", "chat", Now) { IsChat = true });
        _h.Hub.Apply(new MessageSent(chat, "工作區清單加上篩選", Now));
        _h.AskPermission(chat, "git status");

        var row = Assert.Single(_h.Workspaces.Groups.Single(g => g.Key == "waiting").Rows);
        Assert.Equal(("w1", "Title w1"), (row.Id, row.Title));
        _h.Detail.Open("w1");
        Assert.IsType<PermissionItemViewModel>(Assert.Single(_h.Detail.AgentCards));

        _h.Workspaces.ChatCommand.Execute(row);

        Assert.Equal([("w1", ChatFocus.None)], _h.Panel.Shown);
        Assert.Empty(_h.Panel.ShownSessions);
    }
}
