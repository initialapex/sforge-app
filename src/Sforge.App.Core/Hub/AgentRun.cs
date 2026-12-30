using System.Text.RegularExpressions;
using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Hub;

/// <summary>How an agent's work ended.</summary>
public enum AgentRunEnd
{
    Done,
    Failed,

    /// <summary>claude or the agent above it stopped it.</summary>
    Stopped,

    /// <summary>The developer stopped it in the app.</summary>
    StoppedByDeveloper,
}

/// <summary>
/// One subagent at any depth, or one background command of the lead, in the conversation that started it
/// (agent-transcripts decision). <see cref="ToolUseId"/> is the call that started it, <see cref="Parent"/> the call that
/// started the agent above it; null when the lead did. <see cref="Task"/> is the call's description (<see cref="TaskOf"/>).
/// </summary>
public sealed partial record AgentRun(string ToolUseId, bool IsCommand, string Name, string Task, string? Parent, DateTimeOffset StartedAt, Transcript Conversation)
{
    /// <summary>claude's task id, which stops it; null before claude named it.</summary>
    public string? TaskId { get; init; }

    /// <summary>True for a command, and for an agent that whoever started it does not wait for.</summary>
    public bool IsBackground { get; init; }

    /// <summary>What its call says of running in the background; null when it says nothing, as most do, also of one that then does.</summary>
    public bool? AsksForBackground { get; init; }

    /// <summary>When claude woke it last after it had ended its turn; null when it never did.</summary>
    public DateTimeOffset? WokenAt { get; init; }

    /// <summary>Its last message, text, tool call or tool result; its start, or when it was woken, before one.</summary>
    public DateTimeOffset LastActionAt => new[] { StartedAt, WokenAt, Conversation.LastActionAt }.Max()!.Value;

    /// <summary>The background command that it ended its turn to wait for, and since when; null while it works.</summary>
    public string? WaitsFor { get; init; }

    public DateTimeOffset? WaitsSince { get; init; }

    /// <summary>Null while it runs.</summary>
    public AgentRunEnd? End { get; init; }

    public DateTimeOffset? EndedAt { get; init; }

    /// <summary>The file a background command writes its output to; null for an agent.</summary>
    public string? OutputPath { get; init; }

    /// <summary>
    /// What an agent was told to do, in one line: the name of the thread for a role that sforge woke (its id without the
    /// time), else the first line (real-agent-texts decision).
    /// </summary>
    public static string TaskOf(string? told)
    {
        var line = (told ?? string.Empty).Trim().Split('\n')[0].TrimEnd();
        return WakeOfRole().Match(line) is { Success: true } wake ? wake.Groups["name"].Value : line;
    }

    // The sentence that sforge meet run wakes a role with (MeetRunner.WakeSentence of sforge-cli).
    [GeneratedRegex(@"^New messages for you in thread (?:\d{8}-\d{4}-)?(?<name>\S+): run ", RegexOptions.CultureInvariant)]
    private static partial Regex WakeOfRole();
}

/// <summary>The developer stopped a subagent or a background command of the session in the app, and claude confirmed it.</summary>
public sealed record AgentStoppedByDeveloper(Guid SessionId, string ToolUseId, DateTimeOffset At) : HubInput(At);

/// <summary>
/// The app stopped a session that it did not start, such as a meeting role. claude does not write that in the session's
/// state, so it counts as stopped until the state has a newer time (stopped-role-state decision).
/// </summary>
public sealed record ListedSessionStopped(string SessionId, DateTimeOffset At) : HubInput(At);

/// <summary>What was added to the transcript of a session that the app did not start (transcript-reader decision).</summary>
public sealed record TranscriptRead(string SessionId, TranscriptPart Part, DateTimeOffset At) : HubInput(At);
