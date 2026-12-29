using System.Collections.Immutable;
using System.Text.Json;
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

    /// <summary>Withdrawn, and the developer's answer came too late: the card stays until 關閉 (refused-in-hub).</summary>
    Refused,
}

/// <summary>One line of a session's conversation. <see cref="Id"/> is unique in its transcript and never changes.</summary>
public abstract record TranscriptEntry(int Id, DateTimeOffset At);

/// <summary>A message the developer sent.</summary>
public sealed record DeveloperMessage(int Id, DateTimeOffset At, string Text) : TranscriptEntry(Id, At);

/// <summary>Text of the agent: it grows piece by piece until <see cref="IsComplete"/>.</summary>
public sealed record AgentMessage(int Id, DateTimeOffset At, string Text, bool IsComplete) : TranscriptEntry(Id, At);

/// <summary>A tool call (tool-line decision): <see cref="Output"/> is the last 200 lines of its result, null before it.</summary>
public sealed record ToolCallEntry(int Id, DateTimeOffset At, string ToolUseId, string Name, string? Argument, ToolCallState State, string? Output)
    : TranscriptEntry(Id, At)
{
    /// <summary>What the subagent this Agent call started did, in order (fold-shape decision); empty for other tools.</summary>
    public ImmutableList<SubagentStep> Steps { get; init; } = [];

    /// <summary>
    /// True for a call that launched a background subagent or command: it runs until that ends, also across the lead's
    /// turn end (row-state, lead-command-row decisions).
    /// </summary>
    public bool Background { get; init; }

    /// <summary>True when the result had more lines than <see cref="Output"/> keeps.</summary>
    public bool IsOutputCut { get; init; }
}

/// <summary>
/// One step of a subagent under its Agent call (fold-shape decision): a tool call has <see cref="ToolUseId"/>,
/// <see cref="Name"/>, <see cref="Argument"/> and <see cref="State"/> and no <see cref="Text"/>; a text has only
/// <see cref="Text"/>.
/// </summary>
public sealed record SubagentStep(string? ToolUseId, string? Name, string? Argument, ToolCallState? State, string? Text);

/// <summary>A permission prompt and, once it is over, its outcome; <see cref="Reason"/> is the developer's reason of a denial.</summary>
public sealed record PermissionEntry(int Id, DateTimeOffset At, PermissionAsked Ask, PermissionOutcome Outcome, string? Reason)
    : TranscriptEntry(Id, At)
{
    /// <summary>The rule the developer allowed for the rest of the session with this answer (allow-for-session); null otherwise.</summary>
    public SessionRule? AllowedRule { get; init; }

    /// <summary>The developer's answers to an AskUserQuestion prompt, question text to answer text; null otherwise.</summary>
    public IReadOnlyDictionary<string, string>? Answers { get; init; }

    /// <summary>The app answered the prompt itself, not the developer (auto-answer-on-merge).</summary>
    public bool ByApp { get; init; }
}

/// <summary>claude switched the session to another permission mode (live-switch): 權限模式改為「X」.</summary>
public sealed record PermissionModeEntry(int Id, DateTimeOffset At, PermissionMode Mode) : TranscriptEntry(Id, At);

/// <summary>A turn ended; <see cref="Error"/> is claude's message when it ended with an error that is not an interrupt.</summary>
public sealed record TurnEndEntry(int Id, DateTimeOffset At, bool Interrupted, string? Error) : TranscriptEntry(Id, At);

/// <summary>
/// The app's agent ended a turn at <see cref="At"/> and nobody asked it to stop (paused-state decision). <see cref="Text"/>
/// is the last thing it said in that turn; null when it said nothing or a usage limit ended the turn.
/// </summary>
public sealed record AgentPause(DateTimeOffset At, string? Text)
{
    /// <summary>The usage limit that ended the turn; null when none did (usage-limit decision).</summary>
    public UsageLimitReached? Limit { get; init; }
}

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
    DateTimeOffset LastActivityAt)
{
    /// <summary>The session ids its claudes reported: <c>/clear</c> goes on under a new one (own-ids decision).</summary>
    public ImmutableHashSet<string> ReportedIds { get; init; } = ImmutableHashSet.Create<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The id of the last init line, the conversation a resume continues; null before one (current-id decision).</summary>
    public string? CurrentId { get; init; }

    /// <summary>The model that an init line reported last, which a resume passes on; null when none did (resume-argument).</summary>
    public string? Model { get; init; }

    /// <summary>The background subagents of its claude that still run, oldest first (stream-lines decision).</summary>
    public ImmutableList<RunningSubagent> Subagents { get; init; } = [];

    /// <summary>The background commands of its lead that still run, oldest first (separate-command-list decision).</summary>
    public ImmutableList<BackgroundCommand> Commands { get; init; } = [];

    /// <summary>The wakeups its agents planned; one that fired stays with its time in the past (track-scheduled-wakeups decision).</summary>
    public ImmutableList<PlannedWakeup> Wakeups { get; init; } = [];

    /// <summary>
    /// Every subagent at any depth and every background command of the lead, in the order they started, each with its own
    /// conversation (agent-transcripts decision).
    /// </summary>
    public ImmutableList<AgentRun> Agents { get; init; } = [];

    /// <summary>
    /// The last message, text, tool call or tool result of its own agent, not of the agents it started; null before one
    /// (quiet-source decision).
    /// </summary>
    public DateTimeOffset? LastActionAt { get; init; }

    /// <summary>True when earlier content was not read (更早的內容沒有顯示).</summary>
    public bool IsCut { get; init; }

    /// <summary>How its last turn ended, until the next message or 不用處理; null when it did not end by itself (paused-state decision).</summary>
    public AgentPause? Pause { get; init; }

    /// <summary>The usage limit that claude reported in the current turn, until that turn is over (usage-limit decision).</summary>
    public UsageLimitReached? LimitInTurn { get; init; }

    /// <summary>True once the developer answered an AskUserQuestion prompt of the current turn, until that turn is over (after-answer decision).</summary>
    public bool QuestionAnsweredInTurn { get; init; }
}

/// <summary>A wakeup that <see cref="WakeupScheduled"/> planned; a null <see cref="Id"/> is the session's one ScheduleWakeup.</summary>
public sealed record PlannedWakeup(string? Id, DateTimeOffset At, bool Repeats);

/// <summary>An event of an app session's claude (permission prompts and the session's end have their own inputs).</summary>
public sealed record ChatEventReceived(ChatEvent Event, DateTimeOffset At) : HubInput(At);

