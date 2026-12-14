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

/// <summary>
/// An earlier session of the app, read from its files, with the conversation its inputs make (history). No claude runs
/// for it: it is failed when its last claude ended on its own and the developer has not dealt with that, otherwise stopped.
/// </summary>
public sealed record SessionRestored(Guid SessionId, string WorkspaceId, string Name, IReadOnlyList<HubInput> Inputs, DateTimeOffset At) : HubInput(At);

/// <summary>One entry of a conversation was added or updated; no other entry changed.</summary>
public sealed record TranscriptEntryChanged(Guid SessionId, TranscriptEntry Entry, bool Added) : HubChange;

/// <summary>A message or claude started or ended a turn of the session: the state of its workspace changed with it.</summary>
public sealed record TurnChanged(Guid SessionId, bool Running) : HubChange;

/// <summary>Applies the inputs of a conversation to a snapshot.</summary>
public static class TranscriptReducer
{
    /// <summary>The longest output a tool entry keeps, in lines from its end.</summary>
    public const int MaxOutputLines = 200;

    /// <summary>An input of a session the hub does not know changes nothing.</summary>
    public static (HubState State, IReadOnlyList<HubChange> Changes) Apply(HubState state, HubInput input)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(input);
        if (input is SessionRestored restored)
        {
            return Restore(state, restored);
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
        PermissionRequested requested => requested.Ask.SessionId,

        // It names its request only; the request is still in the snapshot when it is resolved.
        PermissionResolved resolved => state.Permissions.FirstOrDefault(p => p.Ask.RequestId == resolved.RequestId)?.Ask.SessionId,
        _ => throw new ArgumentException($"The conversations do not know the input {input.GetType().Name}.", nameof(input)),
    };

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

