using Sforge.App.Core.Review;

namespace Sforge.App.Core.Hub;

/// <summary>What a row of the work list stands for.</summary>
public enum WorkRowKind
{
    Workspace,

    /// <summary>A chat without a workspace that waits for the developer.</summary>
    Chat,

    /// <summary>A new task whose chat has not opened its workspace yet.</summary>
    NewTask,
}

/// <summary>
/// One row of the work list. <see cref="WorkspaceId"/> is set for a workspace, <see cref="SessionId"/> for the other
/// kinds. <see cref="Section"/> says how urgent the row is; null when nothing waits.
/// </summary>
public sealed record WorkRow(WorkRowKind Kind, string? WorkspaceId, Guid? SessionId, InboxSectionKey? Section, SessionActivity Activity)
{
    /// <summary>The most urgent thing that waits; null when nothing does, which <see cref="Attention"/> may still say.</summary>
    public InboxItem? Item { get; init; }

    /// <summary>What else waits in the same row, most urgent first.</summary>
    public IReadOnlyList<InboxItem> Others { get; init; } = [];

    /// <summary>The state of a workspace, which also says what waits when no <see cref="Item"/> does; null for the other kinds.</summary>
    public WorkspaceAttention? Attention { get; init; }

    /// <summary>How the agent of the row stopped, when nothing waits; null otherwise (paused-state decision).</summary>
    public AgentPause? Pause { get; init; }

    /// <summary>When the row began to wait; null when it does not wait or nobody knows (unknown-start decision).</summary>
    public DateTimeOffset? WaitingSince { get; init; }

    public bool IsWaiting => Section is not null;
}

/// <summary>A row and the repository it belongs to.</summary>
public sealed record GroupWorkRow(string Repository, WorkRow Row);

/// <summary>
/// The one rule of what waits (one-waiting-rule): the rows of the workspaces page, the numbers of the rail and
/// the repository cards all come from here. A number is the count of the rows that wait.
/// </summary>
public static class WorkRows
{
    /// <summary>
    /// The rows of the current repository: the agent stopped, to decide, to check, ready to close, then paused, then
    /// working, then idle. What waits longest is first in its urgency (waiting-order decision).
    /// </summary>
    public static IReadOnlyList<WorkRow> Of(HubState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return [.. Sorted(state).Select(r => r.Row)];
    }

    /// <summary>
    /// The same over a group. What waits is by urgency and then the longest first, whichever repository it is of; where
    /// nobody knows how long, by repository in <paramref name="order"/>. The rest is the latest first, so a list that is
    /// cut keeps what the developer worked on last.
    /// </summary>
    public static IReadOnlyList<GroupWorkRow> Of(HubState state, IReadOnlyList<string> order)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(order);

