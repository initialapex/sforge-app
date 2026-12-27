using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>Something of a list that may wait for the developer: its key there, and what the hub holds of it.</summary>
internal sealed record WaitingRow(string Key, string? Repository, WorkRow Row, HubState State)
{
    public WaitAddress Address { get; } = new(Repository ?? string.Empty, Row.WorkspaceId, Row.WorkspaceId is null ? Row.SessionId : null);

    public WaitKey WaitKey { get; } = new(Repository, Row.WorkspaceId, Row.WorkspaceId is null ? Row.SessionId : null);

    /// <summary>Where it is handled.</summary>
    public OpenTarget Target => WorkRowTexts.Target(Address.Repository, Row);
}

/// <summary>A row of a list, from top to bottom.</summary>
/// <param name="Key">The AutomationId of the row.</param>
/// <param name="IsWaiting">False also while an answer of the row counts down.</param>
internal sealed record ListStop(string Key, bool IsWaiting);

/// <summary>
/// What the rows of a list have in common with the page that a row opens: what was begun or went wrong there, and which one
/// is next. The list gives it every snapshot, then shows what it says of each row.
/// </summary>
internal sealed class WaitingRows
{
    private readonly WaitDesk _desk;
    private readonly Localizer _localizer;
    private readonly Action _changed;

    private Dictionary<string, WaitingRow> _rows = new(StringComparer.Ordinal);
    private IReadOnlyList<ListStop> _stops = [];

    // The rows as they stood when the one that shows now was opened.
    private IReadOnlyList<(string Key, WaitAddress? Address)> _left = [];

    /// <param name="changed">Derives the rows of the list again.</param>
    internal WaitingRows(WaitDesk desk, Action changed)
    {
        _desk = desk;
        _localizer = desk.Localizer;
        _changed = changed;
        desk.Changed += (_, _) => changed();
    }

    /// <summary>The list shows again: what was typed on another page is no change of the hub.</summary>
    internal void Refresh() => _changed();

    /// <summary>A row is about to show beside the list: "next" goes on from its place, also after its answer moved it (next-order decision).</summary>
    internal void Leave() => _left = Standing();

    /// <summary>
    /// The next thing that waits below the place where the row of <paramref name="at"/> stood, then what came since, then from
    /// the top again; null when nothing else waits.
    /// </summary>
    /// <param name="at">Null, or what has no row, starts at the top.</param>
    internal WaitingRow? NextFrom(WaitAddress? at)
    {
        List<(string Key, WaitAddress? Address)> order = at is null ? Standing() : [.. _left.Concat(Standing()).DistinctBy(r => r.Key)];
        var from = order.FindIndex(r => IsSame(r.Address, at));
        return order.Skip(from + 1).Concat(order.Take(Math.Max(from, 0)))
            .Where(r => _stops.Any(s => s.Key == r.Key && s.IsWaiting)).Select(r => _rows.GetValueOrDefault(r.Key)).FirstOrDefault(r => r is not null);
    }

    private List<(string Key, WaitAddress? Address)> Standing() => [.. _stops.Select(s => (s.Key, _rows.GetValueOrDefault(s.Key)?.Address))];

    internal static bool IsSame(WaitAddress? a, WaitAddress? b) =>
        a is not null && b is not null && RepositoryPaths.Same(a.Repository, b.Repository) && a.WorkspaceId == b.WorkspaceId && a.SessionId == b.SessionId;

    /// <summary>Takes the rows of a new snapshot, before the list shows them.</summary>
    internal void Update(IEnumerable<WaitingRow> rows)
    {
        _rows = new Dictionary<string, WaitingRow>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            _rows.TryAdd(row.Key, row);
        }
    }

    /// <summary>The row with what was begun there, and why a send did not arrive.</summary>
    internal WorkRowView Show(WorkRowView view)
    {
        if (!_rows.TryGetValue(view.AutomationId, out var row))
        {
            return view;
        }

        var error = ErrorOf(row, row.Row.IsWaiting || row.Row.Pause is not null);
        return view with
        {
            DraftText = HasDraft(row) ? _localizer.Get("row.draft") : null,
            ReasonText = error is null ? view.ReasonText : _localizer.Format("ask.rowError", error),
            HasSendError = view.HasSendError || error is not null,
        };
    }

    /// <summary>The list shows the rows, in this order.</summary>
    internal void Settle(IReadOnlyList<ListStop> stops) => _stops = stops;

    // drafts-in-hub: what was begun on any screen.
    private bool HasDraft(WaitingRow source)
    {
        var (row, state) = (source.Row, source.State);
        var prompts = row.Others.Prepend(row.Item).OfType<PermissionItem>().Select(p => p.Permission.Ask.RequestId).ToList();
        return prompts.Exists(id => state.QuestionDrafts.GetValueOrDefault(id) is { Countdown: null } draft && draft.Picks.Any(p => p.HasContent))
            || prompts.Exists(id => !string.IsNullOrWhiteSpace(state.DenyReasons.GetValueOrDefault(id)))
            || row.Others.Prepend(row.Item).OfType<DecisionGroupItem>().Any(g => HasDraft(g, state))
            || (row.Attention is { ManualCases: > 0 } && row.WorkspaceId is { } workspace
                && _desk.Checks?.Find(source.Repository, workspace)?.Cards.Any(c => !c.IsDecided && !string.IsNullOrWhiteSpace(c.Seen)) == true)
            || (row.Pause is not null && !string.IsNullOrWhiteSpace(_desk.ReplyAt(source.WaitKey)));
    }

    // An answer that was sent already is no draft.
    private static bool HasDraft(DecisionGroupItem group, HubState state) =>
        state.Drafts.GetValueOrDefault(group.Workspace.Id) is { } draft
        && draft.Answers.Any(a => a.Value != draft.Sent?.Answers.GetValueOrDefault(a.Key) && (a.Value.Option is not null || !string.IsNullOrWhiteSpace(a.Value.Other)));

    private string? ErrorOf(WaitingRow source, bool isOpen)
    {
        if (_desk.ErrorAt(source.WaitKey) is not { } error)
        {
            return null;
        }

        if (!isOpen)
        {
            _desk.ForgetError(source.WaitKey);
            return null;
        }

        return error;
    }
}
