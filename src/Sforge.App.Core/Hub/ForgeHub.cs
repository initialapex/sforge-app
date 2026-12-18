using Sforge.App.Core.Chat;

namespace Sforge.App.Core.Hub;

/// <summary>Applies one input to a snapshot: the only place the hub's state changes.</summary>
public static class HubReducer
{
    public static (HubState State, IReadOnlyList<HubChange> Changes) Apply(HubState state, HubInput input)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(input);
        return input switch
        {
            RepositoryOpened opened => WithPrune(OpenRepository(state, opened)),
            ListStarted => (state with { Refreshing = true }, []),
            WorkspacesListed listed => WithPrune(LinkChats(List(state, listed))),
            ListFailed failed => (state with { Refreshing = false, Error = failed.Message }, []),
            DetailsRead read => WithPrune(SetDetail(state, read.WorkspaceId, before => new WorkspaceDetail(
                read.WorkspaceId, read.Req ?? before?.Req, read.Verify ?? before?.Verify, read.At, null))),
            DetailsFailed failed => SetDetail(state, failed.WorkspaceId, before => new WorkspaceDetail(
                failed.WorkspaceId, before?.Req, before?.Verify, failed.At, failed.Message)),
            PermissionRequested or PermissionResolved or AgentSessionOpened or AgentSessionEnded => ApplyToBoth(state, input),
            ChatEventReceived { Event: WorktreeEntered entered } => EnterWorktree(state, entered),
            MessageSent or ChatEventReceived or SessionRestored => TranscriptReducer.Apply(state, input),
            AgentFailureDismissed or ChatHidden or DraftAnswerSet or DraftAnswerCleared or DraftSent or MergesChecked or MergeCheckFailed => InboxReducer.Apply(state, input),
            ChatDeleted deleted => DeleteChat(state, deleted.SessionId),
            PendingTaskRemoved => throw new NotImplementedException(),
            TerminalSubagentsRead read => SetTerminalSubagents(state, read),
            _ => throw new ArgumentException($"The hub does not know the input {input.GetType().Name}.", nameof(input)),
        };
    }

    // Prompts and the opening and end of a session belong to the inbox and to the conversation. The inbox's changes name
    // what happened (the prompt, the session), so the conversation's entry is not listed a second time.
    private static (HubState, IReadOnlyList<HubChange>) ApplyToBoth(HubState state, HubInput input) =>
        InboxReducer.Apply(TranscriptReducer.Apply(state, input).State, input);

    // A new list or new details may take drafts and merges with them; their changes follow the list's and details'.
    private static (HubState, IReadOnlyList<HubChange>) WithPrune((HubState State, IReadOnlyList<HubChange> Changes) applied)
    {
        var (state, changes) = InboxReducer.Prune(applied.State);
        return changes.Count == 0 ? (state, applied.Changes) : (state, [.. applied.Changes, .. changes]);
    }

    // Paths on Windows compare without case; the same repository again changes nothing.
    private static (HubState, IReadOnlyList<HubChange>) OpenRepository(HubState state, RepositoryOpened opened)
    {
        if (string.Equals(state.RepositoryPath, opened.Path, StringComparison.OrdinalIgnoreCase))
        {
            return (state, []);
        }

        List<HubChange> changes = [new RepositoryChanged(opened.Path)];
        changes.AddRange(state.Workspaces.Select(w => new WorkspaceRemoved(w)));
        changes.AddRange(state.Details.Values.Select(d => new DetailChanged(d.WorkspaceId, d, null)));
        return (
            state with
            {
                RepositoryPath = opened.Path,
                Workspaces = [],
                Loaded = false,
                RefreshedAt = null,
                Error = null,
                Details = new Dictionary<string, WorkspaceDetail>(StringComparer.Ordinal),
            },
            changes);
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

        return (
            state with { Workspaces = listed.Workspaces, Loaded = true, Refreshing = false, RefreshedAt = listed.At, Error = null, Details = details },
            changes);
    }

    // chat-link: a chat without a workspace that the list names under a workspace, by its own id or one its claude
    // reported, or whose lead entered the workspace's worktree (link-on-enter), is that workspace's conversation from now on.
    private static (HubState, IReadOnlyList<HubChange>) LinkChats((HubState State, IReadOnlyList<HubChange> Changes) listed)
    {
        var state = listed.State;
        var sessions = state.Sessions.ToList();
        var changes = new List<HubChange>();
        for (var i = 0; i < sessions.Count; i++)
        {
            var chat = sessions[i];
            if (chat is not { IsChat: true, WorkspaceId: null }
                || (state.Workspaces.FirstOrDefault(w => w.Sessions?.Any(s => s.Id is { } id && WorkspaceSessions.IsIdOf(state, chat, id)) == true)
                    ?? WorkspaceIn(state, chat.EnteredWorktree)) is not { } workspace)
            {
                continue;
            }

            sessions[i] = chat with { WorkspaceId = workspace.Id };
            changes.Add(new AgentSessionChanged(chat, sessions[i]));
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

        var after = WorkspaceIn(state, entered.Path) is { } workspace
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
        FullPathOf(path) is { } full
            ? state.Workspaces.FirstOrDefault(w => string.Equals(FullPathOf(w.Path), full, StringComparison.OrdinalIgnoreCase))
            : null;

    private static string? FullPathOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Replace('\\', '/'))).Replace('\\', '/');
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // A path that is no path names no workspace.
            return null;
        }
    }

    // A deleted chat leaves with its conversation and its prompts, which nobody answers any more.
    private static (HubState, IReadOnlyList<HubChange>) DeleteChat(HubState state, Guid sessionId)
    {
        if (!state.Sessions.Any(s => s.SessionId == sessionId))
        {
            return (state, []);
        }

        var gone = state.Permissions.Where(p => p.Ask.SessionId == sessionId).ToList();
        return (
            state with
            {
                Sessions = [.. state.Sessions.Where(s => s.SessionId != sessionId)],
                Transcripts = state.Transcripts.Where(p => p.Key != sessionId).ToDictionary(),
                Permissions = [.. state.Permissions.Where(p => p.Ask.SessionId != sessionId)],
            },
            [.. gone.Select(p => new PermissionRemoved(p))]);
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
    private static (HubState, IReadOnlyList<HubChange>) SetDetail(HubState state, string id, Func<WorkspaceDetail?, WorkspaceDetail> update)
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
