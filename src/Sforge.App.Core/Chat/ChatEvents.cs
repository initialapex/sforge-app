using System.Text.Json;

namespace Sforge.App.Core.Chat;

/// <summary>
/// Something that happened in one claude session (APP-22). The records are the input that the app's state hub
/// (APP-17/APP-24) takes and records; sessions and the permission broker raise them as C# events.
/// </summary>
public abstract record ChatEvent(Guid SessionId);

/// <summary>The claude process started (a new session, or <paramref name="Resumed"/> with <c>--resume</c>).</summary>
public sealed record SessionStarted(Guid SessionId, bool Resumed) : ChatEvent(SessionId);

/// <summary>claude's <c>system init</c> line: the session id it reports and the model it uses.</summary>
public sealed record SessionInitialized(Guid SessionId, string ReportedSessionId, string? Model) : ChatEvent(SessionId);

/// <summary>The lead entered a worktree (EnterWorktree's <c>tool_use_result.worktreePath</c>; link-on-enter decision).</summary>
public sealed record WorktreeEntered(Guid SessionId, string Path) : ChatEvent(SessionId);

/// <summary>A piece of assistant text as it streams (<c>--include-partial-messages</c>).</summary>
public sealed record TextDelta(Guid SessionId, string Text) : ChatEvent(SessionId);

/// <summary>A complete text block of an assistant message.</summary>
public sealed record AssistantText(Guid SessionId, string Text) : ChatEvent(SessionId)
{
    /// <summary>The id of the Agent call whose subagent wrote it; null for the lead's own text (fold-shape decision).</summary>
    public string? ParentToolUseId { get; init; }
}

/// <summary>The assistant called a tool.</summary>
public sealed record ToolCalled(Guid SessionId, string ToolUseId, string ToolName, JsonElement Input) : ChatEvent(SessionId)
{
    /// <summary>The id of the Agent call whose subagent called it; null for the lead's own call (fold-shape decision).</summary>
    public string? ParentToolUseId { get; init; }
}

/// <summary>A tool call's result as the agent sees it.</summary>
public sealed record ToolResult(Guid SessionId, string ToolUseId, string Content, bool IsError) : ChatEvent(SessionId)
{
    /// <summary>The id of the Agent call whose subagent got it; null for the lead's own result (fold-shape decision).</summary>
    public string? ParentToolUseId { get; init; }

    /// <summary>
    /// True when it is the launch of a background subagent or command: the call runs on until <see cref="SubagentEnded"/>
    /// (row-shape, lead-command-row decisions).
    /// </summary>
    public bool Background { get; init; }

    /// <summary>The file that a launched background command writes its output to; null otherwise (command-output decision).</summary>
    public string? OutputPath { get; init; }
}

/// <summary>
/// A message that an agent got, with what it works on: what a subagent was told, or what the developer or a lead wrote to a
/// session that the app did not start.
/// </summary>
public sealed record UserText(Guid SessionId, string Text) : ChatEvent(SessionId)
{
    /// <summary>The id of the Agent call whose subagent got it; null for the session's own agent.</summary>
    public string? ParentToolUseId { get; init; }
}

/// <summary>
/// claude started a subagent at any depth, in the foreground or the background, or a background command of the lead
/// (<paramref name="IsCommand"/>); also when it wakes one that waited, by the same <paramref name="TaskId"/>.
/// <paramref name="ToolUseId"/> is the call that started it.
/// </summary>
public sealed record AgentTaskStarted(Guid SessionId, string TaskId, string ToolUseId, string Name, string Description, bool IsCommand)
    : ChatEvent(SessionId);

/// <summary>
/// The task of an <see cref="AgentTaskStarted"/> ended with claude's <paramref name="Status"/> (completed, failed, stopped,
/// killed). A subagent that waits for its own command has not ended.
/// </summary>
public sealed record AgentTaskEnded(Guid SessionId, string TaskId, string Status) : ChatEvent(SessionId);

/// <summary>
/// One turn ended (claude's <c>result</c> line). <paramref name="TotalCostUsd"/> is the session's total, also across
/// <c>--resume</c>; <paramref name="TurnCostUsd"/> is this turn's part of it, null when the previous total is unknown.
/// </summary>
public sealed record TurnCompleted(Guid SessionId, string Subtype, bool IsError, string? Result, decimal TotalCostUsd, decimal? TurnCostUsd)
    : ChatEvent(SessionId)
{
    /// <summary>True when the turn ended because the app interrupted it (<see cref="IClaudeSession.InterruptAsync"/>).</summary>
    public bool Interrupted { get; init; }

    /// <summary>
    /// True when claude handled a subagent's notification without a model call: the turn shows nothing (empty-turn
    /// decision).
    /// </summary>
    public bool Empty { get; init; }
}

