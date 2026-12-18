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
}
