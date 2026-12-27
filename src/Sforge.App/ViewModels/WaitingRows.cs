using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>Something of a list that may wait for the developer: its key there, and what the hub holds of it.</summary>
internal sealed record WaitingRow(string Key, string? Repository, WorkRow Row, HubState State)
{
    /// <summary>What it is called where it is named alone.</summary>
    public string Title { get; init; } = string.Empty;

    public WaitAddress Address { get; } = new(Repository ?? string.Empty, Row.WorkspaceId, Row.WorkspaceId is null ? Row.SessionId : null);

    public WaitKey WaitKey { get; } = new(Repository, Row.WorkspaceId, Row.WorkspaceId is null ? Row.SessionId : null);

    /// <summary>Where it is handled.</summary>
    public OpenTarget Target => WorkRowTexts.Target(Address.Repository, Row);
}

/// <summary>A row of a list, from top to bottom.</summary>
/// <param name="Key">The AutomationId of the row.</param>
/// <param name="ButtonId">That of the button to focus: the row's own, or the header of its collapsed section.</param>
/// <param name="IsWaiting">False also while an answer of the row counts down.</param>
internal sealed record ListStop(string Key, string ButtonId, bool IsWaiting);

/// <summary>Where the developer left a list for the page of a row (back-to-origin decision).</summary>
/// <param name="Key">The AutomationId of the row.</param>
/// <param name="Offset">How far the page was scrolled.</param>
/// <param name="Rows">The rows as they stood, by which "next" goes on (next-order decision).</param>
internal sealed record ListPlace(string Key, double Offset, IReadOnlyList<(string Key, WaitAddress? Address)> Rows);

/// <summary>
/// What the rows of a list have in common with the page that a row opens: what was begun or went wrong there, which one is
/// next, and where the list was left. The list gives it every snapshot, then shows what it says of each row.
/// </summary>
internal sealed class WaitingRows
{
    private readonly WaitDesk _desk;
    private readonly Localizer _localizer;
    private readonly Action _changed;

    private Dictionary<string, WaitingRow> _rows = new(StringComparer.Ordinal);
    private IReadOnlyList<ListStop> _stops = [];

    // The chats that wait: the list has no rows for them, so they come after its rows.
    private IReadOnlyList<WaitingRow> _chats = [];

    // The row that was pressed last, and the one to come back to when the list shows again.
    private ListPlace? _pressed;
    private ListPlace? _returning;

    /// <param name="changed">Derives the rows of the list again.</param>
    internal WaitingRows(WaitDesk desk, Action changed)
    {
        _desk = desk;
        _localizer = desk.Localizer;
        _changed = changed;
        desk.Changed += (_, _) => changed();
    }

    /// <summary>The list shows the rows of a new snapshot.</summary>
    internal event EventHandler? Settled;

    /// <summary>The list shows again: what was typed on another page is no change of the hub.</summary>
    internal void Refresh() => _changed();

    /// <summary>The developer pressed a row, or a button of it: it may open the page of the row.</summary>
    internal void Press(string key, double offset) => _pressed = new ListPlace(key, offset, Standing());

    /// <summary>Where the list was left for the page of <paramref name="to"/>; null when no row of it opened that.</summary>
    internal ListPlace? LeftFor(WaitAddress to) =>
        _pressed is { } pressed && pressed.Rows.Any(r => r.Key == pressed.Key && IsSame(r.Address, to)) ? pressed : null;

    /// <summary>返回 of the detail page: the list is about to show again.</summary>
    internal void Return(ListPlace to) => _returning = to;

    /// <summary>
    /// After <see cref="Return"/>, once: the button to focus, that of the row that was left or of the one in its place, and
    /// how far to scroll. Null when the list opens as always.
    /// </summary>
    internal (string ButtonId, double Offset)? TakeReturn()
    {
        if (_returning is not { } left)
        {
            return null;
        }

        _returning = null;
        var at = Math.Min(left.Rows.ToList().FindIndex(r => r.Key == left.Key), _stops.Count - 1);
        var to = _stops.FirstOrDefault(s => s.Key == left.Key) ?? (at >= 0 ? _stops[at] : null);
        return to is null ? null : (to.ButtonId, left.Offset);
    }

    /// <summary>
    /// The next thing that waits after the one of <paramref name="at"/>, in the places where the rows stood when the list was
    /// left; new ones come last, and the chats after them. Null when nothing else waits.
    /// </summary>
    /// <param name="at">Null starts at the top.</param>
    internal WaitingRow? NextFrom(WaitAddress? at, ListPlace? left)
    {
        List<(WaitAddress? Address, WaitingRow? Row)> order =
        [
            .. (left?.Rows ?? []).Concat(Standing()).DistinctBy(r => r.Key)
                .Select(r => (r.Address, _stops.Any(s => s.Key == r.Key && s.IsWaiting) ? _rows.GetValueOrDefault(r.Key) : null)),
            .. _chats.Select(c => ((WaitAddress?)c.Address, (WaitingRow?)c)),
        ];
        var from = order.FindIndex(r => IsSame(r.Address, at));
        return order.Skip(from + 1).Concat(order.Take(Math.Max(from, 0))).Select(r => r.Row).FirstOrDefault(r => r is not null);
    }

    private List<(string Key, WaitAddress? Address)> Standing() => [.. _stops.Select(s => (s.Key, _rows.GetValueOrDefault(s.Key)?.Address))];

    private static bool IsSame(WaitAddress? a, WaitAddress? b) =>
        a is not null && b is not null && RepositoryPaths.Same(a.Repository, b.Repository) && a.WorkspaceId == b.WorkspaceId && a.SessionId == b.SessionId;

    /// <summary>Takes the rows of a new snapshot, before the list shows them.</summary>
    /// <param name="chats">The chats that wait, in their order.</param>
    internal void Update(IEnumerable<WaitingRow> rows, IReadOnlyList<WaitingRow> chats)
    {
        _rows = new Dictionary<string, WaitingRow>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            _rows.TryAdd(row.Key, row);
        }

        _chats = chats;
    }

    /// <summary>The row with what was begun there, and why a send did not arrive.</summary>
    internal WorkspaceRowViewModel Show(WorkspaceRowViewModel view)
    {
        if (!_rows.TryGetValue(view.AutomationId, out var row))
        {
            return view;
        }

        var error = ErrorOf(row, view.IsWaiting || view.PausedSessionId is not null);
        return view with
        {
            DraftText = DraftTextOf(row),
            ReasonText = error is null ? view.ReasonText : _localizer.Format("ask.rowError", error),
            HasSendError = view.HasSendError || error is not null,
        };
    }

    /// <summary>The same for a new task.</summary>
    internal PendingRowViewModel Show(PendingRowViewModel view)
    {
        if (!_rows.TryGetValue(view.AutomationId, out var row))
        {
            return view;
        }

        var error = ErrorOf(row, row.Row.IsWaiting || row.Row.Pause is not null);
        return view with
        {
            DraftText = DraftTextOf(row),
            StatusText = error is null ? view.StatusText : _localizer.Format("ask.rowError", error),
        };
    }

    /// <summary>The list shows the rows, in this order.</summary>
    internal void Settle(IReadOnlyList<ListStop> stops)
    {
        _stops = stops;
        Settled?.Invoke(this, EventArgs.Empty);
    }

    private string? DraftTextOf(WaitingRow row) => HasDraft(row) ? _localizer.Get("row.draft") : null;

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
