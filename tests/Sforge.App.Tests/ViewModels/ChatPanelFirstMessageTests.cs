using Sforge.App.Core.Bridge;
using Sforge.App.Core.Hub;
using Sforge.App.Tests.Fakes;
using static Sforge.App.Tests.Fakes.ChatHarness;

namespace Sforge.App.Tests.ViewModels;

/// <summary>A new task's first message shows only the request; the forge command and its instruction are for the agent (first-message-request-only).</summary>
public sealed class ChatPanelFirstMessageTests : IDisposable
{
    private static readonly Guid Chat = Guid.Parse("c0000000-0000-0000-0000-0000000000f2");

    private readonly ChatHarness _h = new();

    public void Dispose() => _h.Dispose();

    private void Open(string firstMessage)
    {
        _h.Hub.Apply(new AgentSessionOpened(Chat, null, "chat-c0f2", Now) { IsChat = true, IsNewTask = true, WorkingDirectory = Repo });
        _h.Say(Chat, firstMessage);
        _h.Panel.ShowSession(Chat);
    }

    [Fact]
    [Trait("AC", "workspaces.new-task-first-message")]
    public void ANewTasksFirstMessage_ShowsOnlyTheRequest()
    {
        Open(NewTaskPrompt.Compose("把 README 的標題改成中文\n第二行"));

        var me = Assert.Single(_h.Entries);
        Assert.Equal((EntryKind.Me, "把 README 的標題改成中文\n第二行"), (me.Kind, me.Text));
    }

    [Fact]
    [Trait("AC", "workspaces.new-task-first-message")]
    public void AnyOtherMessage_ShowsAsSent()
    {
        Open("/sforge:forge look at X");

        Assert.Equal("/sforge:forge look at X", Assert.Single(_h.Entries).Text);
    }
}
