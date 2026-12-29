using System.Collections;
using System.Collections.Immutable;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Checks;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Review;

namespace Sforge.App.Core.Hub;

/// <summary>What the agents of a workspace are doing, as <c>sforge list</c> reports it (any other value reads as idle).</summary>
public enum AgentActivity
{
    Idle,
    Running,
    Waiting,
}

/// <summary>
/// One unfinished workspace of the opened repository. <see cref="ActivityUpdatedAt"/> is null when no session has
/// written its state yet.
/// </summary>
public sealed record WorkspaceInfo(
    string Id,
    string Title,
    string Type,
    string Phase,
    string Branch,
    string Path,
    AgentActivity Activity,
    DateTimeOffset? ActivityUpdatedAt)
{
    /// <summary>
    /// The sessions behind <see cref="Activity"/>, which merges them all, the app's own too; null when the CLI does not
    /// name them, and then nobody knows whose the merged state is.
    /// </summary>
    public ListedSessions? Sessions { get; init; }
}

/// <summary>One claude session of a workspace, as <c>sforge list</c> reports it.</summary>
public sealed record ListedSession(string? Id, AgentActivity Activity, DateTimeOffset? UpdatedAt)
{
    /// <summary>lead, or the role of the meeting room, such as ui-ux; null when the CLI does not say.</summary>
    public string? Role { get; init; }
}

/// <summary>The sessions of one workspace. Two with the same content are equal, so an unchanged row stays an unchanged row.</summary>
public sealed class ListedSessions(IEnumerable<ListedSession> sessions) : IReadOnlyList<ListedSession>, IEquatable<ListedSessions>
{
    private readonly ImmutableArray<ListedSession> _sessions = [.. sessions];

    public int Count => _sessions.Length;

    public ListedSession this[int index] => _sessions[index];

    public bool Equals(ListedSessions? other) => other is not null && _sessions.SequenceEqual(other._sessions);

    public override bool Equals(object? obj) => Equals(obj as ListedSessions);

    public override int GetHashCode()
    {
        var hash = default(HashCode);
        foreach (var session in _sessions)
        {
            hash.Add(session);
        }

        return hash.ToHashCode();
    }

    public IEnumerator<ListedSession> GetEnumerator() => ((IEnumerable<ListedSession>)_sessions).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// What <c>sforge req show</c> and <c>sforge verify list</c> last said about one workspace. A view is null until its
/// first successful read; <see cref="Error"/> is the message of the last read when it failed (the views stay as they
/// were) and null after a read succeeds. <see cref="ReadAt"/> is when the last read, successful or not, ended.
/// </summary>
public sealed record WorkspaceDetail(string WorkspaceId, ReqView? Req, VerifyList? Verify, DateTimeOffset ReadAt, string? Error)
{
    /// <summary>The lead's review stops, in file order (stop-data-flow decision); empty when it wrote none.</summary>
    public IReadOnlyList<ReviewStop> Stops { get; init; } = [];

    /// <summary>The developer's answers to <see cref="Stops"/>, in file order.</summary>
    public IReadOnlyList<ReviewStopAnswer> StopAnswers { get; init; } = [];

    /// <summary>The recorded manual checks that the lead has not heard of (undelivered-place decision).</summary>
    public CheckHandoff Handoff { get; init; } = CheckHandoff.None;

    /// <summary>The project's command that opens the program to check (setting-name decision); null when it has none.</summary>
    public string? RunCommand { get; init; }
}

/// <summary>
/// The app's shared state (hub-shape decision): one immutable snapshot that every screen reads. It holds the
/// workspace slice and, per workspace, its details, plus the app's agent sessions with their conversations.
/// </summary>
/// <param name="RepositoryPath">The opened repository, or null before one is opened.</param>
/// <param name="Workspaces">The workspaces in the order the CLI lists them.</param>
/// <param name="Loaded">True once a list of the opened repository has arrived.</param>
/// <param name="Refreshing">True from a list start until it is listed or fails.</param>
/// <param name="RefreshedAt">The time of the last list that succeeded.</param>
/// <param name="Error">The message of the last list when it failed; null after a list succeeds.</param>
public sealed record HubState(
    string? RepositoryPath,
    IReadOnlyList<WorkspaceInfo> Workspaces,
    bool Loaded,
    bool Refreshing,
    DateTimeOffset? RefreshedAt,
    string? Error)
{
    private static readonly IReadOnlyDictionary<string, WorkspaceDetail> NoDetails = new Dictionary<string, WorkspaceDetail>(StringComparer.Ordinal);
    private static readonly IReadOnlyDictionary<string, ReviewDraft> NoDrafts = new Dictionary<string, ReviewDraft>(StringComparer.Ordinal);

    private static readonly IReadOnlyDictionary<string, string> NoDenyReasons = new Dictionary<string, string>(StringComparer.Ordinal);
    private static readonly IReadOnlyDictionary<string, QuestionDraft> NoQuestionDrafts = new Dictionary<string, QuestionDraft>(StringComparer.Ordinal);

    private static readonly IReadOnlyDictionary<Guid, Transcript> NoTranscripts = new Dictionary<Guid, Transcript>();
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<RunningSubagent>> NoTerminalSubagents =
        new Dictionary<string, IReadOnlyList<RunningSubagent>>(StringComparer.OrdinalIgnoreCase);

    private static readonly IReadOnlyDictionary<string, Transcript> NoReadTranscripts = new Dictionary<string, Transcript>(StringComparer.OrdinalIgnoreCase);

    private static readonly IReadOnlyDictionary<string, DateTimeOffset> NoStoppedSessions = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);

