using System.Collections.Immutable;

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

    /// <summary>It works, but did nothing new for a long time (quiet-agent decision).</summary>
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

    /// <summary>claude's task id of a subagent or a command, which stops it.</summary>
    public string? TaskId { get; init; }

    /// <summary>The listed session it is, or runs in, when the app did not start that; null for the app's own.</summary>
    public string? ListedSessionId { get; init; }

    /// <summary>True on the stage; false below 沒有在執行.</summary>
    public bool IsRunning => State is StageAgentState.Working or StageAgentState.WaitsForCommand or StageAgentState.Quiet or StageAgentState.NeedsYou;
}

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

    /// <summary>
    /// The lead of the app, null when it has none for the workspace, and every other agent in the order they started, also
    /// the ones that ended.
    /// </summary>
    public static AgentStage Of(HubState state, WorkspaceInfo workspace, DateTimeOffset now, TimeSpan quietAfter) =>
        throw new NotImplementedException();
}