/// <summary>The developer's message reached claude.</summary>
public sealed record MessageSent(Guid SessionId, string Text, DateTimeOffset At) : HubInput(At);

/// <summary>不用處理 of an agent that stopped: this stop needs nothing; the next one counts again (paused-dismiss decision).</summary>
public sealed record AgentPauseDismissed(Guid SessionId, DateTimeOffset At) : HubInput(At);

/// <summary>
/// An earlier session of the app, read from its files, with the conversation its inputs make (history). No claude runs
/// for it: it is failed when its last claude ended on its own and the developer has not dealt with that, otherwise stopped.
/// </summary>
public sealed record SessionRestored(Guid SessionId, string? WorkspaceId, string Name, IReadOnlyList<HubInput> Inputs, DateTimeOffset At) : HubInput(At)
{
    /// <summary>The repository the session belongs to; null for the current one.</summary>
    public string? Repository { get; init; }

    /// <summary>True when the session is a chat (chat-design).</summary>
    public bool IsChat { get; init; }

    /// <summary>The folder claude runs in; null for the workspace's path.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>True when the chat was started from the workspaces page to open a new task (pending-model).</summary>
    public bool IsNewTask { get; init; }
}

/// <summary>One entry of a conversation was added or updated; no other entry changed.</summary>
public sealed record TranscriptEntryChanged(Guid SessionId, TranscriptEntry Entry, bool Added) : HubChange;

/// <summary>
/// One entry was added or updated in a conversation other than a lead's of the app: of the subagent
/// <paramref name="AgentId"/>, or of the listed session with that id. <paramref name="ListedSessionId"/> is the listed session
/// that the agent is or runs in; null for the app's own. The ids are those of <see cref="StageAgent"/>.
/// </summary>
public sealed record AgentEntryChanged(string AgentId, string? ListedSessionId, TranscriptEntry Entry, bool Added) : HubChange;

/// <summary>A message or claude started or ended a turn of the session: the state of its workspace changed with it.</summary>
public sealed record TurnChanged(Guid SessionId, bool Running) : HubChange;

/// <summary>Applies the inputs of a conversation to a snapshot.</summary>
public static class TranscriptReducer
{
    /// <summary>The longest output a tool entry keeps, in lines from its end.</summary>
    public const int MaxOutputLines = 200;

    // The tool that a subagent hands its result back with.
    private const string HandBackTool = "SubagentHandback";

    /// <summary>An input of a session the hub does not know changes nothing.</summary>
    public static (HubState State, IReadOnlyList<HubChange> Changes) Apply(HubState state, HubInput input)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(input);
        if (input is SessionRestored restored)
        {
            return Restore(state, restored);
        }

        if (input is TranscriptRead read)
        {
            return Read(state, read);
        }

        if (SessionOf(state, input) is not { } id)
        {
            return (state, []);
        }

        var before = state.Transcripts.GetValueOrDefault(id) ?? (input is AgentSessionOpened ? Empty(id, input.At) : null);
        if (before is null)
        {
            return (state, []);
        }