    private static readonly IReadOnlyDictionary<string, RepositorySlice> NoOthers =
        new Dictionary<string, RepositorySlice>(RepositoryPaths.Comparer);

    public static HubState Empty { get; } = new(null, [], false, false, null, null);

    /// <summary>The repositories of the open group except the current one, by path; empty when no group is open.</summary>
    public IReadOnlyDictionary<string, RepositorySlice> Others { get; init; } = NoOthers;

    /// <summary>
    /// This snapshot as if <paramref name="repository"/> of the group were the current one, so that every rule that
    /// reads a snapshot works for it too; null when the hub does not hold it.
    /// </summary>
    /// <remarks>Of another repository it has only that one's sessions and their prompts.</remarks>
    public HubState? In(string repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        if (RepositoryPaths.Same(repository, RepositoryPath))
        {
            return this;
        }

        if (!Others.TryGetValue(repository, out var slice))
        {
            return null;
        }

        var sessions = Sessions.Where(s => RepositoryPaths.Same(s.Repository, repository)).ToList();
        var ids = sessions.Select(s => s.SessionId).ToHashSet();
        return SwitchTo(Others.Keys.First(r => RepositoryPaths.Same(r, repository)), slice) with
        {
            Refreshing = false,
            Sessions = sessions,
            Permissions = [.. Permissions.Where(p => ids.Contains(p.Ask.SessionId))],
        };
    }

    /// <summary>True when the current repository is one of the open group: a switch keeps its slice.</summary>
    internal bool InGroup { get; init; }

    /// <summary>
    /// How many workspaces of the current repository the app ended (ended-event decision). A read that began at another
    /// count may still have one of them, so it is late.
    /// </summary>
    internal int Ends { get; init; }

    /// <summary>What the current repository leaves behind when the app switches to another one of the group.</summary>
    internal RepositorySlice Slice => new(Workspaces, Loaded, RefreshedAt, Error, Details, Drafts, Merged, MergeError) { Ends = Ends };

    /// <summary>
    /// The sessions that the screens of the current repository list without naming a workspace (chats, new tasks, stops):
    /// all but those of the group's other repositories, which wait in their own repository.
    /// </summary>
    public IEnumerable<AgentSessionInfo> ShownSessions =>
        Others.Count == 0 ? Sessions : Sessions.Where(s => s.Repository is null || !Others.ContainsKey(s.Repository));

    /// <summary>
    /// True when the session belongs to the current repository. Only then its workspace id means one of
    /// <see cref="Workspaces"/> (session-repository decision).
    /// </summary>
    public bool Owns(AgentSessionInfo session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Repository is null || RepositoryPaths.Same(session.Repository, RepositoryPath);
    }

    /// <summary>This snapshot with <paramref name="slice"/> as the current repository and the current one as a slice of the group.</summary>
    internal HubState SwitchTo(string repository, RepositorySlice slice)
    {
        var others = new Dictionary<string, RepositorySlice>(Others, RepositoryPaths.Comparer);
        var inGroup = others.Remove(repository);
        if (InGroup && RepositoryPath is { } current)
        {
            others[current] = Slice;
        }

        return this with
        {
            RepositoryPath = repository,
            Workspaces = slice.Workspaces,
            Loaded = slice.Loaded,
            RefreshedAt = slice.RefreshedAt,
            Error = slice.Error,
            Details = slice.Details,
            Drafts = slice.Drafts,
            Merged = slice.Merged,
            MergeError = slice.MergeError,
            Ends = slice.Ends,
            Others = others,
            InGroup = inGroup,

            // A session without a repository is of the current one, which is another one from here on.
            Sessions = Sessions.Any(s => s.Repository is null) ? [.. Sessions.Select(s => s.Repository is null ? s with { Repository = RepositoryPath } : s)] : Sessions,
        };
    }

