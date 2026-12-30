using Sforge.App.Core.Chat;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;

namespace Sforge.App.Core.Hub;

/// <summary>A permission prompt of an app session that waits for the developer, with the time it arrived.</summary>
public sealed record PendingPermission(PermissionAsked Ask, DateTimeOffset At);

/// <summary>An AskUserQuestion prompt and its answer (<see cref="PermissionAnswer.Answers"/> set), answered at <see cref="At"/>.</summary>
public sealed record AnsweredQuestions(PermissionAsked Ask, PermissionAnswer Answer, DateTimeOffset At)
{
    /// <summary>What the developer picked and typed, one per question; null when the app answered or nothing was drafted.</summary>
    public IReadOnlyList<QuestionPick>? Picks { get; init; }
}

/// <summary>Where an app session is: running, stopped by the app, or ended on its own (failed).</summary>
public enum AgentSessionState
{
    Running,
    Stopped,
    Failed,
}

/// <summary>
/// One agent session the app started. <see cref="ExitCode"/> and <see cref="StdErrTail"/> are set when it ended on its
/// own; <see cref="At"/> is when it last opened or ended, an idle stop left out. <see cref="WorkspaceId"/> is null for a chat that has not
/// opened a workspace yet (chat-design).
/// </summary>
public sealed record AgentSessionInfo(
    Guid SessionId,
    string? WorkspaceId,
    string Name,
    AgentSessionState State,
    int? ExitCode,
    string? StdErrTail,
    DateTimeOffset At)
{
    /// <summary>
    /// The repository the session was opened in: two repositories may have a workspace of the same id (session-repository).
    /// Null means the current one; the hub names it when the app switches to another repository.
    /// </summary>
    public string? Repository { get; init; }

    /// <summary>True when the session was started as a chat from the 對話 page, not from a workspace.</summary>
    public bool IsChat { get; init; }

    /// <summary>The folder claude runs in; null for the workspace's path (the sessions started from a workspace).</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>A linked chat the developer deleted: it left the chat list, its workspace keeps the conversation.</summary>
    public bool HiddenFromChats { get; init; }

    /// <summary>A chat started from the workspaces page to open a new task (pending-model): its row shows until it links.</summary>
    public bool IsNewTask { get; init; }

    /// <summary>The developer removed the new task's row from the workspaces page (pending-remove); the chat stays.</summary>
    public bool HiddenFromPending { get; init; }

    /// <summary>
    /// True while no claude runs only because the app stopped an idle one: the next message resumes it, and every screen
    /// shows the session as if its claude still ran (asleep-is-not-an-end decision).
    /// </summary>
    public bool IsAsleep { get; init; }

    /// <summary>True when the screens show a claude of the app that runs: one does, or the session is only asleep (asleep-is-not-an-end decision).</summary>
    public bool IsRunningOrAsleep => State == AgentSessionState.Running || IsAsleep;

    /// <summary>
    /// True when the last task that this session asked to open did open (dispatched-rule): when its turn ends, a new task
    /// has handed its work on and its row goes.
    /// </summary>
    public bool HasDispatched { get; init; }

    /// <summary>
    /// The worktree an unlinked chat's lead entered before the list had its workspace (link-on-enter): the next list
    /// links the chat by it. Not kept in the history.
    /// </summary>
    public string? EnteredWorktree { get; init; }
}

/// <summary>The developer's pick on one decision card: <see cref="Option"/> set picks that option, null picks 其他 with <see cref="Other"/>.</summary>
public sealed record CardAnswer(int? Option, string? Other);

/// <summary>The picked answers of one workspace's decision cards, by Open entry slug (draft-store decision).</summary>
public sealed record ReviewDraft(IReadOnlyDictionary<string, CardAnswer> Answers)
{
    /// <summary>The answers last sent to the workspace's app agent and when (sent-state-lifetime); null when none was sent.</summary>
    public SentAnswers? Sent { get; init; }
}

