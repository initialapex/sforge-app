using Sforge.App.Core.Chat;
using Sforge.App.Core.Checks;

namespace Sforge.App.Core.Hub;

/// <summary>Applies one input to a snapshot: the only place the hub's state changes.</summary>
public static class HubReducer
{
    public static (HubState State, IReadOnlyList<HubChange> Changes) Apply(HubState state, HubInput input)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(input);
        var (after, changes) = ApplyInput(state, input);
        after = after.Refused.Count == 0 ? after : DropRefused(after);
        return (WaitStartsReducer.Follow(state, after, input.At), changes);
    }

    private static (HubState State, IReadOnlyList<HubChange> Changes) ApplyInput(HubState state, HubInput input) =>
        input switch
        {
            SourceInput source when source.IsLate(state) => (state, []),
            RepositoryOpened opened => WithPrune(OpenRepository(state, opened)),
            ListStarted => (state with { Refreshing = true }, []),
            WorkspacesListed listed => WithPrune(LinkChats(List(state, listed))),
            WorkspaceEnded ended => EndWorkspace(state, ended),
            ListFailed failed => (state with { Refreshing = false, Error = failed.Message }, []),
            DetailsRead read => WithPrune(SetDetail(state, read.WorkspaceId, before => new WorkspaceDetail(
                read.WorkspaceId, read.Req ?? before?.Req, read.Verify ?? before?.Verify, read.At, null)
            {
                Stops = read.Stops ?? before?.Stops ?? [],
                StopAnswers = read.StopAnswers ?? before?.StopAnswers ?? [],
                Handoff = read.Handoff ?? before?.Handoff ?? CheckHandoff.None,
                RunCommand = read.RunCommand,
            })),
            DetailsFailed failed => SetDetail(state, failed.WorkspaceId, before => new WorkspaceDetail(
                failed.WorkspaceId, before?.Req, before?.Verify, failed.At, failed.Message)
            {
                Stops = before?.Stops ?? [],
                StopAnswers = before?.StopAnswers ?? [],
                Handoff = before?.Handoff ?? CheckHandoff.None,
                RunCommand = before?.RunCommand,
            }),
            ReviewStopsRead read => state.Details.ContainsKey(read.WorkspaceId)
                ? SetDetail(state, read.WorkspaceId, before => before! with { Stops = read.Stops, StopAnswers = read.StopAnswers })
                : (state, []),
            CheckHandoffChanged changed => SetHandoff(state, changed),
            PermissionRequested or PermissionResolved or RefusedPermissionDismissed or AgentSessionOpened or AgentSessionEnded => ApplyToBoth(state, input),
            ChatEventReceived { Event: WorktreeEntered entered } => EnterWorktree(state, entered),
            ChatEventReceived { Event: TurnCompleted } => EndTurn(state, input),
            MessageSent or ChatEventReceived or SessionRestored or AgentPauseDismissed or AgentStoppedByDeveloper or TranscriptRead => TranscriptReducer.Apply(state, input),
            AgentFailureDismissed or ChatHidden or PendingTaskRemoved or TaskDispatched or MergesChecked or MergeCheckFailed
                or QuestionDraftSet or QuestionDraftEdited or DenyReasonSet or CancelledQuestionsDismissed => InboxReducer.Apply(state, input),
            DraftInput draft => ApplyDraft(state, draft),
            ChatDeleted deleted => DeleteChat(state, deleted),
            ListedSessionStopped stopped => (
                state with { StoppedSessions = new Dictionary<string, DateTimeOffset>(state.StoppedSessions, StringComparer.OrdinalIgnoreCase) { [stopped.SessionId] = stopped.At } },
                []),
            TerminalSubagentsRead read => SetTerminalSubagents(state, read),
            GroupOpened opened => OpenGroup(state, opened),
            GroupClosed => (state with { Others = HubState.Empty.Others, InGroup = false }, []),
            RepositoryRead read => ReadRepository(state, read),
            WaitStartsKept => (state with { WaitStarts = state.WaitStarts ?? WaitStartsReducer.Empty }, []),
            WaitStartsRestored restored => (WaitStartsReducer.Restore(state, restored), []),
            _ => throw new ArgumentException($"The hub does not know the input {input.GetType().Name}.", nameof(input)),
        };

    // Prompts and the opening and end of a session belong to the inbox and to the conversation. The inbox's changes name
    // what happened (the prompt, the session), so the conversation's entry is not listed a second time.
    private static (HubState, IReadOnlyList<HubChange>) ApplyToBoth(HubState state, HubInput input) =>
        InboxReducer.Apply(TranscriptReducer.Apply(state, input).State, input);

    // A refused card goes with its workspace, by whatever list first misses it (refused-in-hub).
    private static HubState DropRefused(HubState state)
    {
        foreach (var refused in state.Refused.Where(p => state.Sessions.FirstOrDefault(s => s.SessionId == p.Ask.SessionId) is { } session
            && (session.Repository is { } repository ? state.In(repository) : state) is { } home && WorkspaceSessions.IsOfEnded(home, session)))
        {
            (state, _) = ApplyToBoth(state, new RefusedPermissionDismissed(refused.Ask.RequestId, refused.At));
        }

        return state;
    }

    // The end of a turn is the conversation's, and a new task that handed its work on is done with it (dispatched-rule).
    private static (HubState, IReadOnlyList<HubChange>) EndTurn(HubState state, HubInput input)
    {
        var (told, changes) = TranscriptReducer.Apply(state, input);
        var (after, more) = InboxReducer.Apply(told, input);
        return (after, more.Count == 0 ? changes : [.. changes, .. more]);
    }

    // The answers of another repository of the group go to its slice: the developer switched while they were sent. A
    // repository that the hub no longer holds keeps no drafts.
    private static (HubState, IReadOnlyList<HubChange>) ApplyDraft(HubState state, DraftInput draft)
    {
        if (draft.Repository is not { } repository || RepositoryPaths.Same(repository, state.RepositoryPath))
        {
            return InboxReducer.Apply(state, draft);
        }

        if (state.In(repository) is not { } home || InboxReducer.Apply(home, draft) is not { Changes.Count: > 0 } applied)
        {
            return (state, []);
        }

        return (state.WithSlice(repository, applied.State.Slice), [new SliceChanged(home.RepositoryPath!)]);
    }

    // It changes nothing before the workspace has details: the first read brings it.
    private static (HubState, IReadOnlyList<HubChange>) SetHandoff(HubState state, CheckHandoffChanged changed)
    {
        var home = changed.Repository is { } repository ? state.In(repository) : state;
        if (home?.Details.ContainsKey(changed.WorkspaceId) != true)
        {
            return (state, []);
        }

        var applied = SetDetail(home, changed.WorkspaceId, before => before! with { Handoff = changed.Handoff });
        return ReferenceEquals(home, state)
            ? applied
            : (state.WithSlice(changed.Repository!, applied.State.Slice), [new SliceChanged(home.RepositoryPath!)]);
    }

    // A new list or new details may take drafts and merges with them; their changes follow the list's and details'.
    private static (HubState State, IReadOnlyList<HubChange> Changes) WithPrune((HubState State, IReadOnlyList<HubChange> Changes) applied)
    {
        var (state, changes) = InboxReducer.Prune(applied.State);
        return changes.Count == 0 ? (state, applied.Changes) : (state, [.. applied.Changes, .. changes]);
    }

    // The slices of the repositories that stay in the group stay.
    private static (HubState, IReadOnlyList<HubChange>) OpenGroup(HubState state, GroupOpened opened)
    {
        var others = new Dictionary<string, RepositorySlice>(RepositoryPaths.Comparer);
        foreach (var repository in opened.Repositories.Where(r => !RepositoryPaths.Same(r, state.RepositoryPath)))
        {
            others[repository] = state.Others.GetValueOrDefault(repository) ?? RepositorySlice.Empty;
        }

        return (state with { Others = others, InGroup = opened.Repositories.Any(r => RepositoryPaths.Same(r, state.RepositoryPath)) }, []);
    }

    // A feed that has not listed its repository yet, or cannot, says nothing about what the slice holds from before. A
    // workspace whose details it has not read again keeps the old ones, so that its cards do not go away and come back.
    private static (HubState, IReadOnlyList<HubChange>) ReadRepository(HubState state, RepositoryRead read)
    {
        if (!state.Others.TryGetValue(read.Repository, out var slice) || (read.Ends is not null && read.Ends != slice.Ends))
        {
            return (state, []);
        }

        if (read.Loaded)
        {
            state = InboxReducer.DropCancelled(state, read.Repository, slice.Workspaces.Select(w => w.Id).Except(read.Workspaces.Select(w => w.Id)));
        }

        slice = !read.Loaded ? slice with { Error = read.Error } : slice with
        {
            Workspaces = read.Workspaces,
            Loaded = true,
            RefreshedAt = read.RefreshedAt,
            Error = read.Error,
            Details = read.Workspaces.Select(w => w.Id).Distinct(StringComparer.Ordinal)
                .Select(id => (Id: id, Detail: read.Details.GetValueOrDefault(id) ?? slice.Details.GetValueOrDefault(id)))
                .Where(d => d.Detail is not null)
                .ToDictionary(d => d.Id, d => d.Detail!, StringComparer.Ordinal),
            Merged = read.Merged ?? [.. read.Workspaces.Where(MergeSource.IsPr).Select(w => w.Id).Where(slice.Merged.Contains)],
            MergeError = read.Merged is null ? slice.MergeError : null,
        };
        state = state.WithSlice(read.Repository, slice);
        var pruned = InboxReducer.Prune(state.In(read.Repository)!).State;
        state = state.WithSlice(read.Repository, pruned.Slice);
        return LinkChats((state, [new SliceChanged(pruned.RepositoryPath!)]), read.Repository);
    }

    // Paths on Windows compare without case; the same repository again changes nothing. One of the open group shows what
    // its slice holds at once, and the one that was current becomes a slice; any other starts empty. Its drafts and merges
    // are still those of the old one here: the prune that follows drops them and says so.
    private static (HubState, IReadOnlyList<HubChange>) OpenRepository(HubState state, RepositoryOpened opened)
    {
        if (RepositoryPaths.Same(state.RepositoryPath, opened.Path))
        {
            return (state, []);
        }

        List<HubChange> changes = [new RepositoryChanged(opened.Path)];
        changes.AddRange(state.Workspaces.Select(w => new WorkspaceRemoved(w)));
        changes.AddRange(state.Details.Values.Select(d => new DetailChanged(d.WorkspaceId, d, null)));
        var slice = state.Others.GetValueOrDefault(opened.Path)
            ?? RepositorySlice.Empty with { Drafts = state.Drafts, Merged = state.Merged, MergeError = state.MergeError };
        changes.AddRange(slice.Workspaces.Select(w => new WorkspaceAdded(w)));
        changes.AddRange(slice.Details.Values.Select(d => new DetailChanged(d.WorkspaceId, null, d)));
        return (state.SwitchTo(opened.Path, slice), changes);
    }

    // The details of workspaces the list no longer has go with them, after the workspace changes.
    private static (HubState, IReadOnlyList<HubChange>) List(HubState state, WorkspacesListed listed)
    {
        var changes = Diff(state.Workspaces, listed.Workspaces);
        var listedIds = listed.Workspaces.Select(w => w.Id).ToHashSet(StringComparer.Ordinal);
        var gone = state.Details.Values.Where(d => !listedIds.Contains(d.WorkspaceId)).ToList();
        var details = state.Details;
        if (gone.Count > 0)
        {
            details = state.Details.Where(p => listedIds.Contains(p.Key)).ToDictionary(StringComparer.Ordinal);
            changes.AddRange(gone.Select(d => new DetailChanged(d.WorkspaceId, d, null)));
        }

        state = InboxReducer.DropCancelled(state, state.RepositoryPath, state.Workspaces.Select(w => w.Id).Where(id => !listedIds.Contains(id)));
        return (
            state with { Workspaces = listed.Workspaces, Loaded = true, Refreshing = false, RefreshedAt = listed.At, Error = null, Details = details },
            changes);
    }

    // ended-event: the workspace leaves its own repository only; another one of the group may have one of the same id. The
    // end counts also when the list does not have the workspace yet: a list on its way may.
    private static (HubState, IReadOnlyList<HubChange>) EndWorkspace(HubState state, WorkspaceEnded ended)
    {
        state = InboxReducer.DropCancelled(state, ended.Repository, [ended.WorkspaceId]);
        if (state.In(ended.Repository) is not { } home)
        {
            return (state, []);
        }

        var gone = home.Workspaces.Where(w => string.Equals(w.Id, ended.WorkspaceId, StringComparison.Ordinal)).ToList();
        List<HubChange> changes = [.. gone.Select(w => new WorkspaceRemoved(w))];
        home = home with { Ends = home.Ends + 1 };
        if (gone.Count > 0)
        {
            home = home with { Workspaces = [.. home.Workspaces.Where(w => !gone.Contains(w))] };
        }

        if (home.Details.GetValueOrDefault(ended.WorkspaceId) is { } detail)
        {
            home = home with { Details = home.Details.Where(p => p.Key != ended.WorkspaceId).ToDictionary(StringComparer.Ordinal) };
            changes.Add(new DetailChanged(ended.WorkspaceId, detail, null));
        }

        var applied = WithPrune((home, changes));
        return RepositoryPaths.Same(ended.Repository, state.RepositoryPath)
            ? applied
            : (state.WithSlice(ended.Repository, applied.State.Slice), applied.Changes.Count == 0 ? [] : [new SliceChanged(home.RepositoryPath!)]);
    }

    // chat-link: a chat without a workspace that the list names under a workspace, by its own id or one its claude
    // reported, or whose lead entered the workspace's worktree (link-on-enter), is that workspace's conversation from now on.
    // The list is that of the given repository (null: the current one), and only its own chats link by it.
    private static (HubState, IReadOnlyList<HubChange>) LinkChats((HubState State, IReadOnlyList<HubChange> Changes) listed, string? repository = null)
    {
        var state = listed.State;
        var home = repository is null ? state : state.In(repository)!;
        var sessions = state.Sessions.ToList();
        var changes = new List<HubChange>();
        foreach (var chat in home.Sessions.Where(s => s is { IsChat: true, WorkspaceId: null } && home.Owns(s)))
        {
            if ((home.Workspaces.FirstOrDefault(w => w.Sessions?.Any(s => s.Id is { } id && WorkspaceSessions.IsIdOf(state, chat, id)) == true)
                    ?? WorkspaceIn(home, chat.EnteredWorktree)) is not { } workspace)
            {
                continue;
            }

            var linked = chat with { WorkspaceId = workspace.Id };
            sessions[sessions.IndexOf(chat)] = linked;
            changes.Add(new AgentSessionChanged(chat, linked));
            changes.Add(new ChatLinked(chat.SessionId, workspace.Id));
        }

        return changes.Count == 0 ? listed : (state with { Sessions = sessions }, [.. listed.Changes, .. changes]);
    }

    // link-on-enter, chats-only: an unlinked chat whose lead entered a listed workspace's worktree links to it at once;
    // one the list does not have yet keeps the path for the next list. Any other session stays where it is.
    private static (HubState, IReadOnlyList<HubChange>) EnterWorktree(HubState state, WorktreeEntered entered)
    {
        var index = state.Sessions.ToList().FindIndex(s => s.SessionId == entered.SessionId);
        if (index < 0 || state.Sessions[index] is not { IsChat: true, WorkspaceId: null } chat)
        {
            return (state, []);
        }

        var home = state.Owns(chat) ? state : state.In(chat.Repository!);
        var after = home is not null && WorkspaceIn(home, entered.Path) is { } workspace
            ? chat with { WorkspaceId = workspace.Id }
            : chat with { EnteredWorktree = entered.Path };
        if (after == chat)
        {
            return (state, []);
        }

        var sessions = state.Sessions.ToList();
        sessions[index] = after;
        List<HubChange> changes = [new AgentSessionChanged(chat, after)];
        if (after.WorkspaceId is { } linked)
        {
            changes.Add(new ChatLinked(chat.SessionId, linked));
        }

        return (state with { Sessions = sessions }, changes);
    }

    // The listed workspace whose worktree is the path: full paths, either separator, no trailing one, any case.
    private static WorkspaceInfo? WorkspaceIn(HubState state, string? path) =>
        RepositoryPaths.FullPathOf(path) is { } full
            ? state.Workspaces.FirstOrDefault(w => string.Equals(RepositoryPaths.FullPathOf(w.Path), full, StringComparison.OrdinalIgnoreCase))
            : null;

    // A deleted chat leaves with its conversation, its prompts, which nobody answers any more, and what was written for them.
    private static (HubState, IReadOnlyList<HubChange>) DeleteChat(HubState state, ChatDeleted deleted)
    {
        var sessionId = deleted.SessionId;
        if (!state.Sessions.Any(s => s.SessionId == sessionId))
        {
            return (state, []);
        }

        var gone = state.Permissions.Where(p => p.Ask.SessionId == sessionId).ToList();
        (state, var drafts) = InboxReducer.DropDrafts(state, gone, withdrawn: false, deleted.At);
        return (
            state with
            {
                CancelledQuestions = [.. state.CancelledQuestions.Where(c => c.Ask.SessionId != sessionId)],
                Sessions = [.. state.Sessions.Where(s => s.SessionId != sessionId)],
                Transcripts = state.Transcripts.Where(p => p.Key != sessionId).ToDictionary(),
                Permissions = [.. state.Permissions.Where(p => p.Ask.SessionId != sessionId)],
                Refused = [.. state.Refused.Where(p => p.Ask.SessionId != sessionId)],
            },
            [.. gone.Select(p => new PermissionRemoved(p)), .. drafts]);
    }

    // A session without running subagents has no entry; the same list again changes nothing.
    private static (HubState, IReadOnlyList<HubChange>) SetTerminalSubagents(HubState state, TerminalSubagentsRead read)
    {
        var before = state.TerminalSubagents.GetValueOrDefault(read.SessionId) ?? [];
        if (before.SequenceEqual(read.Running))
        {
            return (state, []);
        }

        var subagents = new Dictionary<string, IReadOnlyList<RunningSubagent>>(state.TerminalSubagents, StringComparer.OrdinalIgnoreCase);
        if (read.Running.Count == 0)
        {
            subagents.Remove(read.SessionId);
        }
        else
        {
            subagents[read.SessionId] = [.. read.Running];
        }

        return (state with { TerminalSubagents = subagents }, []);
    }

    // A detail input for a workspace that is not listed (gone, or of another repository) changes nothing.
    private static (HubState State, IReadOnlyList<HubChange> Changes) SetDetail(HubState state, string id, Func<WorkspaceDetail?, WorkspaceDetail> update)
    {
        if (!state.Workspaces.Any(w => string.Equals(w.Id, id, StringComparison.Ordinal)))
        {
            return (state, []);
        }

        var before = state.Details.GetValueOrDefault(id);
        var after = update(before);
        var details = new Dictionary<string, WorkspaceDetail>(state.Details, StringComparer.Ordinal) { [id] = after };
        return (state with { Details = details }, [new DetailChanged(id, before, after)]);
    }

    // The old list in order (changed or removed), then the new workspaces in the new list's order.
    private static List<HubChange> Diff(IReadOnlyList<WorkspaceInfo> before, IReadOnlyList<WorkspaceInfo> after)
    {
        var next = new Dictionary<string, WorkspaceInfo>(StringComparer.Ordinal);
        foreach (var workspace in after)
        {
            next.TryAdd(workspace.Id, workspace);
        }

        var known = new HashSet<string>(StringComparer.Ordinal);
        var changes = new List<HubChange>();
        foreach (var old in before)
        {
            known.Add(old.Id);
            if (!next.TryGetValue(old.Id, out var now))
            {
                changes.Add(new WorkspaceRemoved(old));
            }
            else if (old != now)
            {
                changes.Add(new WorkspaceChanged(old, now));
            }
        }

        changes.AddRange(after.Where(w => known.Add(w.Id)).Select(w => new WorkspaceAdded(w)));
        return changes;
    }
}

/// <summary>
/// The app's state hub (APP-17, APP-24): sources hand it inputs, screens subscribe to <see cref="Changed"/>. Inputs
/// are applied on the SynchronizationContext the hub was created on (inline when there is none), so handlers run
/// on that thread in input order.
/// </summary>
public sealed class ForgeHub(SynchronizationContext? context)
{
    private readonly object _apply = new();
    private HubState _state = HubState.Empty;

    public event EventHandler<HubChangedEventArgs>? Changed;

    public HubState State => Volatile.Read(ref _state);

    /// <summary>Applies the input now when on the hub's context (or it has none), otherwise posts it there.</summary>
    public void Apply(HubInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (context is null || SynchronizationContext.Current == context)
        {
            ApplyNow(input);
        }
        else
        {
            context.Post(_ => ApplyNow(input), null);
        }
    }

    // Without a context, sources apply from their own threads: one input at a time, so none is lost and handlers
    // still see the inputs in order.
    private void ApplyNow(HubInput input)
    {
        lock (_apply)
        {
            var (state, changes) = HubReducer.Apply(_state, input);
            Volatile.Write(ref _state, state);
            Changed?.Invoke(this, new HubChangedEventArgs(state, changes, input));
        }
    }
}