    internal HubState WithSlice(string repository, RepositorySlice slice) =>
        this with { Others = new Dictionary<string, RepositorySlice>(Others, RepositoryPaths.Comparer) { [repository] = slice } };

    /// <summary>The details of the listed workspaces that have been read, by workspace id.</summary>
    public IReadOnlyDictionary<string, WorkspaceDetail> Details { get; init; } = NoDetails;

    /// <summary>The permission prompts of app sessions that wait for the developer, in arrival order.</summary>
    public IReadOnlyList<PendingPermission> Permissions { get; init; } = [];

    /// <summary>
    /// The last answered AskUserQuestion prompt of each app session, until the session's next prompt (receipt decision);
    /// a withdrawn question or an answered permission leaves none.
    /// </summary>
    public IReadOnlyList<AnsweredQuestions> Receipts { get; init; } = [];

    /// <summary>The answers begun for waiting AskUserQuestion prompts, by request id (question-draft-store).</summary>
    public IReadOnlyDictionary<string, QuestionDraft> QuestionDrafts { get; init; } = NoQuestionDrafts;

    /// <summary>The reasons begun for denying waiting permission prompts, by request id (drafts-in-hub); an empty one has no entry.</summary>
    public IReadOnlyDictionary<string, string> DenyReasons { get; init; } = NoDenyReasons;

    /// <summary>The prompts that were withdrawn with an answer begun, until the developer closes them (cancelled-leaves).</summary>
    public IReadOnlyList<CancelledQuestions> CancelledQuestions { get; init; } = [];

    /// <summary>
    /// The permission prompts whose answer was refused because claude had withdrawn them (refused-in-hub), until 關閉 or
    /// the end of their session. Nothing waits on them.
    /// </summary>
    public IReadOnlyList<PendingPermission> Refused { get; init; } = [];

    /// <summary>The agent sessions the app started, in open order.</summary>
    public IReadOnlyList<AgentSessionInfo> Sessions { get; init; } = [];

    /// <summary>The conversations of <see cref="Sessions"/>, by session id (transcript-in-hub).</summary>
    public IReadOnlyDictionary<Guid, Transcript> Transcripts { get; init; } = NoTranscripts;

    /// <summary>The picked answers of decision cards, by workspace id; a workspace without an answer has no entry.</summary>
    public IReadOnlyDictionary<string, ReviewDraft> Drafts { get; init; } = NoDrafts;

    /// <summary>The workspaces in phase pr whose branch is merged into the base branch, in list order.</summary>
    public IReadOnlyList<string> Merged { get; init; } = [];

    /// <summary>The message of the last merge check's failed fetch; null when none failed.</summary>
    public string? MergeError { get; init; }

    /// <summary>
    /// When what waits in the workspaces began to, by repository and workspace, also of repositories that are not open
    /// (question-start decision); null while no <see cref="Hub.WaitStarts"/> keeps them. <see cref="WaitStartsReducer"/> reads it.
    /// </summary>
    internal ImmutableDictionary<string, ImmutableDictionary<string, ImmutableDictionary<string, DateTimeOffset>>>? WaitStarts { get; init; }

    /// <summary>
    /// The running background subagents of sessions the app did not start, by their session id as <c>sforge list</c>
    /// names it; a session without one has no entry (terminal-sessions decision).
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<RunningSubagent>> TerminalSubagents { get; init; } = NoTerminalSubagents;

    /// <summary>
    /// The conversations of the listed sessions that the app did not start, by their session id, as far as Claude Code's
    /// files were read (role-data decision).
    /// </summary>
    public IReadOnlyDictionary<string, Transcript> ReadTranscripts { get; init; } = NoReadTranscripts;

    /// <summary>
    /// When the app stopped sessions that it did not start, by their session id. <see cref="WorkspaceSessions.ActivityOf(HubState, ListedSession)"/>
    /// reads it (stopped-role-state decision).
    /// </summary>
    public IReadOnlyDictionary<string, DateTimeOffset> StoppedSessions { get; init; } = NoStoppedSessions;
}

/// <summary>The running subagents of a session the app did not start were read from its transcript.</summary>
public sealed record TerminalSubagentsRead(string SessionId, IReadOnlyList<RunningSubagent> Running, DateTimeOffset At) : HubInput(At);

/// <summary>What one input changed, for subscribers that animate or update in place.</summary>
public abstract record HubChange;

public sealed record RepositoryChanged(string? Path) : HubChange;

public sealed record WorkspaceAdded(WorkspaceInfo Workspace) : HubChange;

public sealed record WorkspaceChanged(WorkspaceInfo Before, WorkspaceInfo After) : HubChange;

public sealed record WorkspaceRemoved(WorkspaceInfo Workspace) : HubChange;

