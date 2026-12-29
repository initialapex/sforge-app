using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Hub;

/// <summary>Conversations survive an app restart and go with their workspace (history, history-files).</summary>
public sealed class SessionHistoryTests : IDisposable
{
    private readonly string _data = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly List<SessionHistory> _open = [];

    public void Dispose()
    {
        _open.ForEach(h => h.Dispose());
        if (Directory.Exists(_data))
        {
            Directory.Delete(_data, recursive: true);
        }
    }

    private string Folder(Guid id) => Path.Combine(_data, "sessions", id.ToString());

    private string Events(Guid id) => Path.Combine(Folder(id), "events.jsonl");

    private (ForgeHub Hub, SessionHistory History) StartApp()
    {
        var hub = new ForgeHub(null);
        var history = new SessionHistory(hub, _data, new FakeTimeProvider(Now));
        _open.Add(history);
        return (hub, history);
    }

    private static void List(ForgeHub hub, string repository, params string[] workspaces)
    {
        hub.Apply(new RepositoryOpened(repository, Now));
        hub.Apply(new WorkspacesListed([.. workspaces.Select(w => Ws(w))], Now));
    }

    // A message, text in pieces, a tool call, a denied prompt, and the end of the turn.
    private static void Talk(ForgeHub hub, Guid id)
    {
        using var input = JsonDocument.Parse("""{"command":"git log"}""");
        hub.Apply(new AgentSessionOpened(id, "a", "a-lead", Now));
        hub.Apply(new MessageSent(id, "hello", Now));
        foreach (var e in new ChatEvent[]
        {
            new SessionInitialized(id, id.ToString(), "haiku"),
            new TextDelta(id, "piece-one "),
            new TextDelta(id, "piece-two"),
            new AssistantText(id, "The full text."),
            new ToolCalled(id, "t1", "Bash", input.RootElement.Clone()),
            new ToolResult(id, "t1", "commit 1", false),
        })
        {
            hub.Apply(new ChatEventReceived(e, Now));
        }

        hub.Apply(new PermissionRequested(Ask(id, "p1", "git push", PermissionRisk.Risky, new GuardFinding("r", "Pushes.")), Now));
        hub.Apply(new PermissionResolved("p1", Now) { Answer = PermissionAnswer.Deny("not now") });
        hub.Apply(new ChatEventReceived(new TurnCompleted(id, "success", false, "ok", 0.75m, 0.75m), Now));
    }

    // What the panel shows of an entry, without comparing JSON elements by reference.
    private static List<string> Shown(ForgeHub hub, Guid id) => [.. hub.State.Transcripts[id].Entries.Select(e => e switch
    {
        DeveloperMessage m => $"{m.Id} me {m.Text}",
        AgentMessage m => $"{m.Id} agent {m.Text} {m.IsComplete}",
        ToolCallEntry t => $"{t.Id} tool {t.Name} {t.Argument} {t.State} {t.Output}",
        PermissionEntry p => $"{p.Id} permission {p.Ask.ToolName} {p.Ask.Input.GetRawText()} {p.Ask.Risk} {p.Ask.Findings[0].Reason} {p.Outcome} {p.Reason}",
        TurnEndEntry t => $"{t.Id} end {t.Interrupted} {t.Error} {t.At.ToUnixTimeSeconds()}",
        _ => e.ToString(),
    })];

