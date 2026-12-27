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
    public async Task AFailedChat_OpensBesideTheList_Selected()
    {
        await _h.OpenGroupAsync();
        _h.Put(A);
        _h.Put(B);
        _h.Put(C);
        var chat = _h.Chat(A, "工作區清單加上篩選\n細節");
        _h.Fail(chat);

        await _h.Window.OpenTargetAsync(new ChatTarget(A, chat), string.Empty);

        Assert.Same(_h.Workspaces, _h.Shell.CurrentViewModel);
        Assert.True(_h.Workspaces.ShowsChat);
        Assert.Equal([chat], _h.Panel.ShownSessions);
        var row = Assert.Single(_h.Workspaces.Groups.SelectMany(g => g.Items).OfType<WaitingChatRowViewModel>(), r => r.Shows == RightSideKind.Chat);
        Assert.Equal((chat, "工作區清單加上篩選"), (row.SessionId, row.Title));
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

    // The content page may show another workspace, or none.
    [Fact]
    public async Task TheFolderButtonOfTheChat_OpensTheFolderOfItsWorkspace()
    {
        await _h.OpenGroupAsync();
        _h.Put(A, new Shop("w1"), new Shop("w2"));
        _h.Put(B);
        _h.Put(C);
        await _h.Window.OpenTargetAsync(new WorkspaceTarget(A, "w1"), string.Empty);
        await _h.Window.OpenTargetAsync(new WorkspaceChatTarget(A, "w2"), string.Empty);

        _h.Workspaces.OpenChatFolderCommand.Execute(null);

        Assert.Equal(_h.Hub.State.Workspaces.Single(w => w.Id == "w2").Path, Assert.Single(_h.Folders.Opened));
        var chat = _h.Chat(A, "a question");
        await _h.Window.OpenTargetAsync(new ChatTarget(A, chat), string.Empty);
        Assert.False(_h.Workspaces.OpenChatFolderCommand.CanExecute(null));
    }
}