        edit.Settle(processEnded: true);
        edit.Transcript = edit.Transcript with { TurnRunning = false };
        var session = RestoredSession(restored);
        return (With(state, edit.Transcript) with { Sessions = [.. state.Sessions, session] }, [new AgentSessionChanged(null, session)]);
    }

    // failure-from-history: its openings, ends and dismissals again, by the rules they had when they happened.
    private static AgentSessionInfo RestoredSession(SessionRestored restored)
    {
        var state = HubState.Empty with
        {
            Sessions = [new(restored.SessionId, restored.WorkspaceId, restored.Name, AgentSessionState.Stopped, null, null, restored.At)],
        };
        foreach (var input in restored.Inputs.Where(i => i is AgentSessionOpened or AgentSessionEnded or AgentFailureDismissed))
        {
            state = InboxReducer.Apply(state, input).State;
        }

        // Opened without an end: the app went away first, and its claude with it.
        var session = state.Sessions[0];
        return session.State == AgentSessionState.Running ? session with { State = AgentSessionState.Stopped } : session;
    }

    private static void Next(Editor edit, HubInput input)
    {
        var at = input.At;
        switch (input)
        {
            case AgentSessionOpened:
                edit.Settle(processEnded: true);
                edit.Transcript = edit.Transcript with { TurnRunning = false };
                break;

            case AgentSessionEnded ended:
                edit.Settle(processEnded: true);
                edit.Transcript = edit.Transcript with { TurnRunning = false };
                if (!ended.Stopped)
                {
                    edit.Add(id => new SessionFailedEntry(id, at, ended.ExitCode, ended.StdErrTail));
                }

                break;

            case MessageSent sent:
                edit.Add(id => new DeveloperMessage(id, at, sent.Text));
                edit.Transcript = edit.Transcript with { TurnRunning = true };
                break;

            case PermissionRequested requested:
                edit.Add(id => new PermissionEntry(id, at, requested.Ask, PermissionOutcome.Waiting, null));
                break;

            case PermissionResolved resolved:
                edit.Update<PermissionEntry>(
                    p => p.Outcome == PermissionOutcome.Waiting && p.Ask.RequestId == resolved.RequestId,
                    p => p with
                    {
                        Outcome = resolved.Answer is not { } answer ? PermissionOutcome.Withdrawn
                            : answer.Allow ? PermissionOutcome.Allowed
                            : PermissionOutcome.Denied,
                        Reason = resolved.Answer is { Allow: false } denial ? denial.Message : null,
                    });
                break;

            case ChatEventReceived { Event: SessionStarted }:
                // The process runs; claude has not said anything yet.
                return;

            case AgentFailureDismissed:
                // It is about the session: nothing happened in its conversation, which keeps the failure line.
                return;

            case ChatEventReceived received:
                edit.Transcript = edit.Transcript with { HasConversation = true };
                Next(edit, received.Event, at);
                break;
        }

        edit.Transcript = edit.Transcript with { LastActivityAt = at };
    }

    private static void Next(Editor edit, ChatEvent e, DateTimeOffset at)
    {
        switch (e)
        {
            case SessionInitialized:
                edit.Transcript = edit.Transcript with { TurnRunning = true };
                break;

            case TextDelta delta:
                if (!edit.Update<AgentMessage>(m => !m.IsComplete, m => m with { Text = m.Text + delta.Text }))
                {
                    edit.Add(id => new AgentMessage(id, at, delta.Text, false));
                }

                break;

            case AssistantText full:
                if (!edit.Update<AgentMessage>(m => !m.IsComplete, m => m with { Text = full.Text, IsComplete = true }))
                {
                    edit.Add(id => new AgentMessage(id, at, full.Text, true));
                }

                break;

            case ToolCalled called:
                edit.Add(id => new ToolCallEntry(
                    id, at, called.ToolUseId, called.ToolName, MainArgument(called.ToolName, called.Input), ToolCallState.Running, null));
                break;

            case ToolResult result:
                edit.Update<ToolCallEntry>(
                    t => t.ToolUseId == result.ToolUseId,
                    t => t with { State = result.IsError ? ToolCallState.Failed : ToolCallState.Done, Output = LastLines(result.Content) });
                break;

            case TurnCompleted turn:
                edit.Settle(processEnded: false);
                edit.Add(id => new TurnEndEntry(id, at, turn.Interrupted, turn.IsError && !turn.Interrupted ? turn.Result ?? turn.Subtype : null));
                edit.Transcript = edit.Transcript with { TurnRunning = false, LastTotalCostUsd = turn.TotalCostUsd };
                break;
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
    // entry's place gives its id.
    private sealed class Editor(Transcript transcript)
    {
        private readonly List<HubChange> _changes = [];

        public Transcript Transcript { get; set; } = transcript;

        public IReadOnlyList<HubChange> Changes => _changes;

        public void Add(Func<int, TranscriptEntry> create)
        {
            var entry = create(Transcript.Entries.Count + 1);
            Transcript = Transcript with { Entries = Transcript.Entries.Add(entry) };
            _changes.Add(new TranscriptEntryChanged(Transcript.SessionId, entry, true));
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

        /// <summary>
        /// Closes what the turn that just ended left open: its growing text, tool calls whose result never came (an
        /// interrupt), and, when claude itself is gone, its prompts.
        /// </summary>
        public void Settle(bool processEnded)
        {
            // A turn's end closed what came before it, except a prompt that still waits for an answer.
            for (var at = Transcript.Entries.Count - 1; at >= 0 && (processEnded || Transcript.Entries[at] is not TurnEndEntry); at--)
            {
                switch (Transcript.Entries[at])
                {
                    case AgentMessage { IsComplete: false } text:
                        Replace(at, text with { IsComplete = true });
                        break;
                    case ToolCallEntry { State: ToolCallState.Running } tool:
                        Replace(at, tool with { State = ToolCallState.Failed });
                        break;
                    case PermissionEntry { Outcome: PermissionOutcome.Waiting } prompt when processEnded:
                        Replace(at, prompt with { Outcome = PermissionOutcome.Withdrawn });
                        break;
                }
            }
        }

        private void Replace(int at, TranscriptEntry entry)
        {
            Transcript = Transcript with { Entries = Transcript.Entries.SetItem(at, entry) };
            _changes.Add(new TranscriptEntryChanged(Transcript.SessionId, entry, false));
        }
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
            if (string.Equals(session.WorkspaceId, workspaceId, StringComparison.Ordinal) && (latest is null || session.At >= latest.At))
            {
                latest = session;
            }
        }

        return latest;
    }

    public static SessionActivity ActivityOf(HubState state, string workspaceId) =>
        Find(state, workspaceId) is not { } session ? SessionActivity.None
        : session.State == AgentSessionState.Failed ? SessionActivity.Failed
        : state.Permissions.Any(p => p.Ask.SessionId == session.SessionId) ? SessionActivity.Waiting
        : state.Transcripts.GetValueOrDefault(session.SessionId)?.TurnRunning == true ? SessionActivity.Working
        : SessionActivity.Idle;

    /// <summary>When the session's agent was last active.</summary>
    public static DateTimeOffset LastActivityAt(HubState state, AgentSessionInfo session)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(session);
        return state.Transcripts.GetValueOrDefault(session.SessionId)?.LastActivityAt ?? session.At;
    }

    /// <summary>
    /// What a terminal's agent is doing in the workspace, as far as the list can tell (who-wrote-the-list); idle when
    /// the list's state is the app's agent's.
    /// </summary>
    public static AgentActivity TerminalActivity(HubState state, WorkspaceInfo workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        return IsListOfTerminal(state, workspace) ? workspace.Activity : AgentActivity.Idle;
    }

    /// <summary>
    /// True when a second agent may be at work in the workspace beside the app's (terminal-also-running,
    /// second-agent-warning). For a stopped session any activity of the list counts, also one that
    /// <see cref="TerminalActivity"/> takes for the app's own: that one only chooses what to show, while here a
    /// missing warning means two agents in the same files and a needless one costs a click.
    /// </summary>
    public static bool IsTerminalAgentActive(HubState state, string workspaceId) =>
        state.Workspaces.FirstOrDefault(w => string.Equals(w.Id, workspaceId, StringComparison.Ordinal)) is { } workspace
        && (Find(state, workspaceId) is { State: AgentSessionState.Stopped } ? workspace.Activity : TerminalActivity(state, workspace)) != AgentActivity.Idle;

    /// <summary>
    /// True when a terminal's agent wrote the list's state. The list has one state per workspace, and the sforge hooks
    /// write it for the app's claude too: one that is not newer than the app's agent is what that left behind (neither
    /// an interrupt nor the end of claude resets it), and nobody can tell while the app's agent is at work.
    /// </summary>
    internal static bool IsListOfTerminal(HubState state, WorkspaceInfo workspace)
    {
        if (Find(state, workspace.Id) is not { } session)
        {
            return true;
        }

        if (ActivityOf(state, workspace.Id) is SessionActivity.Working or SessionActivity.Waiting || workspace.ActivityUpdatedAt is not { } updated)
        {
            return false;
        }

        // At the same instant only a stopped session's list is a terminal's: a claude that failed may have written it last.
        var last = LastActivityAt(state, session);
        return updated > last || (updated == last && session.State == AgentSessionState.Stopped);
    }
}
