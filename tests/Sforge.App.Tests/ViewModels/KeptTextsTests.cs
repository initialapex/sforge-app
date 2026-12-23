using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Theming;
using Sforge.App.Tests.Fakes;
using Sforge.App.ViewModels;
using static Sforge.App.Tests.Fakes.SwitchHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>A text that is being written stays in its repository of the group: the other one shows its own.</summary>
public sealed class KeptTextsTests : IDisposable
{
    private const string C = @"C:\work\c";

    private readonly SwitchHarness _h = new();

    public void Dispose() => _h.Dispose();

    private WorkspacesViewModel Workspaces() => new(
        _h.Hub, new FakeWorkspaceSource(), _h.Localizer, _h.Time, null, _h.Panel, null, null, _h.Sessions, _h.Sessions, new FakeClaudeAvailability(true));

    private ChatsViewModel Chats(FakeWebBridge web)
    {
        var chats = new ChatsViewModel(
            _h.Hub, _h.Sessions, _h.Sessions, new FakeClaudeTranscripts(), _h.Localizer, _h.Time, _h.Theme, new FakeLinkOpener(), new FakeWorkspaceOpener(), _h.Navigation);
        chats.Page!.Attach(web);
        web.Receive(new ReadyMessage());
        web.Receive(new InitAckMessage(AppTheme.Light, "zh-TW", 1));
        return chats;
    }

    private static string? Key(FakeWebBridge web) => web.Posted.Select(m => m switch
    {
        ConversationMessage c => c.Header,
        HeaderMessage h => h.Header,
        _ => null,
    }).Last(h => h is not null)!.Conversation;

    [Fact]
    public void ANewTaskBeingWritten_IsShownInItsOwnRepository()
    {
        var page = Workspaces();
        page.NewTaskText = "for a";

        _h.Switch(B);
        Assert.Equal(string.Empty, page.NewTaskText);
        page.NewTaskText = "for b";

        _h.Switch(A);
        Assert.Equal("for a", page.NewTaskText);
        _h.Switch(B);
        Assert.Equal("for b", page.NewTaskText);
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "for a")]
    public async Task ANewTaskThatStartsDuringTheSwitch_ClearsTheTextOfItsOwnRepository(bool fails, string left)
    {
        _h.SendGate = new TaskCompletionSource();
        _h.StartError = fails ? new InvalidOperationException("no claude") : null;
        var page = Workspaces();
        page.NewTaskText = "for a";
        var running = page.StartNewTaskCommand.ExecuteAsync(null);
        _h.Switch(B);
        page.NewTaskText = "for b";

        _h.SendGate.SetResult();
        await running;

        Assert.Equal("for b", page.NewTaskText);
        _h.Switch(A);
        Assert.Equal(left, page.NewTaskText);
    }

    [Fact]
    public void AnotherFolderWithoutAGroup_KeepsTheTextInTheBox_AsBefore()
    {
        var hub = new ForgeHub(null);
        hub.Apply(new RepositoryOpened(A, Now));
        var page = new WorkspacesViewModel(hub, new FakeWorkspaceSource(), _h.Localizer, _h.Time) { NewTaskText = "typed" };

        hub.Apply(new RepositoryOpened(C, Now));

        Assert.Equal("typed", page.NewTaskText);
    }

    [Fact]
    public void TheDraftsOfNewChats_StayInTheirRepository()
    {
        var web = new FakeWebBridge();
        var chats = Chats(web);
        chats.NewChatCommand.Execute(null);
        chats.DraftText = "for a";
        var ofA = Assert.Single(chats.Rows).Key;

        _h.Switch(B);
        Assert.Empty(chats.Rows);
        Assert.Equal(string.Empty, chats.DraftText);

        // The page keeps unsent text by key, so a key is never one of two repositories.
        Assert.NotEqual(ofA, Key(web));
        chats.DraftText = "typed without a row";

        _h.Switch(A);
        Assert.Equal((ofA, "for a", ofA), (Assert.Single(chats.Rows).Key, chats.DraftText, Key(web)));
        Assert.Equal(ofA, chats.Selected?.Key);
        _h.Switch(B);
        Assert.Equal("typed without a row", chats.DraftText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AChatThatStartsDuringTheSwitch_TakesThePlaceOfItsDraft(bool fails)
    {
        var gate = new TaskCompletionSource();
        _h.SendGate = gate;
        _h.StartError = fails ? new InvalidOperationException("no claude") : null;
        var web = new FakeWebBridge();
        var chats = Chats(web);
        chats.NewChatCommand.Execute(null);
        chats.DraftText = "for a";
        var running = chats.SendAsync("for a");
        _h.Switch(B);
        chats.NewChatCommand.Execute(null);
        chats.DraftText = "for b";
        var ofB = chats.Selected!.Key;

        gate.SetResult();
        await running;

        Assert.Equal((ofB, "for b"), (chats.Selected?.Key, chats.DraftText));
        _h.Switch(A);
        Assert.Equal(_h.Claudes[0].SessionId, chats.Selected?.SessionId);
        Assert.DoesNotContain(chats.Rows, r => r.IsDraft);
    }

    [Fact]
    public async Task TheWorkspaceRowsOfOneId_AreTwoConversations()
    {
        await _h.Sessions.SendAsync(A, Id, "hi");
        await _h.Sessions.SendAsync(B, Id, "hi");
        var web = new FakeWebBridge();
        var chats = Chats(web);
        chats.Selected = chats.Rows.Single(r => r.WorkspaceId == Id);
        var ofA = Key(web);

        _h.Switch(B);
        chats.Selected = chats.Rows.Single(r => r.WorkspaceId == Id);
        Assert.NotEqual(ofA, Key(web));
        web.Receive(new SendMessage(Id, "for a", false, ofA));
        web.Receive(new SendMessage(Id, "for b", false, Key(web)));

        Assert.Equal(("hi", "for b"), (_h.Claudes[0].Sent[^1], _h.Claudes[1].Sent[^1]));
        Assert.Equal(2, _h.Claudes[1].Sent.Count);
    }
}
