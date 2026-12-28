using System.Text.Json;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Tests.Fakes;
using static Sforge.App.Core.Tests.Fakes.InboxFixture;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>The subagents in the transcripts of sessions the app did not start, over more than one read.</summary>
public sealed class TranscriptAgentsTests : IDisposable
{
    private const string Session = "7e5a0000-1111-2222-3333-444455556666";
    private const string At = "2026-12-28T01:00:00.000Z";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly ClaudeTranscriptReader _reader;
    private readonly ForgeHub _hub = new(null);

    public TranscriptAgentsTests()
    {
        Directory.CreateDirectory(Subagents);
        _reader = new ClaudeTranscriptReader(new FakeEnvironmentSource(
            new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["CLAUDE_CONFIG_DIR"] = _root }, null));
        _hub.Apply(new RepositoryOpened(Repo, Now));
        _hub.Apply(new WorkspacesListed([Ws("w1") with { Sessions = new ListedSessions([new ListedSession(Session, AgentActivity.Running, Now) { Role = "lead" }]) }], Now));
    }

    private string Project => Path.Combine(_root, "projects", "C--work-repo");

    private string Main => Path.Combine(Project, Session + ".jsonl");

    private string Subagents => Path.Combine(Project, Session, "subagents");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static string Line(object value) => JsonSerializer.Serialize(value) + "\n";

    private static string Call(string id, string task) => Line(new
    {
        type = "assistant",
        timestamp = At,
        message = new { content = new[] { new { type = "tool_use", id, name = "Agent", input = new { description = task, subagent_type = "Explore", prompt = "Find." } } } },
    });

    private static string Launched(string id) => Line(new
    {
        type = "user",
        timestamp = At,
        message = new { content = new[] { new { type = "tool_result", tool_use_id = id, content = "Launched." } } },
        toolUseResult = new { isAsync = true, status = "async_launched" },
    });

    private static string Ended(string id) => Line(new
    {
        type = "queue-operation",
        timestamp = At,
        content = $"<task-notification>\n<task-id>t</task-id>\n<tool-use-id>{id}</tool-use-id>\n<status>completed</status>\n</task-notification>",
    });

    private static string Text(string text) =>
        Line(new { type = "assistant", timestamp = At, message = new { content = new[] { new { type = "text", text } } } });

    private void Write(string agentId, string call, params string[] lines)
    {
        File.WriteAllText(Path.Combine(Subagents, $"agent-{agentId}.meta.json"), JsonSerializer.Serialize(new { toolUseId = call }));
        File.AppendAllText(Path.Combine(Subagents, $"agent-{agentId}.jsonl"), string.Concat(lines));
    }

    private AgentRun[] Read()
    {
        _hub.Apply(new TranscriptRead(Session, _reader.ReadNew(Session)!, Now));
        return [.. _hub.State.ReadTranscripts[Session].Agents];
    }

    [Fact]
    public void AnAgentOfAnAgent_IsFound_AndWhatBothWriteLaterToo()
    {
        File.AppendAllText(Main, Call("outer", "find") + Launched("outer"));
        Write("b", "inner", Text("inner one"));
        Write("a", "outer", Call("inner", "look"));

        var runs = Read();
        Assert.Equal([("outer", null), ("inner", "outer")], runs.Select(r => (r.ToolUseId, r.Parent)));

        File.AppendAllText(Main, Ended("outer"));
        Write("b", "inner", Text("inner two"));
        runs = Read();
        Assert.Equal((AgentRunEnd.Done, "inner two"), (runs[0].End, Assert.IsType<AgentMessage>(runs[1].Conversation.Entries[^1]).Text));
    }

    [Fact]
    public void TheLongConversationOfAnAgent_SaysThatItIsCut()
    {
        File.AppendAllText(Main, Call("a", "find"));
        Write("a", "a", Text(new string('x', ClaudeTranscriptReader.MaxFirstRead)), Text("last"));

        var run = Assert.Single(Read());

        Assert.True(run.Conversation.IsCut);
        Assert.False(_hub.State.ReadTranscripts[Session].IsCut);
        Assert.Equal("last", Assert.IsType<AgentMessage>(run.Conversation.Entries[^1]).Text);
    }

    // What Claude Code keeps beside the transcript of a subagent, as 2.1.350 writes it.
    private void WriteMeta(string agentId, string call, string task, string? parentAgentId = null, bool? finished = null) => File.WriteAllText(
        Path.Combine(Subagents, $"agent-{agentId}.meta.json"),
        JsonSerializer.Serialize(new { agentType = "sforge:implementer", description = task, toolUseId = call, requestShape = "background", parentAgentId, finished }));

    private void CutMain(params string[] lines) => File.WriteAllText(Main, Text(new string('x', ClaudeTranscriptReader.MaxFirstRead)) + string.Concat(lines));

    [Fact]
    public void AnAgentThatStartedBeforeTheCut_AndStillRuns_IsThere_WithTheAgentItStarted()
    {
        CutMain(Text("later"));
        WriteMeta("a", "outer", "匯出設定");
        File.WriteAllText(Path.Combine(Subagents, "agent-a.jsonl"), Text("at work"));
        WriteMeta("b", "inner", "look", parentAgentId: "a");
        File.WriteAllText(Path.Combine(Subagents, "agent-b.jsonl"), Text("inner one"));

        var runs = Read();

        Assert.Equal([("outer", "sforge:implementer", "匯出設定", null), ("inner", "sforge:implementer", "look", "outer")], runs.Select(r => (r.ToolUseId, r.Name, r.Task, r.Parent)));
        Assert.All(runs, r => Assert.True(r is { End: null, IsBackground: true }));
        Assert.Equal(DateTimeOffset.Parse(At, System.Globalization.CultureInfo.InvariantCulture), runs[0].StartedAt);
        Assert.Equal("at work", Assert.IsType<AgentMessage>(Assert.Single(runs[0].Conversation.Entries)).Text);

        File.AppendAllText(Main, Ended("outer"));
        Assert.Equal(AgentRunEnd.Done, Read()[0].End);
    }

    [Fact]
    public void AnAgentBeforeTheCut_ThatAnswered_IsFinished_OrIsSilentForLong_IsNotThere()
    {
        CutMain(Text("later"));
        WriteMeta("a", "answered", "one");
        File.WriteAllText(
            Path.Combine(Subagents, "agent-a.jsonl"),
            Line(new { type = "assistant", timestamp = At, message = new { stop_reason = "end_turn", content = new[] { new { type = "text", text = "Done." } } } }));
        WriteMeta("b", "finished", "two", finished: true);
        File.WriteAllText(Path.Combine(Subagents, "agent-b.jsonl"), Text("one"));
        WriteMeta("c", "silent", "three");
        var silent = Path.Combine(Subagents, "agent-c.jsonl");
        File.WriteAllText(silent, Text("one"));
        File.SetLastWriteTimeUtc(silent, DateTime.UtcNow - ClaudeSubagents.StaleAfter);

        Assert.Empty(Read());
    }

    [Fact]
    public void WithoutACut_AnAgentWhoseCallIsMissing_IsNotThere()
    {
        File.WriteAllText(Main, Text("one"));
        WriteMeta("a", "outer", "find");
        File.WriteAllText(Path.Combine(Subagents, "agent-a.jsonl"), Text("at work"));

        Assert.Empty(Read());
    }

    [Fact]
    public void AFileThatIsGone_HasNoTranscript_AndOneThatCameBackIsReadFromItsStart()
    {
        File.WriteAllText(Main, Text("one"));
        Assert.True(_reader.ReadNew(Session)!.IsFromStart);

        File.Delete(Main);
        Assert.Null(_reader.ReadNew(Session));

        File.WriteAllText(Main, Text("one"));
        Assert.True(_reader.ReadNew(Session) is { IsFromStart: true, Events.Count: 1 });
        Assert.Null(_reader.ReadNew(@"..\..\other"));
    }
}