/// <summary>The answers of one send to the app's agent, by Open entry slug, and when they were sent.</summary>
public sealed record SentAnswers(IReadOnlyDictionary<string, CardAnswer> Answers, DateTimeOffset At)
{
    /// <summary>The answers in words, as they were sent: the agent may change the options that <see cref="Answers"/> counts by.</summary>
    public IReadOnlyDictionary<string, string> Texts { get; init; } = new Dictionary<string, string>();
}

/// <summary>The broker asked the developer about a tool call of an app session.</summary>
public sealed record PermissionRequested(PermissionAsked Ask, DateTimeOffset At) : HubInput(At);

/// <summary>A permission request was answered, or withdrawn when <see cref="Answer"/> is null.</summary>
public sealed record PermissionResolved(string RequestId, DateTimeOffset At) : HubInput(At)
{
    public PermissionAnswer? Answer { get; init; }

    /// <summary>
    /// The developer answered, but the request was gone already (refused-in-hub). It is not kept in the session history:
    /// after a restart of the app the prompt reads as withdrawn.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Refused { get; init; }

    /// <summary>True when the card stays to say so; a refused answer to a question leaves as a withdrawn one does.</summary>
    internal bool LeavesACard(PermissionAsked ask) => Refused && Answer is null && ask.Questions is null;
}

/// <summary>關閉 on a permission card whose answer was refused (refused-in-hub).</summary>
public sealed record RefusedPermissionDismissed(string RequestId, DateTimeOffset At) : HubInput(At);

/// <summary>An app session started or was restarted; <see cref="WorkspaceId"/> is null for a chat without a workspace.</summary>
public sealed record AgentSessionOpened(Guid SessionId, string? WorkspaceId, string Name, DateTimeOffset At) : HubInput(At)
{
    /// <summary>The repository the session belongs to (session-repository); null for the current one.</summary>
    public string? Repository { get; init; }

    /// <summary>True when the session is a chat (chat-design).</summary>
    public bool IsChat { get; init; }

    /// <summary>The folder claude runs in; null for the workspace's path.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>True when the chat was started from the workspaces page to open a new task (pending-model).</summary>
    public bool IsNewTask { get; init; }
}

/// <summary>The developer removed a new task's row from the workspaces page (pending-remove); the chat stays.</summary>
public sealed record PendingTaskRemoved(Guid SessionId, DateTimeOffset At) : HubInput(At);

/// <summary>
/// An app session asked to open a new task with open_task; <see cref="Opened"/> is false when it was refused or did not
/// start (dispatched-rule).
/// </summary>
public sealed record TaskDispatched(Guid SessionId, bool Opened, DateTimeOffset At) : HubInput(At);

/// <summary>The developer deleted a chat that has no workspace: it leaves the hub, and its history with it.</summary>
public sealed record ChatDeleted(Guid SessionId, DateTimeOffset At) : HubInput(At);

/// <summary>The developer deleted a linked chat: it leaves the chat list only, its workspace keeps the conversation.</summary>
public sealed record ChatHidden(Guid SessionId, DateTimeOffset At) : HubInput(At);

/// <summary>A chat was found in the list under a workspace and is that workspace's conversation from now on.</summary>
public sealed record ChatLinked(Guid SessionId, string WorkspaceId) : HubChange;

/// <summary>An app session ended: <see cref="Stopped"/> when the app stopped it, otherwise on its own.</summary>
public sealed record AgentSessionEnded(Guid SessionId, bool Stopped, int ExitCode, string? StdErrTail, DateTimeOffset At) : HubInput(At)
{
    /// <summary>True when the app stopped it only because it was idle: nothing happened that the developer should see (asleep-is-not-an-end decision).</summary>
    public bool IsIdle { get; init; }
}

/// <summary>The developer does not want to continue a failed session (不用處理): it is stopped from now on, its conversation stays.</summary>
public sealed record AgentFailureDismissed(Guid SessionId, DateTimeOffset At) : HubInput(At);

/// <summary>What the developer did with the decision cards of a workspace.</summary>
public abstract record DraftInput(DateTimeOffset At) : HubInput(At)
{
    /// <summary>
    /// The repository of the workspace; null for the current one. The developer may be in another repository of the group
    /// when a send ends, and that one may have a workspace of the same id.
    /// </summary>
    public string? Repository { get; init; }
}

