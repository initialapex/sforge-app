using System.Text.Json;
using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Tests.Fakes;

/// <summary>
/// What claude's stream says while a lead (session <paramref name="session"/>) starts agents and commands, by the events that
/// the app makes of it. Both test projects compile this file.
/// </summary>
public sealed class AgentTalk(Guid session, Action<ChatEvent> hear, Func<DateTimeOffset> now)
{
    private readonly List<RunningSubagent> _background = [];
    private readonly List<BackgroundCommand> _commands = [];
    private readonly Dictionary<string, string?> _parents = [];

    /// <summary>The lead, or the agent <paramref name="parent"/>, starts an agent.</summary>
    public void Start(string id, string name, string task, string? parent = null, bool background = false)
    {
        _parents[id] = parent;
        hear(new ToolCalled(session, id, "Agent", Json(new { description = task, subagent_type = name, prompt = "Please do: " + task })) { ParentToolUseId = parent });
        if (background)
        {
            _background.Add(new RunningSubagent("task-" + id, name, task, now()));
            hear(new SubagentsChanged(session, [.. _background]));
        }

        hear(new AgentTaskStarted(session, "task-" + id, id, name, task, false));
        if (background)
        {
            hear(new ToolResult(session, id, "Launched.", false) { ParentToolUseId = parent, Background = true });
        }
    }

    /// <summary>The lead starts a background command.</summary>
    public void Command(string id, string description, string? output = null)
    {
        hear(new ToolCalled(session, id, "Bash", Json(new { command = "dotnet test", description, run_in_background = true })));
        _commands.Add(new BackgroundCommand("task-" + id, description, now()));
        hear(new BackgroundCommandsChanged(session, [.. _commands]));
        hear(new AgentTaskStarted(session, "task-" + id, id, "Bash", description, true));
        hear(new ToolResult(session, id, "Running in the background.", false) { Background = true, OutputPath = output });
    }

    public void Say(string? id, string text) => hear(new AssistantText(session, text) { ParentToolUseId = id });

    public void Tool(string? id, string call, string command) =>
        hear(new ToolCalled(session, call, "Bash", Json(new { command })) { ParentToolUseId = id });

    public void Result(string? id, string call, string output) => hear(new ToolResult(session, call, output, false) { ParentToolUseId = id });

    /// <summary>A background agent ended its turn to wait for its own command.</summary>
    public void Wait(string id, string command)
    {
        var at = _background.FindIndex(a => a.Id == "task-" + id);
        _background[at] = _background[at] with { WaitsFor = command };
        hear(new SubagentsChanged(session, [.. _background]));
    }

    /// <summary>It ended; a foreground agent's answer is the result of its call.</summary>
    public void End(string id, string status = "completed")
    {
        var isBackground = _background.RemoveAll(a => a.Id == "task-" + id) > 0;
        var isCommand = _commands.RemoveAll(c => c.Id == "task-" + id) > 0;
        hear(new AgentTaskEnded(session, "task-" + id, status));
        if (isBackground)
        {
            hear(new SubagentEnded(session, id, status));
            hear(new SubagentsChanged(session, [.. _background]));
        }
        else if (isCommand)
        {
            hear(new SubagentEnded(session, id, status));
            hear(new BackgroundCommandsChanged(session, [.. _commands]));
        }
        else
        {
            hear(new ToolResult(session, id, "ended", status != "completed") { ParentToolUseId = _parents[id] });
        }
    }

    public void EndTurn() => hear(new TurnCompleted(session, "success", false, "ok", 0.1m, 0.1m));

    public static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
}
