using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>What a stop of the app's agent says, and when it is not how things are any more.</summary>
public sealed class AgentPauseTests
{
    private readonly ForgeHub _hub = new(null);

    public AgentPauseTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new WorkspacesListed([Ws("w")], Now));
        _hub.Apply(new AgentSessionOpened(S1, "w", "lead", Now));
        _hub.Apply(new MessageSent(S1, "go", Now));
    }

    private AgentPause? Pause => WorkspaceAttention.Of(_hub.State, _hub.State.Workspaces[0], null).Pause;

    private void Chat(ChatEvent e) => _hub.Apply(new ChatEventReceived(e, Now));

    private static TurnCompleted Turn(string? result = "done", bool isError = false) => new(S1, "success", isError, result, 0.1m, 0.1m);

    [Fact]
    public void ItsText_IsTheLeadsLast_NotASubagents_NorOneBeforeTheLastMessage()
    {
        Chat(new AssistantText(S1, "Mine"));
        Chat(new ToolCalled(S1, "t", "Agent", default));
        Chat(new AssistantText(S1, "A subagent's") { ParentToolUseId = "t" });
        Chat(Turn());
        Assert.Equal("Mine", Pause?.Text);

        _hub.Apply(new MessageSent(S1, "/compact", Now));
        Chat(Turn());
        Assert.Equal((true, null), (Pause is not null, Pause?.Text));
    }

    [Fact]
    public void AnErrorTurn_SaysItsResult()
    {
        Chat(new AssistantText(S1, "Working on it"));
        Chat(Turn("API Error: 500", isError: true));

        Assert.Equal("API Error: 500", Pause?.Text);
    }

    [Fact]
    public void ATurnThatOnlyHandledANotification_KeepsTheStopBefore()
    {
        Chat(new AssistantText(S1, "Which one?"));
        Chat(Turn());
        Chat(new SessionInitialized(S1, S1.ToString(), null));
        Assert.Null(Pause);

        Chat(Turn() with { Empty = true });

        Assert.Equal("Which one?", Pause?.Text);
    }

    [Fact]
    public void ALimitThatDidNotEndTheTurn_IsNotTheReasonOfTheStop_NorOfALaterOne()
    {
        Chat(new UsageLimitReached(S1, "five_hour", null));
        Chat(new AssistantText(S1, "Done on extra usage"));
        Chat(Turn());
        Assert.Equal(("Done on extra usage", null), (Pause?.Text, Pause?.Limit));

        _hub.Apply(new MessageSent(S1, "more", Now));
        Chat(Turn("API Error: 500", isError: true));
        Assert.Null(Pause?.Limit);
    }

    [Fact]
    public void ATerminalsAgentThatWasActiveLater_TakesTheStopAway_AlsoAfterTheAppsAgentEnded()
    {
        Chat(new AssistantText(S1, "Which one?"));
        Chat(Turn());
        Listed(Now.AddMinutes(-1));
        Assert.NotNull(Pause);

        Listed(Now.AddMinutes(10));
        Assert.Null(Pause);

        _hub.Apply(new AgentSessionEnded(S1, true, 0, null, Now.AddMinutes(20)));
        Assert.Null(Pause);

        void Listed(DateTimeOffset at) => _hub.Apply(new WorkspacesListed(
            [Ws("w") with { Sessions = new ListedSessions([new ListedSession("terminal", AgentActivity.Idle, at)]) }], Now));
    }
}