/// <summary>The developer picked an answer on a decision card.</summary>
public sealed record DraftAnswerSet(string WorkspaceId, string Slug, CardAnswer Answer, DateTimeOffset At) : DraftInput(At);

/// <summary>The developer took back the answer of a decision card.</summary>
public sealed record DraftAnswerCleared(string WorkspaceId, string Slug, DateTimeOffset At) : DraftInput(At);

/// <summary>The developer's answers of a workspace reached its app agent (send-to-app-agent).</summary>
public sealed record DraftSent(string WorkspaceId, IReadOnlyDictionary<string, CardAnswer> Answers, DateTimeOffset At) : DraftInput(At)
{
    /// <summary>The answers in words, by slug.</summary>
    public IReadOnlyDictionary<string, string> Texts { get; init; } = new Dictionary<string, string>();
}

/// <summary>A merge check ended: the workspaces in phase pr whose branch has no commit outside the base branch.</summary>
public sealed record MergesChecked(IReadOnlyList<string> MergedIds, DateTimeOffset At) : SourceInput(At);

/// <summary>The fetch of a merge check failed; the local refs are still checked.</summary>
public sealed record MergeCheckFailed(string Message, DateTimeOffset At) : SourceInput(At);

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
            RefusedPermissionDismissed dismissed => (state with { Refused = [.. state.Refused.Where(p => p.Ask.RequestId != dismissed.RequestId)] }, []),
            AgentSessionOpened opened => SetSession(state, opened.SessionId, before =>
                new AgentSessionInfo(opened.SessionId, opened.WorkspaceId ?? before?.WorkspaceId, opened.Name, AgentSessionState.Running, null, null, opened.At)
                {
                    Repository = opened.Repository ?? before?.Repository,

                    // A resumed chat stays what it was: a chat in its own folder, linked once linked, hidden once deleted, a
                    // new task's chat with its row removed or not.
                    IsChat = opened.IsChat || before?.IsChat == true,
                    WorkingDirectory = opened.WorkingDirectory ?? before?.WorkingDirectory,
                    HiddenFromChats = before?.HiddenFromChats == true,
                    IsNewTask = opened.IsNewTask || before?.IsNewTask == true,
                    HiddenFromPending = before?.HiddenFromPending == true,
                    HasDispatched = before?.HasDispatched == true,
                    EnteredWorktree = before?.EnteredWorktree,
                }),
            ChatHidden hidden => SetSession(state, hidden.SessionId, before => before is null ? null : before with { HiddenFromChats = true }),
            PendingTaskRemoved removed => SetSession(state, removed.SessionId, before => before is null ? null : before with { HiddenFromPending = true }),
            TaskDispatched dispatched => SetSession(state, dispatched.SessionId, before => before is null ? null : before with { HasDispatched = dispatched.Opened }),
            ChatEventReceived { Event: TurnCompleted turn } => SetSession(state, turn.SessionId, before =>
                before is { IsNewTask: true, HasDispatched: true } ? before with { HiddenFromPending = true } : before),
            AgentSessionEnded ended => EndSession(state, ended),

            // A new task that failed has nothing left to do either: its row goes, as with PendingTaskRemoved.
            AgentFailureDismissed dismissed => SetSession(state, dismissed.SessionId, before =>
                before is { State: AgentSessionState.Failed }
                    ? before with { State = AgentSessionState.Stopped, ExitCode = null, StdErrTail = null, HiddenFromPending = before.HiddenFromPending || before.IsNewTask }
                    : before),
            DraftAnswerSet set => SetAnswer(state, set.WorkspaceId, set.Slug, set.Answer),
            DraftAnswerCleared cleared => SetAnswer(state, cleared.WorkspaceId, cleared.Slug, null),
            DraftSent sent => SetSent(state, sent),
            QuestionDraftSet set => SetQuestionDraft(state, set.RequestId, _ => set.Draft),
            QuestionDraftEdited edited => SetQuestionDraft(state, edited.RequestId, edited.Edit),
            DenyReasonSet set => SetDenyReason(state, set),
            CancelledQuestionsDismissed dismissed => (
                state with { CancelledQuestions = [.. state.CancelledQuestions.Where(c => c.Ask.RequestId != dismissed.RequestId)] }, []),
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

            // The sent answers drop entries that left Open like the picks do (sent-state-lifetime).
            IReadOnlyDictionary<string, CardAnswer>? sentKept = open is null || draft.Sent is null
                ? draft.Sent?.Answers
                : draft.Sent.Answers.Where(a => open.Contains(a.Key)).ToDictionary(StringComparer.Ordinal);
            if (kept.Count == draft.Answers.Count && sentKept?.Count == draft.Sent?.Answers.Count)
            {
                continue;
            }

            drafts ??= new Dictionary<string, ReviewDraft>(state.Drafts, StringComparer.Ordinal);
            var after = kept.Count == 0 ? null : new ReviewDraft(kept) { Sent = draft.Sent is null ? null : draft.Sent with { Answers = sentKept! } };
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

        // The session's next prompt replaces the receipt of its last answered question (receipt decision).
        var pending = new PendingPermission(requested.Ask, requested.At);
        return (
            state with
            {
                Permissions = [.. state.Permissions, pending],
                Receipts = [.. state.Receipts.Where(r => r.Ask.SessionId != requested.Ask.SessionId)],
            },
            [new PermissionAdded(pending)]);
    }

    // An answered question leaves its session's receipt; a withdrawn question or an answered permission leaves none. A
    // refused answer leaves its card, which nothing waits on.
    private static (HubState, IReadOnlyList<HubChange>) ResolvePermission(HubState state, PermissionResolved resolved)
    {
        var pending = state.Permissions.FirstOrDefault(p => p.Ask.RequestId == resolved.RequestId);
        if (pending is null)
        {
            return (state, []);
        }

        var receipts = state.Receipts.Where(r => r.Ask.SessionId != pending.Ask.SessionId).ToList();
        if (resolved.Answer is { Answers: not null } answer && pending.Ask.Questions is not null)
        {
            receipts.Add(new AnsweredQuestions(pending.Ask, answer, resolved.At)
            {
                Picks = answer.ByApp ? null : state.QuestionDrafts.GetValueOrDefault(resolved.RequestId)?.Picks,
            });
        }

        var (after, changes) = DropDrafts(state, [pending], resolved.Answer is null, resolved.At);
        return (
            after with
            {
                Permissions = [.. state.Permissions.Where(p => p != pending)],
                Receipts = receipts,
                Refused = resolved.LeavesACard(pending.Ask) ? [.. state.Refused, pending] : state.Refused,
            },
            [new PermissionRemoved(pending), .. changes]);
    }

    // Only a waiting question has a draft. One without any pick is none, so a question that was only looked at leaves nothing.
    private static (HubState, IReadOnlyList<HubChange>) SetQuestionDraft(HubState state, string requestId, Func<QuestionDraft?, QuestionDraft?> edit)
    {
        if (state.Permissions.FirstOrDefault(p => p.Ask.RequestId == requestId)?.Ask.Questions is null)
        {
            return (state, []);
        }

        var before = state.QuestionDrafts.GetValueOrDefault(requestId);
        var after = edit(before);
        if (after?.Picks.All(p => p == QuestionPick.None) == true)
        {
            after = null;
        }

        if (after == before)
        {
            return (state, []);
        }

        var drafts = new Dictionary<string, QuestionDraft>(state.QuestionDrafts, StringComparer.Ordinal);
        if (after is null)
        {
            drafts.Remove(requestId);
        }
        else
        {
            drafts[requestId] = after;
        }

        return (state with { QuestionDrafts = drafts }, [new QuestionDraftChanged(requestId, before, after)]);
    }

    // Only a waiting permission has a reason to write.
    private static (HubState, IReadOnlyList<HubChange>) SetDenyReason(HubState state, DenyReasonSet set)
    {
        if (state.Permissions.FirstOrDefault(p => p.Ask.RequestId == set.RequestId) is not { Ask.Questions: null }
            || (state.DenyReasons.GetValueOrDefault(set.RequestId) ?? string.Empty) == set.Reason)
        {
            return (state, []);
        }

        var reasons = new Dictionary<string, string>(state.DenyReasons, StringComparer.Ordinal);
        if (set.Reason.Length == 0)
        {
            reasons.Remove(set.RequestId);
        }
        else
        {
            reasons[set.RequestId] = set.Reason;
        }

        return (state with { DenyReasons = reasons }, [new DenyReasonChanged(set.RequestId)]);
    }

    /// <summary>
    /// The drafts of prompts that are over leave with them. Of one that was withdrawn the answers stay as
    /// <see cref="HubState.CancelledQuestions"/> (cancelled-kept), unless its workspace, which shows them, has ended.
    /// </summary>
    internal static (HubState State, IReadOnlyList<HubChange> Changes) DropDrafts(
        HubState state, IReadOnlyList<PendingPermission> gone, bool withdrawn, DateTimeOffset at)
    {
        var denied = gone.Where(p => state.DenyReasons.ContainsKey(p.Ask.RequestId)).Select(p => p.Ask.RequestId).ToHashSet(StringComparer.Ordinal);
        if (denied.Count > 0)
        {
            state = state with { DenyReasons = state.DenyReasons.Where(r => !denied.Contains(r.Key)).ToDictionary(StringComparer.Ordinal) };
        }

        List<HubChange> changes = [.. denied.Select(id => new DenyReasonChanged(id))];
        var begun = gone.Where(p => state.QuestionDrafts.ContainsKey(p.Ask.RequestId)).ToList();
        if (begun.Count == 0)
        {
            return (state, changes);
        }

        var kept = begun
            .Where(p => withdrawn && !IsOfEnded(state, p.Ask.SessionId))
            .Select(p => new CancelledQuestions(p.Ask, state.QuestionDrafts[p.Ask.RequestId] with { Countdown = null, SendError = null }, at))
            .Where(c => c.Draft.Picks.Any(p => p.HasContent));
        return (
            state with
            {
                QuestionDrafts = state.QuestionDrafts.Where(d => !begun.Exists(p => p.Ask.RequestId == d.Key)).ToDictionary(StringComparer.Ordinal),
                CancelledQuestions = [.. state.CancelledQuestions, .. kept],
            },
            [.. changes, .. begun.Select(p => new QuestionDraftChanged(p.Ask.RequestId, state.QuestionDrafts[p.Ask.RequestId], null))]);
    }

    private static bool IsOfEnded(HubState state, Guid sessionId) =>
        state.Sessions.FirstOrDefault(s => s.SessionId == sessionId) is { } session
        && WorkspaceSessions.IsOfEnded((session.Repository is { } repository ? state.In(repository) : null) ?? state, session);

    /// <summary>The withdrawn questions of workspaces of <paramref name="repository"/> that ended leave with them (cancelled-leaves).</summary>
    internal static HubState DropCancelled(HubState state, string? repository, IEnumerable<string> endedIds)
    {
        if (state.CancelledQuestions.Count == 0)
        {
            return state;
        }

        var ended = endedIds.ToHashSet(StringComparer.Ordinal);
        var sessions = state.Sessions
            .Where(s => s.WorkspaceId is { } id && ended.Contains(id) && RepositoryPaths.Same(s.Repository ?? state.RepositoryPath, repository))
            .Select(s => s.SessionId)
            .ToHashSet();
        return sessions.Count == 0 ? state : state with { CancelledQuestions = [.. state.CancelledQuestions.Where(c => !sessions.Contains(c.Ask.SessionId))] };
    }

    // Its prompts go with it: nobody waits for their answer any more.
    private static (HubState, IReadOnlyList<HubChange>) EndSession(HubState state, AgentSessionEnded ended)
    {
        var (after, changes) = SetSession(state, ended.SessionId, before => before is null ? null
            : ended.IsIdle ? before with { State = AgentSessionState.Stopped, IsAsleep = true }
            : ended.Stopped ? before with { State = AgentSessionState.Stopped, IsAsleep = false, ExitCode = null, StdErrTail = null, At = ended.At }
            : before with { State = AgentSessionState.Failed, IsAsleep = false, ExitCode = ended.ExitCode, StdErrTail = ended.StdErrTail, At = ended.At });
        after = after with { Refused = [.. after.Refused.Where(p => p.Ask.SessionId != ended.SessionId)] };
        var gone = after.Permissions.Where(p => p.Ask.SessionId == ended.SessionId).ToList();
        if (gone.Count == 0)
        {
            return (after, changes);
        }

        var (dropped, drafts) = DropDrafts(after, gone, withdrawn: true, ended.At);
        return (
            dropped with { Permissions = [.. after.Permissions.Where(p => p.Ask.SessionId != ended.SessionId)] },
            [.. changes, .. gone.Select(p => new PermissionRemoved(p)), .. drafts]);
    }

    // An update that returns null (an input of a session the hub never saw open) changes nothing.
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

        // A changed pick keeps what was sent: the card shows it differs (after-send).
        var after = answers.Count == 0 ? null : new ReviewDraft(answers) { Sent = before?.Sent };
        return SetDraft(state, workspaceId, before, after);
    }

    // after-send: the picks stay and the draft records what was sent and when; a workspace that is not listed changes nothing.
    private static (HubState, IReadOnlyList<HubChange>) SetSent(HubState state, DraftSent sent)
    {
        if (!state.Workspaces.Any(w => string.Equals(w.Id, sent.WorkspaceId, StringComparison.Ordinal)))
        {
            return (state, []);
        }

        var before = state.Drafts.GetValueOrDefault(sent.WorkspaceId);
        var answers = new Dictionary<string, CardAnswer>(sent.Answers, StringComparer.Ordinal);
        var after = (before ?? new ReviewDraft(answers)) with { Sent = new SentAnswers(answers, sent.At) { Texts = sent.Texts } };
        return SetDraft(state, sent.WorkspaceId, before, after);
    }

    private static (HubState, IReadOnlyList<HubChange>) SetDraft(HubState state, string workspaceId, ReviewDraft? before, ReviewDraft? after)
    {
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
    /// <summary>agent 停下來了: permission prompts, failed sessions, review stops, terminal waits.</summary>
    Stops,

    /// <summary>要你決定: decision cards grouped by workspace.</summary>
    Decide,

    /// <summary>要你驗收: manual cases that the developer has not judged at HEAD.</summary>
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

/// <summary>A workspace waiting in a terminal session the app cannot answer (terminal-wait-rule), since <see cref="At"/>.</summary>
public sealed record TerminalWaitItem(WorkspaceInfo Workspace, DateTimeOffset? At) : InboxItem(Workspace.Id);

/// <summary>
/// A review stop that waits for the developer (stop-in-inbox decision); <see cref="LowConfidenceCount"/> is how many
/// items of the req are at <c>review: needed</c>, which a spec-mid stop asks about.
/// </summary>
public sealed record ReviewStopItem(WorkspaceInfo Workspace, ReviewStop Stop, int LowConfidenceCount) : InboxItem(Workspace.Id);

/// <summary>The decision cards of one workspace, in Open order (open-card-rule).</summary>
public sealed record DecisionGroupItem(WorkspaceInfo Workspace, IReadOnlyList<OpenView> Cards) : InboxItem(Workspace.Id);

/// <summary>A workspace with manual cases that the developer has not judged at HEAD (manual-phases decision).</summary>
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
    public static Inbox Build(HubState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var sessions = state.Sessions.ToDictionary(s => s.SessionId);
        var shown = state.ShownSessions.ToList();
        var elsewhere = state.Sessions.Except(shown).Select(s => s.SessionId).ToHashSet();
        var permissions = state.Permissions
            .Where(p => !elsewhere.Contains(p.Ask.SessionId))
            .Select(p => new PermissionItem(p, sessions.GetValueOrDefault(p.Ask.SessionId)?.WorkspaceId))
            .ToList();

        // failed-item-needs-workspace: nothing is left to restart. Its prompts stay: an agent that ended its own workspace
        // may still wait for an answer.
        var failed = shown.Where(s => s.State == AgentSessionState.Failed && !WorkspaceSessions.IsOfEnded(state, s)).Select(s => new FailedSessionItem(s)).ToList();
        var merged = state.Merged.ToHashSet(StringComparer.Ordinal);

        var decide = new List<DecisionGroupItem>();
        var verify = new List<VerifyItem>();
        var close = new List<CloseItem>();
        var stops = new List<ReviewStopItem>();
        var waits = new List<TerminalWaitItem>();
        var byWorkspace = new Dictionary<string, WorkspaceInboxCounts>(StringComparer.Ordinal);
        foreach (var workspace in state.Workspaces)
        {
            var detail = state.Details.GetValueOrDefault(workspace.Id);
            var cards = WorkspaceAttention.ToAnswer(state, workspace.Id, detail?.Req);
            var manual = WorkspaceAttention.ManualCasesWaiting(state, workspace, detail);
            var isMerged = merged.Contains(workspace.Id);
            var waiting = detail is null ? [] : ReviewStops.Waiting(detail.Stops, detail.StopAnswers);
            stops.AddRange(waiting.Select(s => new ReviewStopItem(workspace, s, WorkspaceAttention.LowConfidenceCount(detail!.Req))));

            // hide-style: the agent's own question is the one place to answer.
            var shownCards = WorkspaceSessions.AsksInTurn(state, workspace.Id) ? [] : cards;
            if (shownCards.Count > 0)
            {
                decide.Add(new DecisionGroupItem(workspace, shownCards));
            }

            if (manual.Count > 0)
            {
                verify.Add(new VerifyItem(workspace, manual));
            }

            if (isMerged)
            {
                close.Add(new CloseItem(workspace, detail?.Req?.Frontmatter.GetValueOrDefault("base")));
            }

            // terminal-wait-rule, inbox-section: a stop, a card or a 要你驗收 item already says what the workspace waits for,
            // also while the agent's question hides the card (terminal-wait-unchanged).
            if (WorkspaceSessions.TerminalAgentOf(state, workspace) is { Activity: AgentActivity.Waiting } wait
                && waiting.Count == 0 && cards.Count == 0 && manual.Count == 0)
            {
                waits.Add(new TerminalWaitItem(workspace, wait.At));
            }

            // Two repositories may have a workspace of this id (session-repository).
            var own = permissions.Where(p => sessions.GetValueOrDefault(p.Permission.Ask.SessionId) is { } asking && WorkspaceSessions.IsOf(state, asking, workspace.Id)).ToList();
            byWorkspace[workspace.Id] = new WorkspaceInboxCounts(
                shownCards.Count,
                own.Count,
                own.Any(p => p.Permission.Ask.Risk == PermissionRisk.Risky),
                manual.Count,
                isMerged,
                failed.Any(f => WorkspaceSessions.IsOf(state, f.Session, workspace.Id)));
        }

        // rail-count: each card counts, every other item once.
        var sections = new List<InboxSection>();
        Add(sections, InboxSectionKey.Stops, [.. permissions, .. failed, .. stops, .. waits], items => items.Count);
        Add(sections, InboxSectionKey.Decide, decide, items => items.Sum(i => ((DecisionGroupItem)i).Cards.Count));
        Add(sections, InboxSectionKey.Verify, verify, items => items.Count);
        Add(sections, InboxSectionKey.Close, close, items => items.Count);

        var ready = state.Loaded && state.Workspaces.All(w => state.Details.ContainsKey(w.Id));
        return new Inbox(sections, sections.Sum(s => s.Count), byWorkspace, ready);
    }

    private static void Add(List<InboxSection> sections, InboxSectionKey key, IReadOnlyList<InboxItem> items, Func<IReadOnlyList<InboxItem>, int> count)
    {
        if (items.Count > 0)
        {
            sections.Add(new InboxSection(key, items, count(items)));
        }
    }
}