        var edit = new Editor(before);
        Next(edit, input);
        var running = edit.Transcript.TurnRunning;
        return (With(state, edit.Transcript), running == before.TurnRunning ? edit.Changes : [.. edit.Changes, new TurnChanged(id, running)]);
    }

    /// <summary>The one argument a tool's line shows (tool-line), or null when the app knows none for it.</summary>
    public static string? MainArgument(string toolName, JsonElement input)
    {
        var name = toolName switch
        {
            "Bash" or "PowerShell" => "command",
            "Read" or "Write" or "Edit" => "file_path",
            "Grep" or "Glob" => "pattern",
            "WebFetch" => "url",
            "Task" or "Agent" => "description",
            _ => null,
        };
        return name is not null
            && input.ValueKind == JsonValueKind.Object
            && input.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
    }

    private static Transcript Empty(Guid id, DateTimeOffset at) => new(id, [], false, false, null, at);

    private static HubState With(HubState state, Transcript transcript) =>
        state with { Transcripts = new Dictionary<Guid, Transcript>(state.Transcripts) { [transcript.SessionId] = transcript } };

    private static Guid? SessionOf(HubState state, HubInput input) => input switch
    {
        MessageSent sent => sent.SessionId,
        ChatEventReceived received => received.Event.SessionId,
        AgentSessionOpened opened => opened.SessionId,
        AgentSessionEnded ended => ended.SessionId,
        AgentPauseDismissed dismissed => dismissed.SessionId,
        AgentStoppedByDeveloper stopped => stopped.SessionId,
        PermissionRequested requested => requested.Ask.SessionId,

        // It names its request only; the request is still in the snapshot when it is resolved.
        PermissionResolved resolved => state.Permissions.FirstOrDefault(p => p.Ask.RequestId == resolved.RequestId)?.Ask.SessionId,
        RefusedPermissionDismissed dismissed => state.Refused.FirstOrDefault(p => p.Ask.RequestId == dismissed.RequestId)?.Ask.SessionId,
        _ => throw new ArgumentException($"The conversations do not know the input {input.GetType().Name}.", nameof(input)),
    };

    // The conversation of a listed session that the app did not start, by the rules of the app's own. An id that is no guid
    // is none of Claude Code's.
    private static (HubState, IReadOnlyList<HubChange>) Read(HubState state, TranscriptRead read)
    {
        if (!Guid.TryParse(read.SessionId, out var id))
        {
            return (state, []);
        }

        var part = read.Part;
        var before = part.IsFromStart ? null : state.ReadTranscripts.GetValueOrDefault(read.SessionId);
        var edit = new Editor(before ?? Empty(id, read.At) with { IsCut = part.IsCut }, read.SessionId, read.SessionId);
        foreach (var (e, at) in part.Events)
        {
            Next(edit, e, at);
            edit.Transcript = edit.Transcript with { LastActivityAt = at };
        }

        foreach (var agent in part.CutAgents)
        {
            edit.UpdateRun(r => r.ToolUseId == agent, r => r with { Conversation = r.Conversation with { IsCut = true } });
        }

        var transcripts = new Dictionary<string, Transcript>(state.ReadTranscripts, StringComparer.OrdinalIgnoreCase) { [read.SessionId] = edit.Transcript };
        return (state with { ReadTranscripts = transcripts }, edit.Changes);
    }

    // No claude runs for a restored session: whatever its last turn left open is over.
    private static (HubState, IReadOnlyList<HubChange>) Restore(HubState state, SessionRestored restored)
    {
        if (state.Sessions.Any(s => s.SessionId == restored.SessionId))
        {
            return (state, []);
        }

        var edit = new Editor(Empty(restored.SessionId, restored.At));
        foreach (var input in restored.Inputs)
        {
            Next(edit, input);
        }

        edit.Settle(processEnded: true, restored.At);
        edit.Transcript = edit.Transcript with { TurnRunning = false, QuestionAnsweredInTurn = false };
        var session = RestoredSession(restored) with { Repository = RepositoryPaths.Same(restored.Repository, state.RepositoryPath) ? null : restored.Repository };
        return (With(state, edit.Transcript) with { Sessions = [.. state.Sessions, session] }, [new AgentSessionChanged(null, session)]);
    }

    // failure-from-history: its openings, ends, dismissals, a chat's deletion, a new task's removed row and what it
    // dispatched again, by the rules they had when they happened.
    private static AgentSessionInfo RestoredSession(SessionRestored restored)
    {
        var state = HubState.Empty with
        {
            Sessions =
            [
                new(restored.SessionId, restored.WorkspaceId, restored.Name, AgentSessionState.Stopped, null, null, restored.At)
                {
                    IsChat = restored.IsChat,
                    WorkingDirectory = restored.WorkingDirectory,
                    IsNewTask = restored.IsNewTask,
                },
            ],
        };
        foreach (var input in restored.Inputs.Where(i => i is AgentSessionOpened or AgentSessionEnded or AgentFailureDismissed or ChatHidden or PendingTaskRemoved
            or TaskDispatched or ChatEventReceived { Event: TurnCompleted }))
        {
            state = InboxReducer.Apply(state, input).State;
        }

        // Opened without an end: the app went away first, and its claude with it. None is asleep: that is of the run that
        // stopped it (keep-session-settings decision).
        var session = state.Sessions[0];
        return session with { State = session.State == AgentSessionState.Running ? AgentSessionState.Stopped : session.State, IsAsleep = false };
    }

    private static void Next(Editor edit, HubInput input)
    {
        var at = input.At;
        switch (input)
        {
            case AgentSessionOpened:
                edit.Settle(processEnded: true, at);
                edit.Transcript = edit.Transcript with { TurnRunning = false, QuestionAnsweredInTurn = false, LimitInTurn = null, Subagents = [], Commands = [], Wakeups = KeptWakeups(edit) };
                break;

            case AgentSessionEnded ended:
                // The subagents and commands run inside its claude and end with it (stream-lines decision).
                edit.Settle(processEnded: true, at);
                edit.Transcript = edit.Transcript with { TurnRunning = false, QuestionAnsweredInTurn = false, Subagents = [], Commands = [], Wakeups = KeptWakeups(edit) };
                if (ended.IsIdle)
                {
                    // No activity: its place in every list stays (asleep-is-not-an-end decision).
                    return;
                }

                if (!ended.Stopped)
                {
                    edit.Add(id => new SessionFailedEntry(id, at, ended.ExitCode, ended.StdErrTail));
                }

                break;

            case MessageSent sent:
                edit.Add(id => new DeveloperMessage(id, at, sent.Text));
                edit.Transcript = edit.Transcript with { TurnRunning = true, Pause = null, LastActionAt = at };
                break;

            case PermissionRequested requested:
                edit.Add(id => new PermissionEntry(id, at, requested.Ask, PermissionOutcome.Waiting, null));
                break;

            case PermissionResolved resolved:
                edit.Update<PermissionEntry>(
                    p => p.Outcome == PermissionOutcome.Waiting && p.Ask.RequestId == resolved.RequestId,
                    p => p with
                    {
                        Outcome = resolved.LeavesACard(p.Ask) ? PermissionOutcome.Refused
                            : resolved.Answer is not { } answer ? PermissionOutcome.Withdrawn
                            : answer.Allow ? PermissionOutcome.Allowed
                            : PermissionOutcome.Denied,
                        Reason = resolved.Answer is { Allow: false } denial ? denial.Message : null,
                        AllowedRule = resolved.Answer is { Allow: true } allow ? allow.Rule : null,
                        Answers = resolved.Answer is { Allow: true } answered ? answered.Answers : null,
                        ByApp = resolved.Answer is { ByApp: true },
                    });
                if (resolved.Answer is { Allow: true, Answers: not null })
                {
                    edit.Transcript = edit.Transcript with { QuestionAnsweredInTurn = true };
                }

                break;

            case RefusedPermissionDismissed dismissed:
                edit.Update<PermissionEntry>(
                    p => p.Outcome == PermissionOutcome.Refused && p.Ask.RequestId == dismissed.RequestId,
                    p => p with { Outcome = PermissionOutcome.Withdrawn });
                return;

            case ChatEventReceived { Event: SessionStarted }:
                // The process runs; claude has not said anything yet.
                return;

            case ChatEventReceived { Event: WorktreeEntered }:
                // It links a chat (link-on-enter); its tool result is the conversation's entry.
                return;

            case AgentFailureDismissed or ChatHidden or PendingTaskRemoved or TaskDispatched:
                // It is about the session: nothing happened in its conversation, which keeps the failure line.
                return;

            case AgentStoppedByDeveloper stopped:
                edit.StopByDeveloper(stopped.ToolUseId, at);
                break;

            case AgentPauseDismissed:
                edit.Transcript = edit.Transcript with { Pause = null };
                return;

            case ChatEventReceived { Event: PermissionModeChanged changed }:
                // The app switched the mode: claude has not answered anything, so there is still nothing to resume.
                edit.Add(id => new PermissionModeEntry(id, at, changed.Mode));
                break;

            case ChatEventReceived { Event: SubagentsChanged changed }:
                // Not a turn and nothing to resume: only who still runs in the background.
                edit.Transcript = edit.Transcript with { Subagents = [.. changed.Running.OrderBy(r => r.StartedAt ?? DateTimeOffset.MaxValue)] };
                foreach (var running in changed.Running)
                {
                    edit.UpdateRun(
                        r => r.TaskId == running.Id && r.End is null && r.WaitsFor != running.WaitsFor,
                        r => r with { WaitsFor = running.WaitsFor, WaitsSince = running.WaitsFor is null ? null : r.WaitsSince ?? at });
                }

                break;

            case ChatEventReceived { Event: BackgroundCommandsChanged changed }:
                edit.Transcript = edit.Transcript with { Commands = [.. changed.Running.OrderBy(r => r.StartedAt ?? DateTimeOffset.MaxValue)] };
                break;

            case ChatEventReceived { Event: WakeupScheduled planned }:
                edit.Transcript = edit.Transcript with { Wakeups = [.. edit.Transcript.Wakeups.Where(w => w.Id != planned.Id), new(planned.Id, planned.At, planned.Repeats)] };
                break;

            case ChatEventReceived { Event: WakeupCancelled cancelled }:
                edit.Transcript = edit.Transcript with { Wakeups = edit.Transcript.Wakeups.RemoveAll(w => w.Id == cancelled.Id) };
                break;

            case ChatEventReceived received:
                edit.Transcript = edit.Transcript with { HasConversation = true };
                Next(edit, received.Event, at);
                break;
        }

        edit.Transcript = edit.Transcript with { LastActivityAt = at };
    }

    // A ScheduleWakeup is lost with its claude; a resumed one has the cron jobs again (track-scheduled-wakeups decision).
    private static ImmutableList<PlannedWakeup> KeptWakeups(Editor edit) => edit.Transcript.Wakeups.RemoveAll(w => w.Id is null);

    private static void Next(Editor edit, ChatEvent e, DateTimeOffset at)
    {
        // What a subagent does is in its own conversation, never in the lead's (agent-transcripts decision).
        if (ParentOf(e) is { } parent)
        {
            edit.UpdateSteps(parent, steps => NextSteps(steps, e));
            edit.InRun(parent, run => Say(run, e, at));
        }
        else
        {
            Say(edit, e, at);
        }

        FollowAgents(edit, e, at);
        switch (e)
        {
            case SessionInitialized init:
                edit.Transcript = edit.Transcript with
                {
                    TurnRunning = true,
                    ReportedIds = edit.Transcript.ReportedIds.Add(init.ReportedSessionId),
                    CurrentId = string.IsNullOrEmpty(init.ReportedSessionId) ? edit.Transcript.CurrentId : init.ReportedSessionId,
                    Model = string.IsNullOrEmpty(init.Model) ? edit.Transcript.Model : init.Model,
                };
                break;

            case UsageLimitReached limit:
                edit.Transcript = edit.Transcript with { LimitInTurn = limit };
                break;

            case TurnCompleted turn:
                edit.Settle(processEnded: false, at);

                // A turn that only handled a subagent's notification has nothing to show (empty-turn decision).
                if (!turn.Empty)
                {
                    edit.Add(id => new TurnEndEntry(id, at, turn.Interrupted, turn.IsError && !turn.Interrupted ? turn.Result ?? turn.Subtype : null));
                    edit.Transcript = edit.Transcript with { Pause = turn.Interrupted ? null : PauseOf(edit.Transcript, turn, at), LimitInTurn = null };
                }

                edit.Transcript = edit.Transcript with { TurnRunning = false, QuestionAnsweredInTurn = false, LastTotalCostUsd = turn.TotalCostUsd };
                break;
        }
    }

    // What one agent says and does, in its conversation: the same rules for a lead, a subagent and a role.
    private static void Say(Editor edit, ChatEvent e, DateTimeOffset at)
    {
        switch (e)
        {
            // The call that started the subagent gave its brief already.
            case UserText { ParentToolUseId: not null } brief when edit.Transcript.Entries is [DeveloperMessage only] && only.Text.Trim() == brief.Text.Trim():
                return;

            case UserText told:
                edit.Add(id => new DeveloperMessage(id, at, told.Text));
                break;

            case TextDelta delta:
                if (!edit.Update<AgentMessage>(m => !m.IsComplete, m => m with { Text = m.Text + delta.Text }))
                {
                    edit.Add(id => new AgentMessage(id, at, delta.Text, false));
                }

                break;

            // Only the text of the app's lead comes in pieces.
            case AssistantText full:
                if (!edit.IsLead || !edit.Update<AgentMessage>(m => !m.IsComplete, m => m with { Text = full.Text, IsComplete = true }))
                {
                    edit.Add(id => new AgentMessage(id, at, full.Text, true));
                }

                break;

            // Its result is the last thing it says (real-agent-texts decision).
            case ToolCalled { ToolName: HandBackTool } handedBack when ClaudeLine.StringOf(handedBack.Input, "message") is { } message && !string.IsNullOrWhiteSpace(message):
                edit.Add(id => new AgentMessage(id, at, message, true));
                break;

            case ToolCalled called:
                edit.Add(id => new ToolCallEntry(
                    id, at, called.ToolUseId, called.ToolName, MainArgument(called.ToolName, called.Input), ToolCallState.Running, null));
                break;

            case ToolResult result:
                edit.Update<ToolCallEntry>(
                    t => t.ToolUseId == result.ToolUseId,
                    t =>
                    {
                        var output = LastLines(result.Content);
                        var kept = t with { Output = output, IsOutputCut = output.Length < result.Content.Length };
                        return result.Background
                            ? kept with { Background = true }
                            : kept with { State = result.IsError ? ToolCallState.Failed : ToolCallState.Done };
                    });
                break;

            case SubagentEnded ended:
                edit.EndCall(ended.ToolUseId, ended.Status);
                return;

            default:
                return;
        }

        edit.Transcript = edit.Transcript with { LastActionAt = at };
    }

    // Which agents there are, at any depth, and which of them still run.
    private static void FollowAgents(Editor edit, ChatEvent e, DateTimeOffset at)
    {
        switch (e)
        {
            case ToolCalled { ToolName: "Agent" or "Task" } called when !edit.Transcript.Agents.Exists(r => r.ToolUseId == called.ToolUseId):
                var conversation = Empty(called.SessionId, at);
                if (ClaudeLine.StringOf(called.Input, "prompt") is { Length: > 0 } prompt)
                {
                    conversation = conversation with { Entries = [new DeveloperMessage(1, at, prompt)] };
                }

                edit.AddRun(new AgentRun(
                    called.ToolUseId,
                    false,
                    ClaudeLine.StringOf(called.Input, "subagent_type") is { Length: > 0 } type ? type : "general-purpose",
                    AgentRun.TaskOf(ClaudeLine.StringOf(called.Input, "description")),
                    called.ParentToolUseId,
                    at,
                    conversation));
                break;

            case ToolResult { OutputPath: { } path } launched:
                edit.UpdateRun(r => r.ToolUseId == launched.ToolUseId, r => r with { OutputPath = path });
                break;

            case ToolResult { Background: true } launched:
                edit.UpdateRun(r => r.ToolUseId == launched.ToolUseId, r => r with { IsBackground = true });
                break;

            case ToolResult result:
                edit.EndRun(
                    r => r.ToolUseId == result.ToolUseId && !r.IsCommand,
                    !result.IsError ? AgentRunEnd.Done : edit.IsAboveStopped(result.ToolUseId) ? AgentRunEnd.Stopped : AgentRunEnd.Failed,
                    at);
                break;

            // claude woke one that ended its turn: whoever waited for it goes on already, so it is in the background now.
            case AgentTaskStarted started when edit.UpdateRun(
                r => r.TaskId == started.TaskId,
                r => r with { End = null, EndedAt = null, WaitsFor = null, WaitsSince = null, IsBackground = true, WokenAt = at }):
                break;

            case AgentTaskStarted started when edit.UpdateRun(r => r.ToolUseId == started.ToolUseId, r => r with { TaskId = started.TaskId }):
                break;

            case AgentTaskStarted started:
                edit.AddRun(new AgentRun(started.ToolUseId, started.IsCommand, started.Name, AgentRun.TaskOf(started.Description), null, at, Empty(started.SessionId, at))
                {
                    TaskId = started.TaskId,
                    IsBackground = started.IsCommand,
                });
                break;

            case AgentTaskEnded ended:
                edit.EndRun(r => r.TaskId == ended.TaskId, EndOf(ended.Status), at);
                if (EndOf(ended.Status) == AgentRunEnd.Stopped)
                {
                    // The result of its call came first, and calls that an error.
                    edit.ChangeEnd(r => r.TaskId == ended.TaskId && r.End == AgentRunEnd.Failed, AgentRunEnd.Stopped);
                }

                break;

            // Of one with a task id its AgentTaskEnded counts: here only the row that it waited on may be over.
            case SubagentEnded ended:
                edit.EndRun(r => r.ToolUseId == ended.ToolUseId && r.TaskId is null, EndOf(ended.Status), at);
                break;
        }
    }

    private static AgentRunEnd EndOf(string status) => status switch
    {
        "completed" => AgentRunEnd.Done,
        "failed" => AgentRunEnd.Failed,
        _ => AgentRunEnd.Stopped,
    };

    // claude may go on after a limit, on extra usage: only a turn that ended with an error was ended by it.
    private static AgentPause PauseOf(Transcript transcript, TurnCompleted turn, DateTimeOffset at)
    {
        if (turn.IsError && transcript.LimitInTurn is { } limit)
        {
            return new AgentPause(at, null) { Limit = limit };
        }

        if (turn.IsError && !string.IsNullOrWhiteSpace(turn.Result))
        {
            return new AgentPause(at, turn.Result);
        }

        // What it said before the developer's last message was not about that.
        var last = transcript.Entries.FindLastIndex(e => e is DeveloperMessage || (e is AgentMessage said && !string.IsNullOrWhiteSpace(said.Text)));
        return new AgentPause(at, last < 0 ? null : (transcript.Entries[last] as AgentMessage)?.Text);
    }

    private static string? ParentOf(ChatEvent e) => e switch
    {
        AssistantText text => text.ParentToolUseId,
        ToolCalled called => called.ParentToolUseId,
        ToolResult result => result.ParentToolUseId,
        UserText told => told.ParentToolUseId,
        _ => null,
    };

    // The steps after one event of the subagent; the same list when the event changes none (a result of an unknown call).
    private static ImmutableList<SubagentStep> NextSteps(ImmutableList<SubagentStep> steps, ChatEvent e)
    {
        switch (e)
        {
            case ToolCalled called:
                return steps.Add(new SubagentStep(
                    called.ToolUseId, called.ToolName, MainArgument(called.ToolName, called.Input), ToolCallState.Running, null));
            case ToolResult result:
                var at = steps.FindLastIndex(s => s.ToolUseId == result.ToolUseId);
                return at < 0 ? steps : steps.SetItem(at, steps[at] with { State = result.IsError ? ToolCallState.Failed : ToolCallState.Done });
            case AssistantText text:
                return steps.Add(new SubagentStep(null, null, null, null, text.Text));
            default:
                return steps;
        }
    }

    private static string LastLines(string text)
    {
        var start = text.Length;
        for (var lines = 0; lines < MaxOutputLines; lines++)
        {
            start = start == 0 ? -1 : text.LastIndexOf('\n', start - 1);
            if (start < 0)
            {
                return text;
            }
        }

        return text[(start + 1)..];
    }

    // One input's edit of a transcript, with the change of each entry it touched. Entries are never removed, so an
    // entry's place gives its id. agentId is null for the conversation of the app's lead (AgentEntryChanged has the ids).
    private sealed class Editor(Transcript transcript, string? agentId = null, string? listedSessionId = null)
    {
        private readonly List<HubChange> _changes = [];

        public Transcript Transcript { get; set; } = transcript;

        public IReadOnlyList<HubChange> Changes => _changes;

        public bool IsLead => agentId is null;

        public void Add(Func<int, TranscriptEntry> create)
        {
            var entry = create(Transcript.Entries.Count + 1);
            Transcript = Transcript with { Entries = Transcript.Entries.Add(entry) };
            Changed(entry, added: true);
        }

        /// <summary>Updates the last entry that matches; false when none does.</summary>
        public bool Update<T>(Func<T, bool> matches, Func<T, T> update)
            where T : TranscriptEntry
        {
            var at = Transcript.Entries.FindLastIndex(e => e is T entry && matches(entry));
            if (at < 0)
            {
                return false;
            }

            Replace(at, update((T)Transcript.Entries[at]));
            return true;
        }

        public void AddRun(AgentRun run) => Transcript = Transcript with { Agents = Transcript.Agents.Add(run) };

        /// <summary>Updates the last run that matches; false when none does.</summary>
        public bool UpdateRun(Predicate<AgentRun> matches, Func<AgentRun, AgentRun> update)
        {
            var at = Transcript.Agents.FindLastIndex(matches);
            if (at < 0)
            {
                return false;
            }

            Transcript = Transcript with { Agents = Transcript.Agents.SetItem(at, update(Transcript.Agents[at])) };
            return true;
        }

        /// <summary>Edits the conversation of the run that the call started; nothing happens when there is none.</summary>
        public void InRun(string toolUseId, Action<Editor> edit) =>
            UpdateRun(r => r.ToolUseId == toolUseId, r => Edited(r, edit));

        /// <summary>Ends the last run that matches and still runs, and its row in the conversation of the agent that started it.</summary>
        public void EndRun(Predicate<AgentRun> matches, AgentRunEnd end, DateTimeOffset at)
        {
            if (Transcript.Agents.FindLast(r => r.End is null && matches(r)) is not { } run)
            {
                return;
            }

            UpdateRun(r => r.ToolUseId == run.ToolUseId, r => Edited(r, c => c.Settle(processEnded: false, at)) with { End = end, EndedAt = at, WaitsFor = null, WaitsSince = null });

            // claude says it of the lead's own calls (SubagentEnded), not of a subagent's.
            if (run is { Parent: { } parent, IsBackground: true })
            {
                InRun(parent, c => c.EndCall(run.ToolUseId, end == AgentRunEnd.Done ? "completed" : "stopped"));
            }
        }

        /// <summary>
        /// The developer stopped the run in the app. claude may have said before that it was stopped; one that ended by
        /// itself in the meantime keeps its end.
        /// </summary>
        public void StopByDeveloper(string toolUseId, DateTimeOffset at)
        {
            EndRun(r => r.ToolUseId == toolUseId, AgentRunEnd.Stopped, at);
            ChangeEnd(r => r.ToolUseId == toolUseId && r.End == AgentRunEnd.Stopped, AgentRunEnd.StoppedByDeveloper);
        }

        /// <summary>Says otherwise how the last run that matches ended; nothing happens when none does.</summary>
        public void ChangeEnd(Predicate<AgentRun> matches, AgentRunEnd end)
        {
            if (Transcript.Agents.FindLast(matches) is not { } run)
            {
                return;
            }

            UpdateRun(r => r.ToolUseId == run.ToolUseId, r => r with { End = end });

            // The row says how it ended, so it changed too.
            if (run.Parent is { } parent)
            {
                InRun(parent, c => c.Update<ToolCallEntry>(t => t.ToolUseId == run.ToolUseId, t => t));
            }
            else
            {
                Update<ToolCallEntry>(t => t.ToolUseId == run.ToolUseId, t => t);
            }
        }

        /// <summary>True when the agent that started this one was stopped.</summary>
        public bool IsAboveStopped(string toolUseId) =>
            Transcript.Agents.Find(r => r.ToolUseId == toolUseId)?.Parent is { } parent
            && Transcript.Agents.Find(r => r.ToolUseId == parent)?.End is AgentRunEnd.Stopped or AgentRunEnd.StoppedByDeveloper;

        /// <summary>Ends the row of a call that ran in the background.</summary>
        /// <remarks>Only completed is a finished subagent or command; stopped or killed did not do its work (row-stopped decision).</remarks>
        public void EndCall(string toolUseId, string status) => Update<ToolCallEntry>(
            t => t.ToolUseId == toolUseId,
            t => t with { State = status == "completed" ? ToolCallState.Done : ToolCallState.Failed });

        private AgentRun Edited(AgentRun run, Action<Editor> edit)
        {
            var editor = new Editor(run.Conversation, run.ToolUseId, listedSessionId);
            edit(editor);
            _changes.AddRange(editor.Changes);
            return run with { Conversation = editor.Transcript };
        }

        /// <summary>
        /// Changes the steps of the Agent call <paramref name="parent"/>; nothing changes when the transcript has no such
        /// call or the steps stay the same list.
        /// </summary>
        public void UpdateSteps(string parent, Func<ImmutableList<SubagentStep>, ImmutableList<SubagentStep>> update)
        {
            if (!IsLead)
            {
                return;
            }

            var at = Transcript.Entries.FindLastIndex(e => e is ToolCallEntry t && t.ToolUseId == parent);
            if (at < 0)
            {
                return;
            }

            var tool = (ToolCallEntry)Transcript.Entries[at];
            var steps = update(tool.Steps);
            if (!ReferenceEquals(steps, tool.Steps))
            {
                Replace(at, tool with { Steps = steps });
            }
        }

        /// <summary>
        /// Closes what the turn that just ended left open: its growing text, tool calls whose result never came (an
        /// interrupt), and, when claude itself is gone, its prompts.
        /// </summary>
        public void Settle(bool processEnded, DateTimeOffset at)
        {
            SettleRuns(processEnded, at);

            // A turn's end closed what came before it, except a prompt that still waits for an answer.
            for (var i = Transcript.Entries.Count - 1; i >= 0 && (processEnded || Transcript.Entries[i] is not TurnEndEntry); i--)
            {
                switch (Transcript.Entries[i])
                {
                    case AgentMessage { IsComplete: false } text:
                        Replace(i, text with { IsComplete = true });
                        break;
                    case ToolCallEntry tool when (tool.State == ToolCallState.Running && (processEnded || !tool.Background)) || (processEnded && tool.Steps.Exists(IsRunning)):
                        // A background subagent or command outlives the lead's turn: only the end of claude ends its row and steps.
                        Replace(i, tool with
                        {
                            State = tool.State == ToolCallState.Running ? ToolCallState.Failed : tool.State,
                            Steps = processEnded ? tool.Steps.ConvertAll(s => IsRunning(s) ? s with { State = ToolCallState.Failed } : s) : tool.Steps,
                        });
                        break;
                    case PermissionEntry { Outcome: PermissionOutcome.Waiting or PermissionOutcome.Refused } prompt when processEnded:
                        Replace(i, prompt with { Outcome = PermissionOutcome.Withdrawn });
                        break;
                }
            }
        }

        // Every subagent and command ends with claude; with the lead's turn end those that it waited for, and the ones they
        // waited for themselves. A run comes after the one that started it.
        private void SettleRuns(bool processEnded, DateTimeOffset at)
        {
            foreach (var run in Transcript.Agents)
            {
                if (run.End is null && (processEnded || (!run.IsBackground && Transcript.Agents.Find(r => r.ToolUseId == run.Parent) is null or { End: not null })))
                {
                    EndRun(r => r.ToolUseId == run.ToolUseId, AgentRunEnd.Stopped, at);
                }

                if (processEnded)
                {
                    InRun(run.ToolUseId, c => c.Settle(processEnded, at));
                }
            }
        }

        private static bool IsRunning(SubagentStep step) => step.State == ToolCallState.Running;

        private void Replace(int at, TranscriptEntry entry)
        {
            Transcript = Transcript with { Entries = Transcript.Entries.SetItem(at, entry) };
            Changed(entry, added: false);
        }

        private void Changed(TranscriptEntry entry, bool added) => _changes.Add(agentId is null
            ? new TranscriptEntryChanged(Transcript.SessionId, entry, added)
            : new AgentEntryChanged(agentId, listedSessionId, entry, added));
    }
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

