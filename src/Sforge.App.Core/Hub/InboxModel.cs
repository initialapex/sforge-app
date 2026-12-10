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
    public static (HubState State, IReadOnlyList<HubChange> Changes) Apply(HubState state, HubInput input)
    {
        ArgumentNullException.ThrowIfNull(state);
        return input switch
        {
            PermissionRequested requested => RequestPermission(state, requested),
            PermissionResolved resolved => ResolvePermission(state, resolved),
            AgentSessionOpened opened => SetSession(state, opened.SessionId, _ =>
                new AgentSessionInfo(opened.SessionId, opened.WorkspaceId, opened.Name, AgentSessionState.Running, null, null, opened.At)),
            AgentSessionEnded ended => SetSession(state, ended.SessionId, before => before is null ? null
                : ended.Stopped ? before with { State = AgentSessionState.Stopped, ExitCode = null, StdErrTail = null, At = ended.At }
                : before with { State = AgentSessionState.Failed, ExitCode = ended.ExitCode, StdErrTail = ended.StdErrTail, At = ended.At }),
            DraftAnswerSet set => SetAnswer(state, set.WorkspaceId, set.Slug, set.Answer),
            DraftAnswerCleared cleared => SetAnswer(state, cleared.WorkspaceId, cleared.Slug, null),
            MergesChecked checkedMerges => SetMerged(state with { MergeError = null }, checkedMerges.MergedIds),
            MergeCheckFailed failed => (state with { MergeError = failed.Message }, []),
            _ => throw new ArgumentException($"The inbox does not know the input {input?.GetType().Name}.", nameof(input)),
        };
    }

    /// <summary>
    /// Keeps the drafts and merges in step with a new list or new details: answers whose Open entry is gone, and
    /// drafts and merges of workspaces the list no longer has, are dropped (copy-message, hub-merges).
    /// </summary>
    internal static (HubState State, IReadOnlyList<HubChange> Changes) Prune(HubState state)
    {
        var listed = state.Workspaces.Select(w => w.Id).ToHashSet(StringComparer.Ordinal);
        var changes = new List<HubChange>();
        Dictionary<string, ReviewDraft>? drafts = null;
        foreach (var (id, draft) in state.Drafts)
        {
            var open = listed.Contains(id) ? OpenSlugs(state, id) : [];
            IReadOnlyDictionary<string, CardAnswer> kept = open is null
                ? draft.Answers
                : draft.Answers.Where(a => open.Contains(a.Key)).ToDictionary(StringComparer.Ordinal);
            if (kept.Count == draft.Answers.Count)
            {
                continue;
            }

            drafts ??= new Dictionary<string, ReviewDraft>(state.Drafts, StringComparer.Ordinal);
            var after = kept.Count == 0 ? null : new ReviewDraft(kept);
            if (after is null)
            {
                drafts.Remove(id);
            }
            else
            {
                drafts[id] = after;
            }

            changes.Add(new DraftChanged(id, draft, after));
        }

        if (drafts is not null)
        {
            state = state with { Drafts = drafts };
        }

        var (merged, mergeChanges) = SetMerged(state, state.Merged);
        changes.AddRange(mergeChanges);
        return (merged, changes);
    }

    // The slugs of a workspace's Open entries; null while its req has not been read (nothing to compare with yet).
    private static HashSet<string>? OpenSlugs(HubState state, string workspaceId) =>
        state.Details.GetValueOrDefault(workspaceId)?.Req is { } req
            ? req.Open.Select(o => o.Name).ToHashSet(StringComparer.Ordinal)
            : null;

    private static (HubState, IReadOnlyList<HubChange>) RequestPermission(HubState state, PermissionRequested requested)
    {
        if (state.Permissions.Any(p => p.Ask.RequestId == requested.Ask.RequestId))
        {
            return (state, []);
        }

        var pending = new PendingPermission(requested.Ask, requested.At);
        return (state with { Permissions = [.. state.Permissions, pending] }, [new PermissionAdded(pending)]);
    }

    private static (HubState, IReadOnlyList<HubChange>) ResolvePermission(HubState state, PermissionResolved resolved)
    {
        var pending = state.Permissions.FirstOrDefault(p => p.Ask.RequestId == resolved.RequestId);
        return pending is null
            ? (state, [])
            : (state with { Permissions = [.. state.Permissions.Where(p => p != pending)] }, [new PermissionRemoved(pending)]);
    }

    // An update that returns null (an ended session the hub never saw open) changes nothing.
    private static (HubState, IReadOnlyList<HubChange>) SetSession(HubState state, Guid sessionId, Func<AgentSessionInfo?, AgentSessionInfo?> update)
    {
        var index = state.Sessions.ToList().FindIndex(s => s.SessionId == sessionId);
        var before = index < 0 ? null : state.Sessions[index];
        var after = update(before);
        if (after is null || after == before)
        {
            return (state, []);
        }

        var sessions = state.Sessions.ToList();
        if (index < 0)
        {
            sessions.Add(after);
        }
        else
        {
            sessions[index] = after;
        }

        return (state with { Sessions = sessions }, [new AgentSessionChanged(before, after)]);
    }

    // A null answer clears; answers of a workspace that is not listed change nothing.
    private static (HubState, IReadOnlyList<HubChange>) SetAnswer(HubState state, string workspaceId, string slug, CardAnswer? answer)
    {
        if (!state.Workspaces.Any(w => string.Equals(w.Id, workspaceId, StringComparison.Ordinal)))
        {
            return (state, []);
        }

        var before = state.Drafts.GetValueOrDefault(workspaceId);
        var answers = new Dictionary<string, CardAnswer>(before?.Answers ?? new Dictionary<string, CardAnswer>(), StringComparer.Ordinal);
        if (answer is null ? !answers.Remove(slug) : answers.TryGetValue(slug, out var old) && old == answer)
        {
            return (state, []);
        }

        if (answer is not null)
        {
            answers[slug] = answer;
        }

        var after = answers.Count == 0 ? null : new ReviewDraft(answers);
        var drafts = new Dictionary<string, ReviewDraft>(state.Drafts, StringComparer.Ordinal);
        if (after is null)
        {
            drafts.Remove(workspaceId);
        }
        else
        {
            drafts[workspaceId] = after;
        }

        return (state with { Drafts = drafts }, [new DraftChanged(workspaceId, before, after)]);
    }

    // Merged holds listed workspaces only, in list order; the same set again changes nothing.
    private static (HubState, IReadOnlyList<HubChange>) SetMerged(HubState state, IReadOnlyList<string> ids)
    {
        var set = ids.ToHashSet(StringComparer.Ordinal);
        IReadOnlyList<string> merged = [.. state.Workspaces.Select(w => w.Id).Where(set.Contains).Distinct(StringComparer.Ordinal)];
        return merged.SequenceEqual(state.Merged, StringComparer.Ordinal)
            ? (state, [])
            : (state with { Merged = merged }, [new MergesChanged(merged)]);
    }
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
