using System.Collections.Immutable;
using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Hub;

/// <summary>Where an agent of a workspace comes from.</summary>
public enum StageAgentKind
{
    /// <summary>The app's own lead.</summary>
    Lead,

    Subagent,

    /// <summary>A background command of the app's lead.</summary>
    Command,

    /// <summary>A role of the meeting room.</summary>
    Role,

    /// <summary>A lead that the developer runs in a terminal.</summary>
    Terminal,
}

public enum StageAgentState
{
    Working,

    /// <summary>It ended its turn and goes on when its background command ends.</summary>
    WaitsForCommand,

    /// <summary>It works, but neither it nor an agent below it did anything new for a long time (quiet-agent, outer-not-quiet decisions).</summary>
    Quiet,

    /// <summary>It asks for a permission or an answer.</summary>
    NeedsYou,

    /// <summary>It waits for its next message.</summary>
    Idle,

    Done,
    Failed,
    Stopped,
    StoppedByDeveloper,
}

/// <summary>
/// One agent of a workspace. <see cref="Id"/> is the call that started a subagent or a command, and the session id of a
/// role or a terminal's lead; the app's lead is <see cref="AgentStage.LeadId"/>. <see cref="Name"/> has no plugin prefix.
/// </summary>
public sealed record StageAgent(string Id, StageAgentKind Kind, string Name, string Task, StageAgentState State)
{
    /// <summary>The <see cref="Id"/> of the agent that started it; null for one that the app's lead or nobody started.</summary>
    public string? Parent { get; init; }

    /// <summary>When it, or the turn of a role or a lead, started; null when nobody knows.</summary>
    public DateTimeOffset? StartedAt { get; init; }

    public DateTimeOffset? LastActionAt { get; init; }

    /// <summary>Since when it waits for its background command.</summary>
    public DateTimeOffset? WaitsSince { get; init; }

    public DateTimeOffset? EndedAt { get; init; }

    /// <summary>The last thing it said; null when it said nothing or nobody can read it.</summary>
    public string? LastText { get; init; }

    /// <summary>When it said <see cref="LastText"/>; null without one.</summary>
    public DateTimeOffset? LastTextAt { get; init; }

    /// <summary>Its newest tool call, also when that is over; null when it said something, or got a message, after it.</summary>
    public ToolCallEntry? Action { get; init; }

    /// <summary>claude's task id of a subagent or a command, which stops it.</summary>
    public string? TaskId { get; init; }

    /// <summary>The listed session it is, or runs in, when the app did not start that; null for the app's own.</summary>
    public string? ListedSessionId { get; init; }

    /// <summary>
    /// True for a terminal's lead whose turn is over while its agents still work (terminal-lead-waits decision): it is on the
    /// stage, but it does not count as running. True also for the app's lead whose turn goes on when its agents answer.
    /// </summary>
    public bool WaitsForAgents { get; init; }

    public bool IsRunning => State is StageAgentState.Working or StageAgentState.WaitsForCommand or StageAgentState.Quiet or StageAgentState.NeedsYou;
}

/// <summary>What there is to read of an agent. <see cref="Run"/> is null for a role or a lead, <see cref="Agents"/> are all of its session.</summary>
public sealed record AgentConversation(Transcript? Transcript, AgentRun? Run, IReadOnlyList<AgentRun> Agents);

/// <summary>
/// The agents of one workspace (agent-list-shape decision): the status sentence, the stage, the list and the quiet mark
/// all read this one list.
/// </summary>
public sealed record AgentStage(StageAgent? Lead, ImmutableList<StageAgent> Agents)
{
    /// <summary>The <see cref="StageAgent.Id"/> of the app's lead.</summary>
    public const string LeadId = "lead";

    /// <summary>Without a new action for this long an agent counts as quiet.</summary>
    public static readonly TimeSpan DefaultQuietAfter = TimeSpan.FromMinutes(10);