/// <summary>A workspace's details: <see cref="Before"/> is null when added, <see cref="After"/> null when removed.</summary>
public sealed record DetailChanged(string WorkspaceId, WorkspaceDetail? Before, WorkspaceDetail? After) : HubChange;

/// <summary>Something a source tells the hub; each carries the time it happened (APP-24 records these later).</summary>
public abstract record HubInput(DateTimeOffset At);

/// <summary>
/// What a source read of the current repository. The app may have switched while it read: a result that names another
/// repository, or that began before the app ended a workspace, came too late and changes nothing.
/// </summary>
public abstract record SourceInput(DateTimeOffset At) : HubInput(At)
{
    /// <summary>The repository that was read; null for the current one.</summary>
    public string? Repository { get; init; }

    /// <summary>The <see cref="HubState.Ends"/> when the read began; null for a read that no end makes late.</summary>
    internal int? Ends { get; init; }

    internal bool IsLate(HubState state) =>
        (Repository is not null && !RepositoryPaths.Same(Repository, state.RepositoryPath)) || (Ends is not null && Ends != state.Ends);
}

public sealed record RepositoryOpened(string Path, DateTimeOffset At) : HubInput(At);

public sealed record ListStarted(DateTimeOffset At) : SourceInput(At);

public sealed record WorkspacesListed(IReadOnlyList<WorkspaceInfo> Workspaces, DateTimeOffset At) : SourceInput(At);

public sealed record ListFailed(string Message, DateTimeOffset At) : SourceInput(At);

/// <summary>
/// The app closed or abandoned a workspace: it leaves the hub at once, in the current repository or in another one of the
/// group, and the sources that follow <see cref="Repository"/> read it again (ended-event decision).
/// </summary>
public sealed record WorkspaceEnded(string Repository, string WorkspaceId, DateTimeOffset At) : HubInput(At);

/// <summary>A read of one workspace ended; a null view was not read this time and keeps its previous value.</summary>
public sealed record DetailsRead(string WorkspaceId, ReqView? Req, VerifyList? Verify, DateTimeOffset At) : SourceInput(At)
{
    /// <summary>The review stops read with the details; null keeps the previous ones.</summary>
    public IReadOnlyList<ReviewStop>? Stops { get; init; }

    /// <summary>The answers read with the details; null keeps the previous ones.</summary>
    public IReadOnlyList<ReviewStopAnswer>? StopAnswers { get; init; }

    /// <summary>The handoff read with the details; null keeps the previous one.</summary>
    public CheckHandoff? Handoff { get; init; }

    /// <summary>The run command read with the details; null when the project has none.</summary>
    public string? RunCommand { get; init; }
}

/// <summary>
/// The review stops and answers of one workspace were read again without its other details: the app wrote an answer.
/// It changes nothing before the workspace has details.
/// </summary>
public sealed record ReviewStopsRead(
    string WorkspaceId, IReadOnlyList<ReviewStop> Stops, IReadOnlyList<ReviewStopAnswer> StopAnswers, DateTimeOffset At) : SourceInput(At);

/// <summary>
/// The app wrote or cleared the handoff of a workspace (handoff-state decision), so every page follows at once and not with
/// the next read. <see cref="Repository"/> is the workspace's own: the developer may have switched since.
/// </summary>
public sealed record CheckHandoffChanged(string? Repository, string WorkspaceId, CheckHandoff Handoff, DateTimeOffset At) : HubInput(At);

/// <summary>A read of one workspace failed; its previous views stay.</summary>
public sealed record DetailsFailed(string WorkspaceId, string Message, DateTimeOffset At) : SourceInput(At);

/// <summary>The new snapshot and what the input changed in it.</summary>
public sealed class HubChangedEventArgs(HubState state, IReadOnlyList<HubChange> changes, HubInput? input = null) : EventArgs
{
    /// <summary>The input that was applied (the session history and, later, APP-24's recording read it).</summary>
    public HubInput? Input { get; } = input;

    /// <summary>
    /// True when the input touched one conversation only, and not whether its agent works. These come many times a
    /// second while an agent works, so screens that show nothing of a conversation skip them. A change of the running
    /// subagents or commands changes whether the workspace works, and a chat that links to its workspace on entering the
    /// worktree (link-on-enter) changes what every workspace screen shows.
    /// </summary>
    public bool IsConversationOnly =>
        Input is ChatEventReceived { Event: not (SubagentsChanged or BackgroundCommandsChanged) } or MessageSent or TranscriptRead && !Changes.Any(c => c is TurnChanged or AgentSessionChanged);

    public HubState State { get; } = state;

    public IReadOnlyList<HubChange> Changes { get; } = changes;
}
