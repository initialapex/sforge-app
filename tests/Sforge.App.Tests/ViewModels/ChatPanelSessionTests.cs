using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.ChatHarness;
using Sforge.App.ViewModels;

namespace Sforge.App.Tests.ViewModels;

/// <summary>The panel showing a new task's chat before it has a workspace, and after it links (after-send).</summary>
public sealed class ChatPanelSessionTests : IDisposable
{
    private static readonly Guid Chat = Guid.Parse("c0000000-0000-0000-0000-000000000001");

    private readonly ChatHarness _h = new();

    public void Dispose() => _h.Dispose();

    private string Key => "session-" + Chat.ToString("D");

    private void OpenNewTask(string request)
    {
        _h.Hub.Apply(new AgentSessionOpened(Chat, null, "chat-c000", Now) { IsChat = true, IsNewTask = true, WorkingDirectory = Repo });
        _h.Say(Chat, NewTaskPrompt.Compose(request));
    }

    [Fact]
    public void ShowSession_StandsBesideTheList_ShowsTheChat_AndTakesNoFocus()
    {
        OpenNewTask("把 README 的標題改成中文\n第二行");

        _h.Panel.ShowSession(Chat);

        Assert.Equal((RightSideKind.Chat, Chat), (_h.Right.Kind, _h.Right.Address?.SessionId));
        Assert.Null(_h.Panel.WorkspaceId);
        Assert.Equal(("把 README 的標題改成中文", Key, "執行中", true), (_h.Header.Title, _h.Header.Conversation, _h.Header.StateText, _h.Header.CanStop));
        Assert.True(_h.Header.Composer!.IsEnabled);
        Assert.Equal(EntryKind.Me, Assert.Single(_h.Entries).Kind);
        Assert.Empty(_h.Page.Posted.OfType<FocusMessage>());
    }

    [Fact]
    public void TheComposer_SendsAndStopsThroughTheSession()
    {
        OpenNewTask("改標題");
        _h.Panel.ShowSession(Chat);

        _h.Page.Receive(new SendMessage(null, "README.md", Conversation: Key));
        _h.Page.Receive(new StopTurnMessage(null, Key));

        Assert.Equal([(Chat, "README.md")], _h.Conversations.SentToSessions);
        Assert.Equal([Chat], _h.Conversations.StoppedSessions);
        Assert.Equal(new SendResultMessage(null, true, Key), _h.Page.Posted.OfType<SendResultMessage>().Single());
    }

    [Fact]
    public void WhenTheChatLinks_ThePanelShowsItAsItsWorkspacesConversation()
    {
        OpenNewTask("改標題");
        _h.Panel.ShowSession(Chat);

        _h.Chat(new WorktreeEntered(Chat, Repo + @"\.claude\worktrees\" + A));

        Assert.Equal(A, _h.Panel.WorkspaceId);
        Assert.Equal((A, "量測匯出", null), (_h.Header.WorkspaceId, _h.Header.Title, _h.Header.Conversation));
        Assert.Equal(EntryKind.Me, Assert.Single(_h.Entries).Kind);
    }

    [Fact]
    public void ShowingAWorkspaceAfterwards_LeavesTheChat()
    {
        OpenNewTask("改標題");
        _h.Panel.ShowSession(Chat);

        _h.Panel.Show(B);

        Assert.Equal((B, null), (_h.Header.WorkspaceId, _h.Header.Conversation));
        _h.Page.Receive(new SendMessage(null, "late", Conversation: Key));
        Assert.Empty(_h.Conversations.SentToSessions);
    }
}
