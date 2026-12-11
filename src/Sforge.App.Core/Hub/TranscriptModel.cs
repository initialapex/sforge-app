using System.Collections.Immutable;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Hub;

/// <summary>How far a tool call is: its result has not arrived, arrived, or arrived as an error.</summary>
public enum ToolCallState
{
    Running,
    Done,
    Failed,
}

/// <summary>What became of a permission prompt.</summary>
public enum PermissionOutcome
{
    Waiting,
    Allowed,
    Denied,
    Withdrawn,
}

/// <summary>One line of a session's conversation. <see cref="Id"/> is unique in its transcript and never changes.</summary>
public abstract record TranscriptEntry(int Id, DateTimeOffset At);

/// <summary>A message the developer sent.</summary>
public sealed record DeveloperMessage(int Id, DateTimeOffset At, string Text) : TranscriptEntry(Id, At);

/// <summary>Text of the agent: it grows piece by piece until <see cref="IsComplete"/>.</summary>
public sealed record AgentMessage(int Id, DateTimeOffset At, string Text, bool IsComplete) : TranscriptEntry(Id, At);

/// <summary>A tool call (tool-line decision): <see cref="Output"/> is the last 200 lines of its result, null before it.</summary>
public sealed record ToolCallEntry(int Id, DateTimeOffset At, string ToolUseId, string Name, string? Argument, ToolCallState State, string? Output)
    : TranscriptEntry(Id, At);

/// <summary>A permission prompt and, once it is over, its outcome; <see cref="Reason"/> is the developer's reason of a denial.</summary>
public sealed record PermissionEntry(int Id, DateTimeOffset At, PermissionAsked Ask, PermissionOutcome Outcome, string? Reason)
    : TranscriptEntry(Id, At);

/// <summary>A turn ended; <see cref="Error"/> is claude's message when it ended with an error that is not an interrupt.</summary>
public sealed record TurnEndEntry(int Id, DateTimeOffset At, bool Interrupted, string? Error) : TranscriptEntry(Id, At);

/// <summary>claude ended on its own, or could not start (<see cref="ExitCode"/> -1 and the reason as the tail).</summary>
public sealed record SessionFailedEntry(int Id, DateTimeOffset At, int ExitCode, string? StdErrTail) : TranscriptEntry(Id, At);

/// <summary>
/// The conversation of one app session (transcript-in-hub decision). <see cref="TurnRunning"/> is true from a sent
/// message or claude's init line until the turn's result (session-state). <see cref="HasConversation"/> is true once
/// claude answered at all: only then can the session be resumed.
/// </summary>
public sealed record Transcript(
    Guid SessionId,
    ImmutableList<TranscriptEntry> Entries,
    bool TurnRunning,
    bool HasConversation,
    decimal? LastTotalCostUsd,
    DateTimeOffset LastActivityAt);

/// <summary>An event of an app session's claude (permission prompts and the session's end have their own inputs).</summary>
public sealed record ChatEventReceived(ChatEvent Event, DateTimeOffset At) : HubInput(At);

/// <summary>The developer's message reached claude.</summary>
public sealed record MessageSent(Guid SessionId, string Text, DateTimeOffset At) : HubInput(At);

/// <summary>An earlier session of the app, read from its files: it is stopped, with the conversation its inputs make (history).</summary>
public sealed record SessionRestored(Guid SessionId, string WorkspaceId, string Name, IReadOnlyList<HubInput> Inputs, DateTimeOffset At) : HubInput(At);

/// <summary>One entry of a conversation was added or updated; no other entry changed.</summary>
public sealed record TranscriptEntryChanged(Guid SessionId, TranscriptEntry Entry, bool Added) : HubChange;

/// <summary>Applies the inputs of a conversation to a snapshot.</summary>
public static class TranscriptReducer
{
    /// <summary>The longest output a tool entry keeps, in lines from its end.</summary>
    public const int MaxOutputLines = 200;

    public static (HubState State, IReadOnlyList<HubChange> Changes) Apply(HubState state, HubInput input) =>
        throw new NotImplementedException();

    /// <summary>The one argument a tool's line shows (tool-line), or null when the app knows none for it.</summary>
    public static string? MainArgument(string toolName, System.Text.Json.JsonElement input) => throw new NotImplementedException();
}

/// <summary>What a workspace's agent is doing, as the app shows it (session-state decision).</summary>
public enum SessionActivity
{
    /// <summary>未啟動: the app has no session of the workspace.</summary>
    None,

    /// <summary>執行中: a turn runs.</summary>
    Working,

    /// <summary>等你: a permission prompt waits.</summary>
    Waiting,

    /// <summary>閒置: no turn runs; the next message continues the session.</summary>
    Idle,

    /// <summary>失敗: claude ended on its own or could not start.</summary>
    Failed,
}

/// <summary>Reads the app's sessions out of a snapshot: one rule for the panel, the sessions page and the now card.</summary>
public static class WorkspaceSessions
{
    /// <summary>The app's session of the workspace: the one that opened or ended last; null when there is none.</summary>
    public static AgentSessionInfo? Find(HubState state, string workspaceId) => throw new NotImplementedException();

    public static SessionActivity ActivityOf(HubState state, string workspaceId) => throw new NotImplementedException();

    /// <summary>True when the list says an agent runs or waits in the workspace and it is not the app's (terminal-also-running).</summary>
    public static bool IsTerminalAgentActive(HubState state, string workspaceId) => throw new NotImplementedException();
}
