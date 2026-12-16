using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>A new chat whose claude does not start: the hub still has its prompt, so its row is titled with it.</summary>
public sealed class ChatStartFailureTests
{
    private readonly ConversationFixture _f = new();

    [Fact]
    public async Task AChatWhoseClaudeDoesNotStart_HasItsPrompt_BeforeTheFailure()
    {
        _f.Launcher.StartError = new InvalidOperationException("claude not found");

        var id = await _f.Conversations.StartChatAsync("look at X\nmore");

        Assert.Null(id);
        var session = Assert.Single(_f.Hub.State.Sessions);
        Assert.True(session.IsChat);
        Assert.Equal(AgentSessionState.Failed, session.State);
        var transcript = _f.Hub.State.Transcripts[session.SessionId];
        Assert.False(transcript.TurnRunning);
        Assert.Collection(
            transcript.Entries,
            e => Assert.Equal("look at X\nmore", Assert.IsType<DeveloperMessage>(e).Text),
            e => Assert.Equal("claude not found", Assert.IsType<SessionFailedEntry>(e).StdErrTail));
    }

    [Fact]
    public async Task AWorkspaceSessionWhoseClaudeDoesNotStart_GetsNoMessage()
    {
        _f.Launcher.StartError = new InvalidOperationException("claude not found");

        Assert.False(await _f.Conversations.SendAsync(_f.W.Id, "/sforge:forge"));

        var session = Assert.Single(_f.Hub.State.Sessions);
        Assert.IsType<SessionFailedEntry>(Assert.Single(_f.Hub.State.Transcripts[session.SessionId].Entries));
    }
}