        // The sort is stable, so the rows of one repository keep the order they have on their own.
        return [.. order
            .SelectMany(repository => state.In(repository) is { } slice ? Sorted(slice).Select(r => (repository, r.Row, r.At)) : [])
            .OrderBy(r => Urgency(r.Row))
            .ThenBy(r => WaitOrder(r.Row))
            .ThenByDescending(r => r.Row.IsWaiting ? DateTimeOffset.MaxValue : r.At)
            .Select(r => new GroupWorkRow(r.repository, r.Row))];
    }

    /// <summary>
    /// The number of all the counts of what waits (count-always-shown decision): the rows that wait in
    /// <paramref name="repositories"/>, or in every repository the hub holds when it is null.
    /// </summary>
    public static int CountWaiting(HubState state, IReadOnlyList<string>? repositories = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        return (repositories is null ? state.Others.Keys.Select(state.In).Prepend(state) : repositories.Select(state.In))
            .OfType<HubState>()
            .Sum(s => CountWaiting(Of(s)));
    }

    /// <summary>How many of the rows wait.</summary>
    public static int CountWaiting(IEnumerable<WorkRow> rows) => rows.Count(r => r.IsWaiting);

    private static IEnumerable<(WorkRow Row, int Place, DateTimeOffset At)> Sorted(HubState state) =>
        Placed(state).OrderBy(r => Urgency(r.Row)).ThenBy(r => WaitOrder(r.Row)).ThenBy(r => r.Place).ThenByDescending(r => r.At);

    private static int Urgency(WorkRow row) =>
        row.Section is { } section ? (int)section
        : (int)InboxSectionKey.Close + (row.Pause is not null ? 1 : row.Activity == SessionActivity.Working ? 2 : 3);

    // unknown-start: a start that nobody knows is after those that are known.
    private static DateTimeOffset WaitOrder(WorkRow row) => row.WaitingSince ?? DateTimeOffset.MaxValue;

    // Place is where the row's matter stands in its section of the inbox; the rows of one place are the latest first.
    private static IEnumerable<(WorkRow Row, int Place, DateTimeOffset At)> Placed(HubState state)
    {
        // The developer took a new task off the list when its agent had failed: only its chat still says so (pending-remove).
        var items = InboxBuilder.Build(state).Sections
            .SelectMany(section => section.Items.Select((item, place) => (section.Key, Item: item, Place: place)))
            .Where(i => i.Item is not FailedSessionItem { Session: { WorkspaceId: null, HiddenFromPending: true } })
            .ToList();
        var taken = new HashSet<InboxItem>(ReferenceEqualityComparer.Instance);

        foreach (var workspace in state.Workspaces)
        {
            // WorkspaceAttention knows waits that are no item of the inbox, such as a chat of another workspace that waits here.
            var attention = WorkspaceAttention.Of(state, workspace, state.Details.GetValueOrDefault(workspace.Id));
            InboxSectionKey? wait = attention.Activity is not (SessionActivity.Waiting or SessionActivity.Failed) ? null
                : attention.Rule == AttentionRule.Open ? InboxSectionKey.Decide
                : attention.Rule is AttentionRule.ManualCases or AttentionRule.ChecksUndelivered ? InboxSectionKey.Verify
                : InboxSectionKey.Stops;
            yield return Row(
                new WorkRow(WorkRowKind.Workspace, workspace.Id, null, wait, attention.Activity) { Attention = attention, Pause = wait is null ? attention.Pause : null },
                item => IsOf(state, item, workspace.Id),
                attention.Status.At ?? workspace.ActivityUpdatedAt);
        }

        // new-task-text: a new task whose agent only answered is paused as any other; one that failed or asks waits.
        foreach (var session in state.ShownSessions.Where(s => s is { IsNewTask: true, WorkspaceId: null, HiddenFromPending: false }))
        {
            var activity = WorkspaceSessions.ActivityOf(state, session);
            yield return Row(
                new WorkRow(
                    WorkRowKind.NewTask,
                    null,
                    session.SessionId,
                    activity is SessionActivity.Waiting or SessionActivity.Failed ? InboxSectionKey.Stops : null,
                    activity)
                {
                    Pause = activity == SessionActivity.Idle ? state.Transcripts.GetValueOrDefault(session.SessionId)?.Pause : null,
                },
                item => SessionOf(item) == session.SessionId,
                WorkspaceSessions.LastActivityAt(state, session));
        }

        // What is left belongs to no row above: chats without a workspace, or whose workspace is not listed.
        foreach (var id in items.Where(i => !taken.Contains(i.Item)).Select(i => SessionOf(i.Item)).OfType<Guid>().Distinct().ToList())
        {
            yield return Row(
                new WorkRow(WorkRowKind.Chat, null, id, null, SessionActivity.Waiting),
                item => SessionOf(item) == id,
                state.Sessions.FirstOrDefault(s => s.SessionId == id) is { } session ? WorkspaceSessions.LastActivityAt(state, session) : DateTimeOffset.MinValue);
        }

        (WorkRow, int, DateTimeOffset) Row(WorkRow row, Func<InboxItem, bool> isOwn, DateTimeOffset? at)
        {
            // banner-order: a mockup before the spec.
            var own = items.Where(i => isOwn(i.Item)).OrderBy(i => i.Key).ThenBy(i => i.Item is ReviewStopItem { Stop.Kind: not ReviewStopKind.Mockup }).ToList();
            taken.UnionWith(own.Select(i => i.Item));

            // The attention's wait stands unless an item is at least as urgent. An agent that waits in a terminal waits for
            // what the items say (terminal-wait-rule).
            if (own.Count == 0 || (row.Section < own[0].Key && row.Attention?.Rule != AttentionRule.TerminalWait))
            {
                var visitor = row.Attention is { Rule: AttentionRule.VisitorWait } attention ? attention.Status.VisitorId : null;
                return (
                    row with
                    {
                        Others = [.. own.Select(i => i.Item)],
                        WaitingSince = row.Attention?.Rule == AttentionRule.ChecksUndelivered ? state.Details[row.WorkspaceId!].Handoff.At
                            : row.Attention?.Rule == AttentionRule.PrOpen ? row.Attention.Pause?.At
                            : visitor is null ? null
                            : state.Permissions.FirstOrDefault(p => p.Ask.SessionId == visitor)?.At,
                    },
                    int.MaxValue,
                    at ?? DateTimeOffset.MinValue);
            }

            var (key, first, place) = own[0];
            return (
                row with
                {
                    Section = key,
                    Activity = first is FailedSessionItem ? SessionActivity.Failed : key == InboxSectionKey.Close ? row.Activity : SessionActivity.Waiting,
                    Item = first,
                    Pause = null,
                    WaitingSince = Since(state, first),
                    Others = [.. own.Skip(1).Select(i => i.Item)],
                },
                place,
                at ?? DateTimeOffset.MinValue);
        }
    }

    // close-no-time: nobody knows when a branch was merged. Of several matters one without a start may be the oldest.
    private static DateTimeOffset? Since(HubState state, InboxItem item) => item switch
    {
        PermissionItem permission => permission.Permission.At,
        FailedSessionItem failed => failed.Session.At,
        TerminalWaitItem terminal => terminal.At,
        ReviewStopItem { Stop.RequestedAt: var at } => at == default ? null : at,
        DecisionGroupItem group => Oldest(group.Cards.Select(c => WaitStartsReducer.QuestionStart(state, group.Workspace.Id, c.Name))),
        VerifyItem verify => Oldest(verify.ManualCaseIds.Select(id => WaitStartsReducer.CaseStart(state, verify.Workspace.Id, id))),
        _ => null,
    };

    private static DateTimeOffset? Oldest(IEnumerable<DateTimeOffset?> starts)
    {
        var all = starts.ToList();
        return all.Contains(null) ? null : all.Min();
    }

    // An item of a session names the session's workspace, and another repository may have one of the same id.
    private static bool IsOf(HubState state, InboxItem item, string workspaceId) =>
        SessionOf(item) is { } id
            ? state.Sessions.FirstOrDefault(s => s.SessionId == id) is { } session && WorkspaceSessions.IsOf(state, session, workspaceId)
            : string.Equals(item.WorkspaceId, workspaceId, StringComparison.Ordinal);

    /// <summary>The session that a prompt or a failure is of; null for what waits in the workspace itself.</summary>
    public static Guid? SessionOf(InboxItem item) => item switch
    {
        PermissionItem permission => permission.Permission.Ask.SessionId,
        FailedSessionItem failed => failed.Session.SessionId,
        _ => null,
    };
}