    /// <summary>How long a lead that ended its turn before its last agent ended is taken as about to go on (handover-moment decision).</summary>
    public static readonly TimeSpan HandoverTime = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Until when claude is expected to wake the app's lead after <paramref name="pause"/>, because its last agent ended
    /// later than its turn (handover-moment decision); null when nothing wakes it.
    /// </summary>
    public static DateTimeOffset? WakesUntil(HubState state, string workspaceId, AgentPause? pause)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (pause is not { Limit: null } || WorkspaceSessions.Find(state, workspaceId) is not { } session)
        {
            return null;
        }

        var runs = state.Transcripts.GetValueOrDefault(session.SessionId)?.Agents ?? [];
        var endedAt = runs.Where(r => r.End is not AgentRunEnd.StoppedByDeveloper).Max(r => r.EndedAt);
        return endedAt > pause.At && runs.TrueForAll(r => r.End is not null) ? endedAt + HandoverTime : null;
    }

    /// <summary>
    /// The lead of the app, null when it has none for the workspace, and every other agent in the order they started, also
    /// the ones that ended.
    /// </summary>
    public static AgentStage Of(HubState state, WorkspaceInfo workspace, DateTimeOffset now, TimeSpan quietAfter) =>
        new Builder(state, workspace, now, quietAfter).Build();

    /// <summary>
    /// The conversation of <paramref name="agent"/>, one of <paramref name="workspace"/>'s, with every agent that the session
    /// it runs in started; nulls when nobody can read it.
    /// </summary>
    public static AgentConversation ConversationOf(HubState state, WorkspaceInfo workspace, StageAgent agent)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(agent);
        var session = agent.ListedSessionId is { } listed ? state.ReadTranscripts.GetValueOrDefault(listed)
            : WorkspaceSessions.Find(state, workspace.Id) is { } own ? state.Transcripts.GetValueOrDefault(own.SessionId)
            : null;
        var run = session?.Agents.FindLast(r => r.ToolUseId == agent.Id);
        return new(agent.Kind is StageAgentKind.Subagent or StageAgentKind.Command ? run?.Conversation : session, run, session?.Agents ?? []);
    }

    private sealed class Builder(HubState state, WorkspaceInfo workspace, DateTimeOffset now, TimeSpan quietAfter)
    {
        public AgentStage Build()
        {
            ArgumentNullException.ThrowIfNull(state);
            ArgumentNullException.ThrowIfNull(workspace);
            var agents = new List<StageAgent>();
            StageAgent? lead = null;
            if (WorkspaceSessions.Find(state, workspace.Id) is { } session)
            {
                var transcript = state.Transcripts.GetValueOrDefault(session.SessionId);
                var asks = state.Permissions.Where(p => p.Ask.SessionId == session.SessionId).Select(p => p.Ask.ToolUseId).ToList();
                var runs = transcript?.Agents ?? [];
                var asking = runs.Where(r => asks.Exists(call => IsCallOf(r, call))).ToHashSet();
                lead = Lead(session, transcript, asks.Exists(call => !asking.Any(r => IsCallOf(r, call))));
                agents.AddRange(runs.Select(r => Agent(r, StateOf(r, asking.Contains(r)))));
            }

            foreach (var listed in (workspace.Sessions ?? Enumerable.Empty<ListedSession>())
                .Where(s => !string.IsNullOrEmpty(s.Id) && WorkspaceSessions.IsTerminals(state, workspace.Id, s)))
            {
                var transcript = state.ReadTranscripts.GetValueOrDefault(listed.Id!);
                agents.Add(Listed(listed, transcript));
                if (transcript is not null)
                {
                    agents.AddRange(AgentsOf(listed, transcript));
                }
            }

            foreach (var (waits, at) in agents.Select((agent, at) => (agent, at)).Where(a => WaitsForAgents(a.agent, agents)).ToList())
            {
                agents[at] = waits with { WaitsForAgents = true };
            }

            List<StageAgent> held = [.. agents.Select(a => a.State == StageAgentState.Quiet && HasOneAtWorkBelow(a, agents) ? a with { State = StageAgentState.Working } : a)];

            // The sort is stable: of those that started at the same time, the one that started the other is before it.
            return new(lead, [.. held.OrderBy(a => a.StartedAt ?? DateTimeOffset.MaxValue)]);
        }

        private static bool WaitsForAgents(StageAgent agent, List<StageAgent> agents) =>
            agent is { Kind: StageAgentKind.Terminal, State: StageAgentState.Idle }
            && agents.Exists(a => a is { Kind: StageAgentKind.Subagent, IsRunning: true } && a.ListedSessionId == agent.Id);

        // Who started an agent may only be waiting for it (outer-not-quiet decision).
        private static bool HasOneAtWorkBelow(StageAgent agent, List<StageAgent> agents) => agents.Exists(a =>
            a.Parent == agent.Id && a.Kind == StageAgentKind.Subagent
            && (a is { IsRunning: true, State: not StageAgentState.Quiet } || HasOneAtWorkBelow(a, agents)));

        private static bool IsCallOf(AgentRun run, string? toolUseId) =>
            toolUseId is not null && run.Conversation.Entries.Exists(e => e is ToolCallEntry t && t.ToolUseId == toolUseId);

        private StageAgent Lead(AgentSessionInfo session, Transcript? transcript, bool isAsking)
        {
            var isAlone = transcript?.Agents.Exists(r => r.End is null) != true;
            var waits = transcript is { TurnRunning: false } && transcript.Agents.Exists(r => r.End is null)
                && transcript.Agents.TrueForAll(r => r.End is not null || r.IsCommand);
            var state = session.State == AgentSessionState.Failed ? StageAgentState.Failed
                : isAsking ? StageAgentState.NeedsYou
                : waits ? StageAgentState.WaitsForCommand
                : transcript?.TurnRunning != true ? StageAgentState.Idle

                // While others work it may be waiting for them.
                : isAlone && IsQuiet(transcript.LastActionAt) ? StageAgentState.Quiet
                : StageAgentState.Working;
            return Talker(LeadId, StageAgentKind.Lead, "lead", state, transcript) with
            {
                WaitsSince = waits ? transcript!.Entries.FindLast(e => e is TurnEndEntry)?.At : null,
                WaitsForAgents = state == StageAgentState.Working && HasOnlyAgentsOpen(transcript!),
            };
        }

        // The lead can do nothing before the calls that it made are over. One in the background does not hold it.
        private static bool HasOnlyAgentsOpen(Transcript transcript)
        {
            var open = transcript.Entries.OfType<ToolCallEntry>().Where(t => t is { State: ToolCallState.Running, Background: false }).ToList();
            return open.Count > 0 && open.TrueForAll(t => transcript.Agents.Exists(r => r.ToolUseId == t.ToolUseId && r is { IsCommand: false, End: null } && IsWaitedFor(r, transcript)));
        }

        // claude lists an agent in the background before it says that the agent started, and only then comes the call's
        // result: until the start nobody knows whether the lead waits for it (handover-is-work decision).
        private static bool IsWaitedFor(AgentRun run, Transcript transcript) => run.AsksForBackground switch
        {
            true => false,
            false => true,
            null => run.TaskId is { } task && !transcript.Subagents.Exists(s => s.Id == task),
        };

        private StageAgent Listed(ListedSession listed, Transcript? transcript)
        {
            var stoppedAt = WorkspaceSessions.StoppedAt(state, listed);
            var agentState = stoppedAt is not null ? StageAgentState.StoppedByDeveloper
                : listed.Activity == AgentActivity.Waiting ? StageAgentState.NeedsYou
                : listed.Activity == AgentActivity.Idle ? StageAgentState.Idle
                : IsQuiet(transcript?.LastActionAt) ? StageAgentState.Quiet
                : StageAgentState.Working;
            var isLead = listed.Role is null or "lead";
            return Talker(listed.Id!, isLead ? StageAgentKind.Terminal : StageAgentKind.Role, listed.Role ?? "lead", agentState, transcript) with
            {
                EndedAt = stoppedAt,
                ListedSessionId = listed.Id,
            };
        }

        // One that gets messages: its turn began with the last one, and what it said before that was about something else.
        private static StageAgent Talker(string id, StageAgentKind kind, string name, StageAgentState agentState, Transcript? transcript)
        {
            var entries = transcript?.Entries ?? [];
            var message = entries.FindLastIndex(e => e is DeveloperMessage);
            var said = entries.FindLastIndex(IsText);
            var text = said > message ? (AgentMessage)entries[said] : null;
            return new(id, kind, name, message < 0 ? string.Empty : AgentRun.TaskOf(((DeveloperMessage)entries[message]).Text), agentState)
            {
                StartedAt = message < 0 ? null : entries[message].At,
                LastActionAt = transcript?.LastActionAt,
                LastText = text?.Text,
                LastTextAt = text?.SaidAt,
                Action = ActionAfter(entries, Math.Max(said, message)),
            };
        }

        // Claude Code does not write how the agents of a session end that ends itself: without a turn of the session the
        // ones it waited for are over, and a background one that writes nothing any more is taken as gone with it.
        private IEnumerable<StageAgent> AgentsOf(ListedSession listed, Transcript transcript)
        {
            var isAtWork = WorkspaceSessions.ActivityOf(state, listed) != AgentActivity.Idle;
            var isStopped = WorkspaceSessions.StoppedAt(state, listed) is not null;
            var running = new HashSet<string>(StringComparer.Ordinal);
            foreach (var run in transcript.Agents)
            {
                var runs = run.End is null && !isStopped
                    && (run.IsBackground ? isAtWork || now - run.LastActionAt < ClaudeSubagents.StaleAfter
                        : run.Parent is { } parent ? running.Contains(parent)
                        : isAtWork);
                if (runs)
                {
                    running.Add(run.ToolUseId);
                }

                var agentState = run.End is null && !runs ? StageAgentState.Stopped : StateOf(run, isAsking: false);
                yield return Agent(run, agentState) with { Parent = run.Parent ?? listed.Id, ListedSessionId = listed.Id };
            }
        }

        private static StageAgent Agent(AgentRun run, StageAgentState agentState)
        {
            var entries = run.Conversation.Entries;
            var said = entries.FindLastIndex(IsText);
            var text = said < 0 ? null : (AgentMessage)entries[said];
            return new(
                run.ToolUseId,
                run.IsCommand ? StageAgentKind.Command : StageAgentKind.Subagent,
                run.Name[(run.Name.LastIndexOf(':') + 1)..],
                run.Task,
                agentState)
            {
                Parent = run.Parent,
                StartedAt = run.StartedAt,
                LastActionAt = run.LastActionAt,
                WaitsSince = run.WaitsSince,
                EndedAt = run.EndedAt,
                LastText = text?.Text,
                LastTextAt = text?.SaidAt,
                Action = ActionAfter(entries, said),
                TaskId = run.TaskId,
            };
        }

        private StageAgentState StateOf(AgentRun run, bool isAsking) => run.End switch
        {
            AgentRunEnd.Done => StageAgentState.Done,
            AgentRunEnd.Failed => StageAgentState.Failed,
            AgentRunEnd.Stopped => StageAgentState.Stopped,
            AgentRunEnd.StoppedByDeveloper => StageAgentState.StoppedByDeveloper,
            _ => isAsking ? StageAgentState.NeedsYou
                : run.WaitsFor is not null ? StageAgentState.WaitsForCommand
                : !run.IsCommand && IsQuiet(run.LastActionAt) ? StageAgentState.Quiet
                : StageAgentState.Working,
        };

        private bool IsQuiet(DateTimeOffset? lastActionAt) => now - lastActionAt >= quietAfter;

        private static ToolCallEntry? ActionAfter(ImmutableList<TranscriptEntry> entries, int at)
        {
            var call = entries.FindLastIndex(e => e is ToolCallEntry);
            return call > at ? (ToolCallEntry)entries[call] : null;
        }

        // A text that still grows is said when it is whole.
        private static bool IsText(TranscriptEntry entry) => entry is AgentMessage { IsComplete: true } said && !string.IsNullOrWhiteSpace(said.Text);
    }
}