/// <summary>
/// claude refused the turn because a usage limit is reached (its <c>rate_limit_event</c> with status rejected; usage-limit
/// decision). <paramref name="LimitType"/> is claude's name of the limit, such as five_hour or seven_day;
/// <paramref name="ResetsAt"/> is null when claude does not say when it ends.
/// </summary>
public sealed record UsageLimitReached(Guid SessionId, string? LimitType, DateTimeOffset? ResetsAt) : ChatEvent(SessionId);

/// <summary>
/// The background subagent or command that the lead's call <paramref name="ToolUseId"/> started, or the subagent that its
/// message woke, ended with claude's <paramref name="Status"/> (completed, failed, stopped, killed; row-state,
/// lead-command-row decisions). A subagent that waits for its own command has not ended (agent-row-end decision).
/// </summary>
public sealed record SubagentEnded(Guid SessionId, string ToolUseId, string Status) : ChatEvent(SessionId);

/// <summary>
/// claude switched the session to <paramref name="Mode"/> (live-switch): the conversation shows "權限模式改為「X」".
/// </summary>
public sealed record PermissionModeChanged(Guid SessionId, PermissionMode Mode) : ChatEvent(SessionId);

/// <summary>
/// An agent of the session planned a wakeup (ScheduleWakeup, CronCreate), which claude keeps in its process
/// (track-scheduled-wakeups decision). <paramref name="Id"/> is the cron job's id, null for the session's one
/// ScheduleWakeup; <paramref name="At"/> is when it fires next; one that <paramref name="Repeats"/> stays until it is
/// cancelled.
/// </summary>
public sealed record WakeupScheduled(Guid SessionId, string? Id, DateTimeOffset At, bool Repeats) : ChatEvent(SessionId);

/// <summary>An agent of the session cancelled the wakeup <paramref name="Id"/> (null: its ScheduleWakeup).</summary>
public sealed record WakeupCancelled(Guid SessionId, string? Id) : ChatEvent(SessionId);

/// <summary>
/// The claude process ended: <paramref name="Stopped"/> when the app stopped it, otherwise on its own with
/// <paramref name="ExitCode"/> and the last lines of its stderr.
/// </summary>
public sealed record SessionEnded(Guid SessionId, bool Stopped, int ExitCode, string StdErrTail) : ChatEvent(SessionId);

/// <summary>
/// A background subagent of a session that still runs: <paramref name="Id"/> is claude's task id (the agent id),
/// <paramref name="Name"/> its subagent_type as claude names it (general-purpose when the call names none),
/// <paramref name="Description"/> the Agent call's description, <paramref name="StartedAt"/> when it started, null when
/// unknown (subagent-text decision).
/// </summary>
public sealed record RunningSubagent(string Id, string Name, string Description, DateTimeOffset? StartedAt)
{
    /// <summary>
    /// The description of the background command that it ended its turn to wait for; claude wakes it when the command
    /// ends. Null while it works (waiting-source decision).
    /// </summary>
    public string? WaitsFor { get; init; }
}

/// <summary>
/// A command that the lead itself runs in the background: <paramref name="Id"/> is claude's task id,
/// <paramref name="Description"/> the call's description (separate-command-list decision).
/// </summary>
public sealed record BackgroundCommand(string Id, string Description, DateTimeOffset? StartedAt);

/// <summary>
/// The lead's own background commands changed; <paramref name="Running"/> is the whole list, oldest first
/// (separate-command-list decision). A command that ended stays in it until claude goes on (lead-command-end decision).
/// </summary>
public sealed record BackgroundCommandsChanged(Guid SessionId, IReadOnlyList<BackgroundCommand> Running) : ChatEvent(SessionId)
{
    public bool Equals(BackgroundCommandsChanged? other) =>
        other is not null && SessionId == other.SessionId && Running.SequenceEqual(other.Running);

    public override int GetHashCode() => HashCode.Combine(SessionId, Running.Count);
}

/// <summary>
/// The session's running background subagents changed; <paramref name="Running"/> is the whole list, also the ones that
/// wait for a command, oldest first, and empty when none runs any more (stream-lines, waiting-source decisions).
/// </summary>
public sealed record SubagentsChanged(Guid SessionId, IReadOnlyList<RunningSubagent> Running) : ChatEvent(SessionId)
{
    public bool Equals(SubagentsChanged? other) =>
        other is not null && SessionId == other.SessionId && Running.SequenceEqual(other.Running);

    public override int GetHashCode() => HashCode.Combine(SessionId, Running.Count);
}
