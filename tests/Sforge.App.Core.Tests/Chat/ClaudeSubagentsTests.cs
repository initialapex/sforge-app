using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Time.Testing;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Tests.Fakes;

namespace Sforge.App.Core.Tests.Chat;

/// <summary>
/// The running subagents of a session the app did not start, read from its transcript (transcript-lines decision). The
/// lines follow a Claude Code desktop transcript of 2026-12-17: the Agent call has no run_in_background, its result
/// says async_launched.
/// </summary>
public sealed class ClaudeSubagentsTests : IDisposable
{
    private const string Session = "9008d82f-a64c-4d47-a383-0c453ea942bb";
    private const string Project = "C--work-repo--claude-worktrees-20261218-demo";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new(DateTimeOffset.UtcNow);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string Config => Path.Combine(_root, "claude-config");

    private string TranscriptPath => Path.Combine(Config, "projects", Project, Session + ".jsonl");

    private string SubagentPath(string agentId) => Path.Combine(Config, "projects", Project, Session, "subagents", "agent-" + agentId + ".jsonl");

    private ClaudeSubagents Reader() =>
        new(new FakeEnvironmentSource(
            new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["CLAUDE_CONFIG_DIR"] = Config, ["USERPROFILE"] = Path.Combine(_root, "home") },
            null), _time);

    private void Append(params JsonObject[] lines)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(TranscriptPath)!);
        File.AppendAllLines(TranscriptPath, lines.Select(l => l.ToJsonString()));
    }

    private void SubagentWrote(string agentId, DateTimeOffset at)
    {
        var path = SubagentPath(agentId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.AppendAllText(path, "{}\n");
        File.SetLastWriteTimeUtc(path, at.UtcDateTime);
    }

    private static JsonObject AgentCall(string toolUseId, string subagentType, string description) => new()
    {
        ["type"] = "assistant",
        ["timestamp"] = "2026-12-17T15:21:20.271Z",
        ["message"] = new JsonObject
        {
            ["role"] = "assistant",
            ["content"] = new JsonArray(new JsonObject
            {
                ["type"] = "tool_use",
                ["id"] = toolUseId,
                ["name"] = "Agent",
                ["input"] = new JsonObject { ["subagent_type"] = subagentType, ["description"] = description, ["prompt"] = "Do it." },
            }),
        },
    };

    private static JsonObject Launched(string toolUseId, string agentId, string description) => new()
    {
        ["type"] = "user",
        ["timestamp"] = "2026-12-17T15:21:21.000Z",
        ["message"] = new JsonObject
        {
            ["role"] = "user",
            ["content"] = new JsonArray(new JsonObject
            {
                ["type"] = "tool_result",
                ["tool_use_id"] = toolUseId,
                ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = "Async agent launched successfully." }),
            }),
        },
        ["toolUseResult"] = new JsonObject
        {
            ["isAsync"] = true,
            ["status"] = "async_launched",
            ["agentId"] = agentId,
            ["description"] = description,
            ["prompt"] = "Do it.",
        },
    };

    private static JsonObject BashCall(string toolUseId) => new()
    {
        ["type"] = "assistant",
        ["message"] = new JsonObject
        {
            ["role"] = "assistant",
            ["content"] = new JsonArray(new JsonObject
            {
                ["type"] = "tool_use",
                ["id"] = toolUseId,
                ["name"] = "Bash",
                ["input"] = new JsonObject { ["command"] = "dotnet test", ["run_in_background"] = true },
            }),
        },
    };

    private static JsonObject BashStarted(string toolUseId) => new()
    {
        ["type"] = "user",
        ["message"] = new JsonObject
        {
            ["role"] = "user",
            ["content"] = new JsonArray(new JsonObject { ["type"] = "tool_result", ["tool_use_id"] = toolUseId, ["content"] = "Command running in background with ID: bqqqe3i7g" }),
        },
        ["toolUseResult"] = new JsonObject { ["backgroundTaskId"] = "bqqqe3i7g", ["stdout"] = "", ["stderr"] = "" },
    };

    private static JsonObject Notification(string taskId, string toolUseId) => new()
    {
        ["type"] = "queue-operation",
        ["operation"] = "enqueue",
        ["timestamp"] = "2026-12-17T15:36:15.035Z",
        ["sessionId"] = Session,
        ["content"] = $"<task-notification>\n<task-id>{taskId}</task-id>\n<tool-use-id>{toolUseId}</tool-use-id>\n<output-file>C:\\Temp\\{taskId}.output</output-file>\n<status>completed</status>\n<summary>Agent \"x\" completed</summary>\n</task-notification>",
    };

    [Fact]
    [Trait("AC", "subagent.transcript")]
    public void LaunchedWithoutNotification_Runs()
    {
        Append(AgentCall("toolu_1", "sforge:implementer", "Implement finished workshops"), Launched("toolu_1", "a1c98", "Implement finished workshops"));
        SubagentWrote("a1c98", _time.GetUtcNow());

        var running = Assert.Single(Reader().Running(Session));
        Assert.Equal(("a1c98", "sforge:implementer", "Implement finished workshops"), (running.Id, running.Name, running.Description));
    }

    [Fact]
    [Trait("AC", "subagent.transcript")]
    public void Notification_EndsIt_AlsoWhenItComesTwice()
    {
        var reader = Reader();
        Append(AgentCall("toolu_1", "sforge:implementer", "Implement"), Launched("toolu_1", "a1c98", "Implement"));
        SubagentWrote("a1c98", _time.GetUtcNow());
        Assert.Single(reader.Running(Session));

        Append(Notification("a1c98", "toolu_1"));
        Assert.Empty(reader.Running(Session));

        Append(Notification("a1c98", "toolu_1"));
        Assert.Empty(reader.Running(Session));
        Assert.Empty(Reader().Running(Session));
    }

    [Fact]
    [Trait("AC", "subagent.transcript")]
    public void BackgroundBash_NeverCounts()
    {
        Append(BashCall("toolu_9"), BashStarted("toolu_9"));
        Assert.Empty(Reader().Running(Session));

        Append(Notification("bqqqe3i7g", "toolu_9"));
        Assert.Empty(Reader().Running(Session));
    }

    [Fact]
    [Trait("AC", "subagent.transcript")]
    public void SilentForSixteenMinutes_NoLongerRuns()
    {
        Append(AgentCall("toolu_1", "sforge:verifier", "Verify"), Launched("toolu_1", "ad651", "Verify"));
        SubagentWrote("ad651", _time.GetUtcNow().AddMinutes(-16));

        Assert.Empty(Reader().Running(Session));
    }

    [Fact]
    [Trait("AC", "subagent.transcript")]
    public void SilentForFourteenMinutes_StillRuns()
    {
        Append(AgentCall("toolu_1", "sforge:verifier", "Verify"), Launched("toolu_1", "ad651", "Verify"));
        SubagentWrote("ad651", _time.GetUtcNow().AddMinutes(-14));

        Assert.Single(Reader().Running(Session));
    }

    [Fact]
    [Trait("AC", "subagent.transcript")]
    public void LinesAddedAfterARead_AreReadNext_OldestFirst()
    {
        var reader = Reader();
        Append(AgentCall("toolu_1", "sforge:verifier", "Verify"), Launched("toolu_1", "ad651", "Verify"));
        SubagentWrote("ad651", _time.GetUtcNow());
        Assert.Single(reader.Running(Session));

        Append(AgentCall("toolu_2", "sforge:implementer", "Fix round 2"), Launched("toolu_2", "ae049", "Fix round 2"));
        SubagentWrote("ae049", _time.GetUtcNow());

        Assert.Equal(["ad651", "ae049"], reader.Running(Session).Select(r => r.Id));
    }

    [Fact]
    [Trait("AC", "subagent.transcript")]
    public void NoTranscript_NoneRuns()
    {
        Assert.Empty(Reader().Running(Session));
    }

    // The characters as they are, not as \u escapes: Claude Code writes them so.
    private static readonly JsonSerializerOptions Raw = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private void AppendBytes(params byte[][] parts)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(TranscriptPath)!);
        using var file = new FileStream(TranscriptPath, FileMode.Append);
        foreach (var part in parts)
        {
            file.Write(part);
        }
    }

    private static byte[] RawLine(JsonObject line) => Encoding.UTF8.GetBytes(line.ToJsonString(Raw) + "\n");

    private static JsonObject Said(string text) => new() { ["type"] = "assistant", ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = text } };

    [Fact]
    [Trait("AC", "subagent.first-read-memory")]
    public void AFirstReadOfALongTranscript_FindsTheEarlyAgent_WithoutHoldingTheFile()
    {
        AppendBytes(RawLine(AgentCall("toolu_1", "sforge:implementer", "實作清單")), RawLine(Launched("toolu_1", "a1c98", "實作清單")));
        var filler = RawLine(Said(new string('讀', 30_000)));
        AppendBytes([.. Enumerable.Repeat(filler, 250)]);
        SubagentWrote("a1c98", _time.GetUtcNow());
        var size = new FileInfo(TranscriptPath).Length;
        Assert.True(size > 20_000_000);
        var reader = Reader();

        var before = GC.GetAllocatedBytesForCurrentThread();
        var running = reader.Running(Session);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        var agent = Assert.Single(running);
        Assert.Equal(("a1c98", "sforge:implementer", "實作清單"), (agent.Id, agent.Name, agent.Description));
        Assert.True(allocated <= size / 2, $"Read {size} bytes and allocated {allocated}.");
    }

    [Fact]
    [Trait("AC", "subagent.first-read-memory")]
    public void ALineStillBeingWritten_IsReadOnceItIsWhole()
    {
        var line = RawLine(Launched("toolu_1", "a1c98", "實作"));

        // The cut lies inside a character of the description.
        var cut = Encoding.UTF8.GetString(line).IndexOf('實', StringComparison.Ordinal);
        cut = Encoding.UTF8.GetByteCount(Encoding.UTF8.GetString(line)[..cut]) + 1;
        AppendBytes(RawLine(AgentCall("toolu_1", "sforge:implementer", "實作")), line[..cut]);
        SubagentWrote("a1c98", _time.GetUtcNow());
        var reader = Reader();
        Assert.Empty(reader.Running(Session));

        AppendBytes(line[cut..^1]);
        Assert.Empty(reader.Running(Session));

        AppendBytes(line[^1..]);
        Assert.Equal("實作", Assert.Single(reader.Running(Session)).Description);
    }

    [Fact]
    [Trait("AC", "subagent.first-read-memory")]
    public void AShorterTranscript_IsReadFromTheStart()
    {
        AppendBytes(RawLine(Said(new string('x', 5_000))), RawLine(Launched("toolu_1", "a1c98", "First")));
        SubagentWrote("a1c98", _time.GetUtcNow());
        var reader = Reader();
        Assert.Equal("a1c98", Assert.Single(reader.Running(Session)).Id);

        File.WriteAllBytes(TranscriptPath, RawLine(Launched("toolu_2", "ae049", "Second")));
        SubagentWrote("ae049", _time.GetUtcNow());

        Assert.Equal("ae049", Assert.Single(reader.Running(Session)).Id);
    }

    // Whatever the size of the parts it reads in, some lines and characters lie across two of them.
    [Fact]
    [Trait("AC", "subagent.first-read-memory")]
    public void LinesAcrossTheParts_AreWhole()
    {
        var descriptions = Enumerable.Range(0, 60).Select(i => new string('字', 700 * i) + new string('a', i % 3)).ToList();
        for (var i = 0; i < descriptions.Count; i++)
        {
            AppendBytes(RawLine(Launched("toolu_" + i, "agent" + i, descriptions[i])));
            SubagentWrote("agent" + i, _time.GetUtcNow());
        }

        Assert.Equal(descriptions, Reader().Running(Session).Select(r => r.Description));
    }

    [Fact]
    [Trait("AC", "subagent.first-read-memory")]
    public void AnInvalidByte_KeepsTheRestOfItsLine()
    {
        var line = RawLine(Launched("toolu_1", "a1c98", "Fix #it"));
        line[Array.IndexOf(line, (byte)'#')] = 0xFF;
        AppendBytes(line);
        SubagentWrote("a1c98", _time.GetUtcNow());

        Assert.Equal("Fix \uFFFDit", Assert.Single(Reader().Running(Session)).Description);
    }
}