    [Fact]
    [Trait("AC", "chat.history")]
    public async Task TheFiles_HoldTheConversation_WithoutTheTextPieces()
    {
        var (hub, history) = StartApp();
        List(hub, Repo, "a");

        Talk(hub, S1);
        await history.FlushAsync();

        using var record = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(Folder(S1), "session.json")));
        Assert.Contains("\"a-lead\"", record.RootElement.GetRawText());
        var events = await File.ReadAllTextAsync(Events(S1));
        Assert.Contains("The full text.", events);
        Assert.DoesNotContain("piece-", events);
        Assert.All(events.Split('\n', StringSplitOptions.RemoveEmptyEntries), line => JsonDocument.Parse(line).Dispose());
    }

    [Theory]
    [InlineData(200, false)]
    [InlineData(201, true)]
    [Trait("AC", "chat-copy.output-truncated")]
    public async Task AfterARestart_ACutOutputIsStillMarkedAsCut(int lines, bool isCut)
    {
        var (before, writing) = StartApp();
        List(before, Repo, "a");
        using var input = JsonDocument.Parse("""{"command":"seq"}""");
        before.Apply(new AgentSessionOpened(S1, "a", "a-lead", Now));
        before.Apply(new ChatEventReceived(new ToolCalled(S1, "t1", "Bash", input.RootElement.Clone()), Now));
        before.Apply(new ChatEventReceived(new ToolResult(S1, "t1", string.Join('\n', Enumerable.Range(1, lines).Select(n => $"line {n}")), false), Now));
        await writing.FlushAsync();
        writing.Dispose();

        var (hub, history) = StartApp();
        List(hub, Repo, "a");
        await history.FlushAsync();

        var tool = Assert.Single(hub.State.Transcripts[S1].Entries.OfType<ToolCallEntry>());
        Assert.Equal(200, tool.Output!.Split('\n').Length);
        Assert.EndsWith($"line {lines}", tool.Output, StringComparison.Ordinal);
        Assert.Equal(isCut, tool.IsOutputCut);
    }

    [Fact]
    [Trait("AC", "chat.history")]
    public async Task AfterARestart_TheConversationIsTheSame_AndIdle()
    {
        var (before, writing) = StartApp();
        List(before, Repo, "a");
        Talk(before, S1);
        await writing.FlushAsync();
        writing.Dispose();

        var (hub, history) = StartApp();
        List(hub, Repo, "a");
        await history.FlushAsync();

        Assert.Equal(Shown(before, S1), Shown(hub, S1));
        Assert.Equal(5, Shown(hub, S1).Count);
        Assert.Equal(SessionActivity.Idle, WorkspaceSessions.ActivityOf(hub.State, "a"));
        var session = Assert.Single(hub.State.Sessions);
        Assert.Equal(("a", "a-lead", AgentSessionState.Stopped), (session.WorkspaceId, session.Name, session.State));
        Assert.Equal(0.75m, hub.State.Transcripts[S1].LastTotalCostUsd);
        Assert.True(hub.State.Transcripts[S1].HasConversation);
    }

    [Fact]
    [Trait("AC", "chat.history")]
    public async Task RestartInTheMiddleOfATurn_IsIdle_AndItsPromptIsWithdrawn()
    {
        var (before, writing) = StartApp();
        List(before, Repo, "a");
        before.Apply(new AgentSessionOpened(S1, "a", "a-lead", Now));
        before.Apply(new MessageSent(S1, "hello", Now));
        before.Apply(new PermissionRequested(Ask(S1, "p1", "git push", PermissionRisk.Normal), Now));
        await writing.FlushAsync();
        writing.Dispose();

        var (hub, history) = StartApp();
        List(hub, Repo, "a");
        await history.FlushAsync();

        Assert.Equal(SessionActivity.Idle, WorkspaceSessions.ActivityOf(hub.State, "a"));
        Assert.Empty(hub.State.Permissions);
        Assert.Equal(PermissionOutcome.Withdrawn, Assert.IsType<PermissionEntry>(hub.State.Transcripts[S1].Entries[^1]).Outcome);
    }

    [Fact]
    [Trait("AC", "chat.history")]
    public async Task ResumedConversation_IsWrittenAfterTheOldOne()
    {
        var (before, writing) = StartApp();
        List(before, Repo, "a");
        Talk(before, S1);
        await writing.FlushAsync();
        writing.Dispose();
        var (second, middle) = StartApp();
        List(second, Repo, "a");
        await middle.FlushAsync();
        second.Apply(new AgentSessionOpened(S1, "a", "a-lead", Now.AddHours(1)));
        second.Apply(new MessageSent(S1, "more", Now.AddHours(1)));
        await middle.FlushAsync();
        middle.Dispose();

        var (hub, history) = StartApp();
        List(hub, Repo, "a");
        await history.FlushAsync();

        Assert.Equal(["hello", "more"], hub.State.Transcripts[S1].Entries.OfType<DeveloperMessage>().Select(m => m.Text));
        Assert.Equal(6, hub.State.Transcripts[S1].Entries.Select(e => e.Id).Distinct().Count());
    }

    [Fact]
    [Trait("AC", "chat.history")]
    public async Task CutOffLastLine_LosesOnlyThatLine()
    {
        var (before, writing) = StartApp();
        List(before, Repo, "a");
        Talk(before, S1);
        await writing.FlushAsync();
        writing.Dispose();
        await File.AppendAllTextAsync(Events(S1), "{\"type\":\"mess");

        var (hub, history) = StartApp();
        List(hub, Repo, "a");
        await history.FlushAsync();

        Assert.Equal(Shown(before, S1), Shown(hub, S1));
    }

    [Fact]
    [Trait("AC", "chat.history")]
    public async Task WorkspaceThatLeftTheList_TakesItsFiles_AndAFailedListDoesNot()
    {
        var (hub, history) = StartApp();
        List(hub, Repo, "a", "b");
        Talk(hub, S1);
        await history.FlushAsync();

        hub.Apply(new ListFailed("no sforge", Now));
        await history.FlushAsync();
        Assert.True(File.Exists(Events(S1)));

        hub.Apply(new WorkspacesListed([Ws("b")], Now));
        await history.FlushAsync();
        Assert.False(Directory.Exists(Folder(S1)));

        // A late event of the same session does not bring the folder back.
        hub.Apply(new MessageSent(S1, "late", Now));
        await history.FlushAsync();
        Assert.False(Directory.Exists(Folder(S1)));
    }

    [Fact]
    [Trait("AC", "chat.history")]
    public async Task WorkspaceThatLeftTheListWhileTheAppWasClosed_TakesItsFiles()
    {
        var (before, writing) = StartApp();
        List(before, Repo, "a");
        Talk(before, S1);
        await writing.FlushAsync();
        writing.Dispose();

        var (hub, history) = StartApp();
        List(hub, Repo, "b");
        await history.FlushAsync();

        Assert.False(Directory.Exists(Folder(S1)));
        Assert.Empty(hub.State.Sessions);
    }

    [Fact]
    [Trait("AC", "chat.history")]
    public async Task AnotherRepository_NeitherShowsNorDeletesTheConversation()
    {
        var (before, writing) = StartApp();
        List(before, Repo, "a");
        Talk(before, S1);
        await writing.FlushAsync();
        writing.Dispose();

        var (hub, history) = StartApp();
        List(hub, @"C:\work\other", "x");
        await history.FlushAsync();
        Assert.Empty(hub.State.Sessions);
        Assert.True(File.Exists(Events(S1)));

        List(hub, Repo, "a");
        await history.FlushAsync();
        Assert.Equal(S1, Assert.Single(hub.State.Sessions).SessionId);
    }

    // events.jsonl lines of one turn: the lead starts a background Agent (toolu_A), its subagent runs Bash "echo x" and
    // writes "done", and the lead writes MAIN-LAUNCHED. {P} is where the subagent's chat events carry their parent.
    private static readonly string[] SubagentTurn =
    [
        """{"type":"message","sessionId":"{S}","text":"go","at":"2026-12-12T09:00:00+08:00"}""",
        """{"type":"chat","event":{"type":"tool","sessionId":"{S}","toolUseId":"toolu_A","toolName":"Agent","input":{"description":"Child probe","subagent_type":"general-purpose","prompt":"Run echo x."}},"at":"2026-12-12T09:00:01+08:00"}""",
        """{"type":"chat","event":{"type":"result","sessionId":"{S}","toolUseId":"toolu_A","content":"Async agent launched successfully.","isError":false},"at":"2026-12-12T09:00:02+08:00"}""",
        """{"type":"chat","event":{"type":"tool","sessionId":"{S}","toolUseId":"toolu_B","toolName":"Bash","input":{"command":"echo x"}{P}},"at":"2026-12-12T09:00:03+08:00"}""",
        """{"type":"chat","event":{"type":"result","sessionId":"{S}","toolUseId":"toolu_B","content":"x","isError":false{P}},"at":"2026-12-12T09:00:04+08:00"}""",
        """{"type":"chat","event":{"type":"text","sessionId":"{S}","text":"done"{P}},"at":"2026-12-12T09:00:05+08:00"}""",
        """{"type":"chat","event":{"type":"text","sessionId":"{S}","text":"MAIN-LAUNCHED"},"at":"2026-12-12T09:00:06+08:00"}""",
        """{"type":"chat","event":{"type":"turn","sessionId":"{S}","subtype":"success","isError":false,"result":"ok","totalCostUsd":0.1,"turnCostUsd":0.1,"interrupted":false},"at":"2026-12-12T09:00:07+08:00"}""",
    ];

    // The session's folder as an app left it: opened by the app, then the turn's lines as written with or without parents.
    private async Task<ForgeHub> RestoredSubagentTurn(bool withParents)
    {
        var (before, writing) = StartApp();
        List(before, Repo, "a");
        before.Apply(new AgentSessionOpened(S1, "a", "a-lead", Now));
        await writing.FlushAsync();
        writing.Dispose();
        var parent = withParents ? ",\"parentToolUseId\":\"toolu_A\"" : string.Empty;
        await File.AppendAllLinesAsync(Events(S1), SubagentTurn.Select(l => l.Replace("{S}", S1.ToString(), StringComparison.Ordinal).Replace("{P}", parent, StringComparison.Ordinal)));

        var (hub, history) = StartApp();
        List(hub, Repo, "a");
        await history.FlushAsync();
        return hub;
    }

    // What an agent did is in its own conversation, after what it was asked.
    private static string StepsOf(ForgeHub hub, ToolCallEntry call, Func<ToolCallEntry, string> show) =>
        string.Join(" | ", (hub.State.Transcripts[S1].Agents.Find(a => a.ToolUseId == call.ToolUseId)?.Conversation.Entries ?? [])
            .Where(e => e is not DeveloperMessage).Select(e => e is ToolCallEntry t ? show(t) : Assert.IsType<AgentMessage>(e).Text));

    // Each entry as the panel shows it, an Agent call with what its agent did.
    private static List<string> ShownWithSteps(ForgeHub hub) => [.. hub.State.Transcripts[S1].Entries.Select(e => e switch
    {
        DeveloperMessage m => $"me {m.Text}",
        AgentMessage m => $"agent {m.Text}",
        ToolCallEntry t => $"tool {t.Name} {t.Argument} {t.State} [{StepsOf(hub, t, s => $"{s.Name} {s.Argument} {s.State}")}]",
        TurnEndEntry => "end",
        _ => e.ToString(),
    })];

    [Fact]
    [Trait("AC", "thread.subagent-history")]
    [Trait("AC", "agent-chat.steps-in-own")]
    public async Task SubagentEventsWithTheirParent_RestoreFoldedUnderTheAgentCall()
    {
        var hub = await RestoredSubagentTurn(withParents: true);

        Assert.Equal(
            ["me go", "tool Agent Child probe Done [Bash echo x Done | done]", "agent MAIN-LAUNCHED", "end"],
            ShownWithSteps(hub));
    }

    [Fact]
    [Trait("AC", "thread.subagent-history")]
    public async Task EventsWrittenBeforeTheFix_RestoreAsBefore()
    {
        var hub = await RestoredSubagentTurn(withParents: false);

        Assert.Equal(
            ["me go", "tool Agent Child probe Done []", "tool Bash echo x Done []", "agent done", "agent MAIN-LAUNCHED", "end"],
            ShownWithSteps(hub));
    }

    [Fact]
    [Trait("AC", "agent-chat.history")]
    public async Task ASubagentOfAnOlderApp_IsInTheListAsNotRunning_WithItsConversation()
    {
        var hub = await RestoredSubagentTurn(withParents: true);

        var workspace = Assert.Single(hub.State.Workspaces);
        var agent = Assert.Single(AgentStage.Of(hub.State, workspace, Now, AgentStage.DefaultQuietAfter).Agents);
        Assert.Equal(("toolu_A", "general-purpose", "Child probe", false), (agent.Id, agent.Name, agent.Task, agent.IsRunning));
        Assert.Equal("done", agent.LastText);

        var run = Assert.Single(hub.State.Transcripts[S1].Agents);
        Assert.Collection(
            run.Conversation.Entries,
            e => Assert.Equal("Run echo x.", Assert.IsType<DeveloperMessage>(e).Text),
            e => Assert.Equal(("Bash", "echo x", ToolCallState.Done), (Assert.IsType<ToolCallEntry>(e).Name, ((ToolCallEntry)e).Argument, ((ToolCallEntry)e).State)),
            e => Assert.Equal("done", Assert.IsType<AgentMessage>(e).Text));
    }

    // What the new app writes: every new kind of event comes back after a restart.
    [Fact]
    [Trait("AC", "agent-chat.history")]
    public async Task StopsAndNestedAgents_ComeBackAfterARestart()
    {
        var (before, writing) = StartApp();
        List(before, Repo, "a");
        before.Apply(new AgentSessionOpened(S1, "a", "a-lead", Now));
        before.Apply(new MessageSent(S1, "go", Now));
        void Hear(ChatEvent e) => before.Apply(new ChatEventReceived(e, Now));
        Hear(new ToolCalled(S1, "OUTER", "Agent", StageFixture.Json(new { description = "outer", subagent_type = "general-purpose", prompt = "p" })));
        Hear(new AgentTaskStarted(S1, "t1", "OUTER", "general-purpose", "outer", false));
        Hear(new ToolCalled(S1, "INNER", "Agent", StageFixture.Json(new { description = "inner", subagent_type = "Explore", prompt = "p" })) { ParentToolUseId = "OUTER" });
        Hear(new AgentTaskStarted(S1, "t2", "INNER", "Explore", "inner", false));
        before.Apply(new AgentStoppedByDeveloper(S1, "INNER", Now));
        Hear(new AgentTaskEnded(S1, "t2", "stopped"));
        Hear(new AgentTaskEnded(S1, "t1", "completed"));
        await writing.FlushAsync();
        writing.Dispose();

        var (hub, history) = StartApp();
        List(hub, Repo, "a");
        await history.FlushAsync();

        Assert.Equal(
            [("OUTER", null, AgentRunEnd.Done), ("INNER", "OUTER", AgentRunEnd.StoppedByDeveloper)],
            hub.State.Transcripts[S1].Agents.Select(a => (a.ToolUseId, a.Parent, a.End!.Value)));
    }
}
