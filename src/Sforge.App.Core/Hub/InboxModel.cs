using Sforge.App.Core.Cli;
using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Hub;

/// <summary>A permission prompt of an app session that waits for the developer, with the time it arrived.</summary>
public sealed record PendingPermission(PermissionAsked Ask, DateTimeOffset At);

/// <summary>Where an app session is: running, stopped by the app, or ended on its own (failed).</summary>
public enum AgentSessionState
{
    Running,
    Stopped,
    Failed,
}

/// <summary>
/// One agent session the app started. <see cref="ExitCode"/> and <see cref="StdErrTail"/> are set when it ended on its
/// own; <see cref="At"/> is when it last opened or ended.
/// </summary>
public sealed record AgentSessionInfo(
    Guid SessionId,
    string WorkspaceId,
    string Name,
    AgentSessionState State,
    int? ExitCode,
    string? StdErrTail,
    DateTimeOffset At);

/// <summary>The developer's pick on one decision card: <see cref="Option"/> set picks that option, null picks 其他 with <see cref="Other"/>.</summary>
public sealed record CardAnswer(int? Option, string? Other);

/// <summary>The picked answers of one workspace's decision cards, by Open entry slug (draft-store decision).</summary>
public sealed record ReviewDraft(IReadOnlyDictionary<string, CardAnswer> Answers);

/// <summary>The broker asked the developer about a tool call of an app session.</summary>
public sealed record PermissionRequested(PermissionAsked Ask, DateTimeOffset At) : HubInput(At);

/// <summary>A permission request was answered or withdrawn.</summary>
public sealed record PermissionResolved(string RequestId, DateTimeOffset At) : HubInput(At);

/// <summary>An app session started or was restarted.</summary>
public sealed record AgentSessionOpened(Guid SessionId, string WorkspaceId, string Name, DateTimeOffset At) : HubInput(At);

/// <summary>An app session ended: <see cref="Stopped"/> when the app stopped it, otherwise on its own.</summary>
public sealed record AgentSessionEnded(Guid SessionId, bool Stopped, int ExitCode, string? StdErrTail, DateTimeOffset At) : HubInput(At);

/// <summary>The developer picked an answer on a decision card.</summary>
public sealed record DraftAnswerSet(string WorkspaceId, string Slug, CardAnswer Answer, DateTimeOffset At) : HubInput(At);

/// <summary>The developer took back the answer of a decision card.</summary>
public sealed record DraftAnswerCleared(string WorkspaceId, string Slug, DateTimeOffset At) : HubInput(At);

/// <summary>A merge check ended: the workspaces in phase pr whose branch has no commit outside the base branch.</summary>
public sealed record MergesChecked(IReadOnlyList<string> MergedIds, DateTimeOffset At) : HubInput(At);

/// <summary>The fetch of a merge check failed; the local refs are still checked.</summary>
public sealed record MergeCheckFailed(string Message, DateTimeOffset At) : HubInput(At);

public sealed record PermissionAdded(PendingPermission Permission) : HubChange;

public sealed record PermissionRemoved(PendingPermission Permission) : HubChange;

/// <summary>An app session: <see cref="Before"/> is null when it is new.</summary>
public sealed record AgentSessionChanged(AgentSessionInfo? Before, AgentSessionInfo After) : HubChange;

/// <summary>A workspace's draft: <see cref="Before"/> null when added, <see cref="After"/> null when it has no answer left.</summary>
public sealed record DraftChanged(string WorkspaceId, ReviewDraft? Before, ReviewDraft? After) : HubChange;

/// <summary>The merged workspaces changed.</summary>
public sealed record MergesChanged(IReadOnlyList<string> Merged) : HubChange;

/// <summary>Applies the inbox inputs (permissions, app sessions, drafts, merges) to a snapshot.</summary>
public static class InboxReducer
{
    public static (HubState State, IReadOnlyList<HubChange> Changes) Apply(HubState state, HubInput input) =>
        throw new NotImplementedException();
}

/// <summary>The four sections of the inbox, in the order the page shows them.</summary>
public enum InboxSectionKey
{
    /// <summary>agent 停下來了: permission prompts, failed sessions, terminal waits.</summary>
    Stops,

    /// <summary>要你決定: decision cards grouped by workspace.</summary>
    Decide,

    /// <summary>要你驗收: manual cases not passed at HEAD.</summary>
    Verify,

    /// <summary>可以收尾: merged workspaces.</summary>
    Close,
}

/// <summary>One thing that needs the developer; <see cref="WorkspaceId"/> is null when it belongs to no known workspace.</summary>
public abstract record InboxItem(string? WorkspaceId);

/// <summary>A permission prompt of an app session; its workspace is the session's.</summary>
public sealed record PermissionItem(PendingPermission Permission, string? WorkspaceId) : InboxItem(WorkspaceId);

/// <summary>An app session that ended on its own.</summary>
public sealed record FailedSessionItem(AgentSessionInfo Session) : InboxItem(Session.WorkspaceId);

/// <summary>A workspace waiting in a terminal session the app cannot answer (terminal-wait-rule).</summary>
public sealed record TerminalWaitItem(WorkspaceInfo Workspace) : InboxItem(Workspace.Id);

/// <summary>The decision cards of one workspace, in Open order (open-card-rule).</summary>
public sealed record DecisionGroupItem(WorkspaceInfo Workspace, IReadOnlyList<OpenView> Cards) : InboxItem(Workspace.Id);

/// <summary>A workspace with manual cases not passed at HEAD (verify-action).</summary>
public sealed record VerifyItem(WorkspaceInfo Workspace, IReadOnlyList<string> ManualCaseIds) : InboxItem(Workspace.Id);

/// <summary>A merged workspace that can be closed; <see cref="BaseBranch"/> is the base its req names, when known.</summary>
public sealed record CloseItem(WorkspaceInfo Workspace, string? BaseBranch) : InboxItem(Workspace.Id);

/// <summary>A section with its items; <see cref="Count"/> counts each decision card, and every other item once.</summary>
public sealed record InboxSection(InboxSectionKey Key, IReadOnlyList<InboxItem> Items, int Count);

/// <summary>What one workspace has in the inbox, for the badges of its row (list-badges).</summary>
public sealed record WorkspaceInboxCounts(int Decisions, int Permissions, bool AnyRiskyPermission, int ManualCases, bool Merged, bool Failed);

/// <summary>
/// The inbox derived from one snapshot (inbox-model). <see cref="Sections"/> leaves out empty sections;
/// <see cref="Count"/> is the rail count (rail-count); <see cref="IsReady"/> is true once the list arrived and every
/// listed workspace has details (read or failed).
/// </summary>
public sealed record Inbox(
    IReadOnlyList<InboxSection> Sections,
    int Count,
    IReadOnlyDictionary<string, WorkspaceInboxCounts> ByWorkspace,
    bool IsReady);

/// <summary>Derives the inbox from a hub snapshot: one rule for the page, the rail count and the workspace badges.</summary>
public static class InboxBuilder
{
    public static Inbox Build(HubState state) => throw new NotImplementedException();
}