/// <summary>What a terminal's agent does in a workspace; <see cref="At"/> is when it was last active, null when the list does not say.</summary>
public sealed record TerminalAgent(AgentActivity Activity, DateTimeOffset? At);

/// <summary>An agent that already works in a workspace beside the one the next message would start (visiting-agent-link).</summary>
public enum OtherAgent
{
    None,
    Terminal,

    /// <summary>The app's chat of another workspace.</summary>
    AppChat,
}

/// <summary>Reads the app's sessions out of a snapshot: one rule for the panel, the sessions page and <see cref="WorkspaceStatus"/>.</summary>
public static class WorkspaceSessions
{
    /// <summary>The app's session of the workspace: the one that opened or ended last; null when there is none.</summary>
    public static AgentSessionInfo? Find(HubState state, string workspaceId)
    {
        ArgumentNullException.ThrowIfNull(state);
        AgentSessionInfo? latest = null;
        foreach (var session in state.Sessions)
        {
            if (IsOf(state, session, workspaceId) && (latest is null || session.At >= latest.At))
            {
                latest = session;
            }
        }

        return latest;
    }

    /// <summary>
    /// True when the session belongs to a workspace that has ended: the list of its repository was read and does not have
    /// it. Of another repository's session this snapshot cannot tell.
    /// </summary>
    public static bool IsOfEnded(HubState state, AgentSessionInfo session)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(session);
        return session.WorkspaceId is { } id && state.Loaded && state.Owns(session)
            && !state.Workspaces.Any(w => string.Equals(w.Id, id, StringComparison.Ordinal));
    }

    public static SessionActivity ActivityOf(HubState state, string workspaceId) =>
        Find(state, workspaceId) is { } session ? ActivityOf(state, session) : SessionActivity.None;

    /// <summary>When the session's agent was last active.</summary>
    public static DateTimeOffset LastActivityAt(HubState state, AgentSessionInfo session)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(session);
        return state.Transcripts.GetValueOrDefault(session.SessionId)?.LastActivityAt ?? session.At;
    }

    /// <summary>
    /// What a terminal's agent does in the workspace; null when the list shows none. The sessions that are not the app's
    /// are the terminal's (by-session), merged as the CLI does it; an app's chat of another workspace that came here is not
    /// one of them (visiting-agent-label). A CLI that does not name them leaves only the time to tell whose the one state
    /// is (who-wrote-the-list).
    /// </summary>
    public static TerminalAgent? TerminalAgentOf(HubState state, WorkspaceInfo workspace)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(workspace);
        if (workspace.Sessions is not { } sessions)
        {
            return IsListOfTerminal(state, workspace) ? new(workspace.Activity, workspace.ActivityUpdatedAt) : null;
        }

        var terminals = sessions.Where(s => IsTerminals(state, workspace.Id, s)).ToList();
        if (terminals.Count == 0)
        {
            return null;
        }

        var activities = terminals.Select(s => (Activity: ActivityOf(state, s), s.UpdatedAt)).ToList();
        var activity = activities.Exists(s => s.Activity == AgentActivity.Waiting) ? AgentActivity.Waiting
            : activities.Exists(s => s.Activity == AgentActivity.Running) ? AgentActivity.Running
            : AgentActivity.Idle;
        return new(activity, activities.Where(s => s.Activity == activity).Max(s => s.UpdatedAt));
    }

    /// <summary>What a listed session is doing: idle once the app stopped it, whatever its state still says (stopped-role-state decision).</summary>
    public static AgentActivity ActivityOf(HubState state, ListedSession listed) =>
        StoppedAt(state, listed) is null ? listed.Activity : AgentActivity.Idle;

    /// <summary>When the app stopped the listed session; null when it did not, or when its state was written after that.</summary>
    public static DateTimeOffset? StoppedAt(HubState state, ListedSession listed)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(listed);
        return listed.Id is { } id && state.StoppedSessions.TryGetValue(id, out var at) && !(listed.UpdatedAt > at) ? at : null;
    }

    /// <summary>
    /// True when the next message may start a second agent beside a terminal's (terminal-also-running,
    /// second-agent-warning); never while the app's agent works or waits (warning-at-work). For a stopped session any
    /// activity of the list counts, also one that <see cref="TerminalAgentOf"/> takes for the app's own: that one only
    /// chooses what to show, while here a missing warning means two agents in the same files and a needless one costs a
    /// click. What an app's chat of another workspace wrote is not a terminal's in either case.
    /// </summary>
    public static bool IsTerminalAgentActive(HubState state, string workspaceId) =>
        state.Workspaces.FirstOrDefault(w => string.Equals(w.Id, workspaceId, StringComparison.Ordinal)) is { } workspace
        && ActivityOf(state, workspaceId) is not (SessionActivity.Working or SessionActivity.Waiting)
        && (Find(state, workspaceId) is { State: AgentSessionState.Stopped, IsAsleep: false }
            ? workspace.Sessions?.Where(s => ChatFromElsewhere(state, workspaceId, s) is null).Select(s => ActivityOf(state, s)).DefaultIfEmpty().Max() ?? workspace.Activity
            : TerminalAgentOf(state, workspace)?.Activity ?? AgentActivity.Idle) != AgentActivity.Idle;

    /// <summary>
    /// The app's chat of another workspace that came to this one last and is still here (visiting-agent-label); null when
    /// there is none. One that a terminal resumed is the terminal's.
    /// </summary>
    /// <remarks>The sforge hooks write only where the chat is: what it left in another workspace is older and stays as it was.</remarks>
    public static AgentSessionInfo? VisitorOf(HubState state, WorkspaceInfo workspace)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(workspace);
        foreach (var listed in (workspace.Sessions ?? Enumerable.Empty<ListedSession>()).OrderByDescending(s => s.UpdatedAt))
        {
            if (ChatFromElsewhere(state, workspace.Id, listed) is { } chat
                && !state.Workspaces.Any(w => w.Sessions?.Any(s => s.Id is { } id && s.UpdatedAt > listed.UpdatedAt && IsIdOf(state, chat, id)) == true))
            {
                return chat;
            }
        }

        return null;
    }

    /// <summary>Whose agent already works in the workspace when the next message would start a second one (visiting-agent-link).</summary>
    /// <remarks>None while the workspace's own agent works or waits: the message reaches that one (warning-at-work).</remarks>
    public static OtherAgent OtherAgentActiveIn(HubState state, string workspaceId) =>
        IsTerminalAgentActive(state, workspaceId) ? OtherAgent.Terminal
        : ActivityOf(state, workspaceId) is not (SessionActivity.Working or SessionActivity.Waiting)
            && state.Workspaces.FirstOrDefault(w => string.Equals(w.Id, workspaceId, StringComparison.Ordinal)) is { } workspace
            && VisitorOf(state, workspace) is { } visitor
            && TurnActivityOf(state, visitor) is SessionActivity.Working or SessionActivity.Waiting ? OtherAgent.AppChat
        : OtherAgent.None;

    /// <summary>
    /// What the session's agent is doing; a chat without a workspace has no other state (chat-page-layout). An idle agent
    /// whose background subagents or commands still run is working (other-screens, endless-command decisions).
    /// </summary>
    public static SessionActivity ActivityOf(HubState state, AgentSessionInfo session)
    {
        var turn = TurnActivityOf(state, session);
        return turn is SessionActivity.Idle && state.Transcripts.GetValueOrDefault(session.SessionId) is { Subagents.Count: > 0 } or { Commands.Count: > 0 }
            ? SessionActivity.Working
            : turn;
    }

    /// <summary>
    /// What the session's agent itself is doing, without its background subagents and commands: the composer and the stop
    /// button follow it, because a message reaches an agent that waits for them (other-screens decision).
    /// </summary>
    public static SessionActivity TurnActivityOf(HubState state, AgentSessionInfo session)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(session);
        return session.State == AgentSessionState.Failed ? SessionActivity.Failed
        : state.Permissions.Any(p => p.Ask.SessionId == session.SessionId) ? SessionActivity.Waiting
        : state.Transcripts.GetValueOrDefault(session.SessionId)?.TurnRunning == true ? SessionActivity.Working
        : SessionActivity.Idle;
    }

    /// <summary>
    /// Since when the session's running claude has nothing left to do; null while it must not be stopped: it works, waits
    /// for an answer, keeps a refused card or a repeating wakeup, or has no conversation to resume (idle-means-nothing-pending
    /// decision). A one-time wakeup counts as activity at its time, so the answer may be in the future.
    /// </summary>
    public static DateTimeOffset? IdleSince(HubState state, AgentSessionInfo session)
    {
        if (ActivityOf(state, session) is not SessionActivity.Idle
            || session.State != AgentSessionState.Running
            || state.Transcripts.GetValueOrDefault(session.SessionId) is not { HasConversation: true } transcript
            || state.Refused.Any(p => p.Ask.SessionId == session.SessionId)
            || transcript.Wakeups.Exists(w => w.Repeats))
        {
            return null;
        }

        return transcript.Wakeups.Select(w => w.At).Append(transcript.LastActivityAt).Append(session.At).Max();
    }

    /// <summary>
    /// True while the app's agent of the workspace waits on a question, or works on in the turn the developer answered one
    /// in: its Open entries are not asked a second time (hide-style, after-answer decisions).
    /// </summary>
    public static bool AsksInTurn(HubState state, string workspaceId)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Sessions.Any(s => IsOf(state, s, workspaceId)
            && (state.Transcripts.GetValueOrDefault(s.SessionId)?.QuestionAnsweredInTurn == true
                || state.Permissions.Any(p => p.Ask.SessionId == s.SessionId && p.Ask.Questions is not null)));
    }

    /// <summary>
    /// The running subagents of the workspace's terminal sessions (the ones <see cref="TerminalAgentOf"/> counts), oldest
    /// first; empty when the list does not name its sessions (terminal-sessions decision).
    /// </summary>
    public static IReadOnlyList<RunningSubagent> TerminalSubagentsOf(HubState state, WorkspaceInfo workspace)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(workspace);
        return workspace.Sessions is not { } sessions
            ? []
            : [.. sessions.Where(s => !string.IsNullOrEmpty(s.Id) && IsTerminals(state, workspace.Id, s) && StoppedAt(state, s) is null)
                .SelectMany(s => state.TerminalSubagents.GetValueOrDefault(s.Id!) ?? [])
                .OrderBy(r => r.StartedAt ?? DateTimeOffset.MaxValue)];
    }

    // Not an id of the app's sessions, or one of them that a terminal resumed (resumed-in-a-terminal). A chat of the app
    // that came here from another workspace is VisitorOf's, also after it went on (visiting-agent-label).
    internal static bool IsTerminals(HubState state, string workspaceId, ListedSession listed) =>
        string.IsNullOrEmpty(listed.Id)
        || (state.Sessions.FirstOrDefault(s => IsOf(state, s, workspaceId) && IsIdOf(state, s, listed.Id)) is { } own
            ? IsResumedInTerminal(state, own, listed)
            : ChatFromElsewhere(state, workspaceId, listed) is null);

    // The app's session of another workspace of this repository that the entry names; null when a terminal resumed it.
    private static AgentSessionInfo? ChatFromElsewhere(HubState state, string workspaceId, ListedSession listed) =>
        !string.IsNullOrEmpty(listed.Id)
        && state.Sessions.FirstOrDefault(s => s.WorkspaceId is { } home && home != workspaceId && state.Owns(s) && IsIdOf(state, s, listed.Id)) is { } chat
        && !IsResumedInTerminal(state, chat, listed)
            ? chat
            : null;

    private static bool IsResumedInTerminal(HubState state, AgentSessionInfo session, ListedSession listed) =>
        listed.Activity != AgentActivity.Idle && IsAfter(state, session, listed.UpdatedAt);

    /// <summary>True when the session is of that workspace of the current repository.</summary>
    internal static bool IsOf(HubState state, AgentSessionInfo session, string workspaceId) =>
        string.Equals(session.WorkspaceId, workspaceId, StringComparison.Ordinal) && state.Owns(session);

    /// <summary>True when <paramref name="id"/> is the session's own id or one its claudes reported.</summary>
    internal static bool IsIdOf(HubState state, AgentSessionInfo session, string id) =>
        string.Equals(session.SessionId.ToString(), id, StringComparison.OrdinalIgnoreCase)
        || state.Transcripts.GetValueOrDefault(session.SessionId)?.ReportedIds.Contains(id) == true;

    // True when a terminal's agent wrote the one state that the list has per workspace.
    private static bool IsListOfTerminal(HubState state, WorkspaceInfo workspace) =>
        Find(state, workspace.Id) is not { } session || IsAfter(state, session, workspace.ActivityUpdatedAt);

    /// <summary>
    /// True when a state written at <paramref name="updatedAt"/> is not the app's agent's. The sforge hooks write it for
    /// the app's claude too: one that is not newer than the app's agent is what that left behind (neither an interrupt
    /// nor the end of claude resets it), and nobody can tell while the app's agent is at work.
    /// </summary>
    private static bool IsAfter(HubState state, AgentSessionInfo session, DateTimeOffset? updatedAt)
    {
        if (ActivityOf(state, session) is SessionActivity.Working or SessionActivity.Waiting || updatedAt is not { } updated)
        {
            return false;
        }

        // At the same instant only a stopped session's state is a terminal's: a claude that failed may have written it last.
        var last = LastActivityAt(state, session);
        return updated > last || (updated == last && session is { State: AgentSessionState.Stopped, IsAsleep: false });
    }
}
