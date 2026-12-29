using System.Text.Json;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>The conversation slice: which entries the inputs of a session make (transcript-in-hub).</summary>
public sealed class TranscriptReducerTests
{
    private readonly ForgeHub _hub = new(null);
    private readonly List<HubChange> _changes = [];

    public TranscriptReducerTests()
    {
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new WorkspacesListed([Ws("a")], Now));
        _hub.Apply(new AgentSessionOpened(S1, "a", "a-lead", Now));
        _hub.Changed += (_, e) => _changes.AddRange(e.Changes);
    }

    private IReadOnlyList<TranscriptEntry> Entries => _hub.State.Transcripts[S1].Entries;

    private void Chat(ChatEvent e) => _hub.Apply(new ChatEventReceived(e, Now));

    private static ToolCalled Tool(string id, string command)
    {
        using var input = JsonDocument.Parse(JsonSerializer.Serialize(new { command }));
        return new ToolCalled(S1, id, "Bash", input.RootElement.Clone());
    }

    [Fact]
    [Trait("AC", "transcript.entries")]
    public void SentMessage_IsAnEntry()
    {
        _hub.Apply(new MessageSent(S1, "hello", Now));

        Assert.Equal("hello", Assert.IsType<DeveloperMessage>(Assert.Single(Entries)).Text);
    }

    [Fact]
    [Trait("AC", "transcript.entries")]
    public void AgentText_GrowsInOneEntry_AndEndsAsTheFullText()
    {
        Chat(new TextDelta(S1, "Hel"));
        Chat(new TextDelta(S1, "lo"));

        var growing = Assert.IsType<AgentMessage>(Assert.Single(Entries));
        Assert.Equal("Hello", growing.Text);
        Assert.False(growing.IsComplete);

        Chat(new AssistantText(S1, "Hello."));

        var full = Assert.IsType<AgentMessage>(Assert.Single(Entries));
        Assert.Equal("Hello.", full.Text);
        Assert.True(full.IsComplete);
        Assert.Equal(growing.Id, full.Id);

        Chat(new TextDelta(S1, "Next"));
        Assert.Equal(["Hello.", "Next"], Entries.Cast<AgentMessage>().Select(m => m.Text));
    }

    [Fact]
    [Trait("AC", "transcript.entries")]
    public void ToolCall_GetsItsResult_ByItsId()
    {
        Chat(Tool("t1", "one"));
        Chat(Tool("t2", "two"));
        Assert.All(Entries, e => Assert.Equal(ToolCallState.Running, Assert.IsType<ToolCallEntry>(e).State));

        Chat(new ToolResult(S1, "t2", "bad", true));
        Chat(new ToolResult(S1, "t1", "good", false));

        Assert.Equal(
            [("one", ToolCallState.Done, "good"), ("two", ToolCallState.Failed, "bad")],
            Entries.Cast<ToolCallEntry>().Select(t => (t.Argument!, t.State, t.Output!)));
    }

    public static TheoryData<bool, string?, string> Answers => new()
    {
        { true, null, "Allowed" },
        { false, "no commits", "Denied" },
        { false, null, "Denied" },
    };

    [Theory]
    [MemberData(nameof(Answers))]
    [Trait("AC", "transcript.entries")]
    public void PermissionPrompt_BecomesItsAnswer_InTheSameEntry(bool allow, string? reason, string outcome)
    {
        _hub.Apply(new PermissionRequested(Ask(S1, "p", "git push", PermissionRisk.Normal), Now));
        var waiting = Assert.IsType<PermissionEntry>(Assert.Single(Entries));
        Assert.Equal(PermissionOutcome.Waiting, waiting.Outcome);

        _hub.Apply(new PermissionResolved("p", Now) { Answer = allow ? PermissionAnswer.AllowOnce : PermissionAnswer.Deny(reason) });

        var answered = Assert.IsType<PermissionEntry>(Assert.Single(Entries));
        Assert.Equal(waiting.Id, answered.Id);
        Assert.Equal(outcome, answered.Outcome.ToString());
        Assert.Equal(reason, answered.Reason);
    }

    [Fact]
    [Trait("AC", "transcript.entries")]
    public void WithdrawnPrompt_SaysSo()
    {
        _hub.Apply(new PermissionRequested(Ask(S1, "p", "git push", PermissionRisk.Normal), Now));
        _hub.Apply(new PermissionResolved("p", Now));

        Assert.Equal(PermissionOutcome.Withdrawn, Assert.IsType<PermissionEntry>(Assert.Single(Entries)).Outcome);
    }

    [Fact]
    [Trait("AC", "transcript.entries")]
    public void TurnEnds_AndAFailedSession_AreEntries()
    {
        Chat(new TurnCompleted(S1, "success", false, "ok", 0.1m, 0.1m));
        Chat(new TurnCompleted(S1, "error_during_execution", true, null, 0.1m, 0m) { Interrupted = true });
        Chat(new TurnCompleted(S1, "success", true, "API Error: 529", 0.1m, 0m));
        _hub.Apply(new AgentSessionEnded(S1, false, 1, "boom", Now));

        Assert.Collection(
            Entries,
            e => Assert.Equal((false, null), End(e)),
            e => Assert.Equal((true, null), End(e)),
            e => Assert.Equal((false, "API Error: 529"), End(e)),
            e =>
            {
                var failed = Assert.IsType<SessionFailedEntry>(e);
                Assert.Equal(1, failed.ExitCode);
                Assert.Equal("boom", failed.StdErrTail);
            });

        static (bool, string?) End(TranscriptEntry e) => (Assert.IsType<TurnEndEntry>(e).Interrupted, ((TurnEndEntry)e).Error);
    }

    [Fact]
    [Trait("AC", "transcript.entries")]
    public void SessionTheAppStopped_AddsNoEntry()
    {
        _hub.Apply(new MessageSent(S1, "hello", Now));
        _hub.Apply(new AgentSessionEnded(S1, true, 0, null, Now));

        Assert.IsType<DeveloperMessage>(Assert.Single(Entries));
    }

    [Fact]
    [Trait("AC", "transcript.entries")]
    public void EachInput_RaisesOneChange_ThatNamesOnlyItsEntry()
    {
        _hub.Apply(new MessageSent(S1, "hello", Now));
        Chat(new TextDelta(S1, "a"));
        Chat(new TextDelta(S1, "b"));
        Chat(Tool("t1", "one"));
        Chat(new ToolResult(S1, "t1", "good", false));

        var changes = _changes.OfType<TranscriptEntryChanged>().ToList();
        Assert.Equal([true, true, false, true, false], changes.Select(c => c.Added));
        Assert.All(changes, c => Assert.Equal(S1, c.SessionId));
        Assert.Equal(Entries[2], changes[^1].Entry);
        Assert.Equal("ab", Assert.IsType<AgentMessage>(changes[2].Entry).Text);
        Assert.Equal(3, Entries.Select(e => e.Id).Distinct().Count());
    }

    [Fact]
    [Trait("AC", "transcript.entries")]
    public void EventsOfAnUnknownSession_ChangeNothing()
    {
        // S1 proves that the same input does make an entry for a known session.
        _hub.Apply(new MessageSent(S1, "hello", Now));
        _hub.Apply(new MessageSent(S2, "hello", Now));

        Assert.Equal([S1], _hub.State.Transcripts.Keys);
    }

    // The lead's Agent call toolu_A and its result: the subagent runs in the background (thread.subagent-fold).
    private ToolCallEntry AgentLaunched()
    {
        using var input = JsonDocument.Parse("""{"description":"Child probe","subagent_type":"general-purpose","prompt":"Run echo x."}""");
        Chat(new ToolCalled(S1, "toolu_A", "Agent", input.RootElement.Clone()));
        Chat(new ToolResult(S1, "toolu_A", "Async agent launched successfully.", false));
        _changes.Clear();
        return Assert.IsType<ToolCallEntry>(Assert.Single(Entries));
    }

    // A subagent's Bash "echo x", its result and its text "done", all under the Agent call parent.
    private void SubagentWorks(string parent)
    {
        Chat(Tool("toolu_B", "echo x") with { ParentToolUseId = parent });
        Chat(new ToolResult(S1, "toolu_B", "x", false) { ParentToolUseId = parent });
        Chat(new AssistantText(S1, "done") { ParentToolUseId = parent });
    }

    [Fact]
    [Trait("AC", "thread.subagent-fold")]
    [Trait("AC", "agent-chat.steps-in-own")]
    public void SubagentEvents_AreInTheirAgentsConversation_NotEntries()
    {
        var agent = AgentLaunched();

        SubagentWorks("toolu_A");

        var folded = Assert.IsType<ToolCallEntry>(Assert.Single(Entries));
        Assert.Equal(agent.Id, folded.Id);
        Assert.Equal((ToolCallState.Done, "Async agent launched successfully."), (folded.State, folded.Output));
        Assert.Collection(
            Assert.Single(_hub.State.Transcripts[S1].Agents, a => a.ToolUseId == "toolu_A").Conversation.Entries,
            e => Assert.Equal("Run echo x.", Assert.IsType<DeveloperMessage>(e).Text),
            e =>
            {
                var tool = Assert.IsType<ToolCallEntry>(e);
                Assert.Equal(("toolu_B", "Bash", "echo x", ToolCallState.Done), (tool.ToolUseId, tool.Name, tool.Argument, tool.State));
            },
            e => Assert.Equal("done", Assert.IsType<AgentMessage>(e).Text));
        Assert.DoesNotContain(_changes, c => c is TranscriptEntryChanged { Added: true });
    }

    [Fact]
    [Trait("AC", "thread.subagent-fold")]
    public void SubagentEvents_OfAnUnknownParent_ChangeNothing()
    {
        AgentLaunched();
        var before = _hub.State.Transcripts[S1].Entries;

        SubagentWorks("toolu_X");

        Assert.Equal(before, _hub.State.Transcripts[S1].Entries);
        Assert.DoesNotContain(_changes, c => c is TranscriptEntryChanged);
    }

    [Fact]
    [Trait("AC", "thread.subagent-fold")]
    public void LeadText_AfterASubagentsWork_IsANewEntry()
    {
        AgentLaunched();
        SubagentWorks("toolu_A");

        Chat(new AssistantText(S1, "MAIN-LAUNCHED"));

        Assert.Equal(2, Entries.Count);
        var text = Assert.IsType<AgentMessage>(Entries[1]);
        Assert.Equal(("MAIN-LAUNCHED", true), (text.Text, text.IsComplete));
    }
}
