using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>A new task started from the workspaces page is a chat that asks forge for a new task (force-task, pending-model).</summary>
public sealed class NewTaskTests
{
    private const string Request = "把 README 的標題改成中文";

    private readonly ConversationFixture _f = new();

    private AgentSessionInfo SessionOf(Guid id) => Assert.Single(_f.Hub.State.Sessions, s => s.SessionId == id);

    [Fact]
    [Trait("AC", "workspaces.new-task-send")]
    public async Task StartNewTask_StartsOneClaude_InTheRepositoryRoot_AsANewTaskChat()
    {
        var id = await _f.Conversations.StartNewTaskAsync(Request);

        Assert.NotNull(id);
        var claude = Assert.Single(_f.Launcher.Created);
        Assert.Equal((id.Value, Repo, false), (claude.Spec.SessionId, claude.Spec.WorkingDirectory, claude.Spec.Resume));
        Assert.True(claude.Started);
        var session = SessionOf(id.Value);
        Assert.Equal(((string?)null, true, true), (session.WorkspaceId, session.IsChat, session.IsNewTask));
    }

    [Fact]
    [Trait("AC", "workspaces.new-task-send")]
    public async Task StartNewTask_FirstMessage_AsksForgeForTheRequest()
    {
        await _f.Conversations.StartNewTaskAsync(Request);

        var sent = Assert.Single(Assert.Single(_f.Launcher.Created).Sent);
        Assert.StartsWith("/sforge:forge", sent, StringComparison.Ordinal);
        Assert.Contains(Request, sent, StringComparison.Ordinal);
        Assert.Equal(Request, NewTaskPrompt.RequestOf(sent));
    }

    [Fact]
    [Trait("AC", "workspaces.new-task-send")]
    public void Compose_PutsTheRequestLast_AndRequestOfGivesItBack()
    {
        var message = NewTaskPrompt.Compose("first line\nsecond line");

        Assert.StartsWith("/sforge:forge", message, StringComparison.Ordinal);
        Assert.EndsWith("first line\nsecond line", message, StringComparison.Ordinal);
        Assert.Equal("first line\nsecond line", NewTaskPrompt.RequestOf(message));
    }

    [Fact]
    [Trait("AC", "workspaces.new-task-send")]
    public void RequestOf_APlainText_IsTheTextItself()
    {
        Assert.Equal("look at X\nmore", NewTaskPrompt.RequestOf("look at X\nmore"));
    }

    [Fact]
    [Trait("AC", "workspaces.pending-remove")]
    public void RemovingThePendingRow_HidesItFromPending_AndKeepsTheChat()
    {
        var id = Guid.Parse("9e170000-0000-4000-8000-000000000001");
        _f.Hub.Apply(new AgentSessionOpened(id, null, "chat-20261218-120000", Now) { IsChat = true, IsNewTask = true, WorkingDirectory = Repo });
        _f.Hub.Apply(new MessageSent(id, Request, Now));

        _f.Hub.Apply(new PendingTaskRemoved(id, Now));

        var session = SessionOf(id);
        Assert.Equal((true, true, false), (session.HiddenFromPending, session.IsChat, session.HiddenFromChats));
        Assert.True(_f.Hub.State.Transcripts.ContainsKey(id));
    }
}
