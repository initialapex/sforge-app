using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>A row of a list that can expand: its AutomationId, and what waits there.</summary>
internal sealed record InPlaceSource(string Key, string? Repository, WorkRow Row, HubState State)
{
    /// <summary>What the row is called where it is named alone.</summary>
    public string Title { get; init; } = string.Empty;

    public WaitAddress Address { get; } = new(Repository ?? string.Empty, Row.WorkspaceId, Row.WorkspaceId is null ? Row.SessionId : null);

    public WaitKey WaitKey { get; } = new(Repository, Row.WorkspaceId, Row.WorkspaceId is null ? Row.SessionId : null);
}

/// <summary>What a row shows of its expansion.</summary>
public sealed record RowInPlace
{
    /// <summary>True when a press expands the row: what waits there can be handled in its place.</summary>
    public bool CanExpand { get; init; }

    public bool IsExpanded => Card is not null;

    /// <summary>What shows below the row; null while it is collapsed.</summary>
    public InPlaceCardViewModel? Card { get; init; }

    /// <summary>有草稿 while the row is collapsed; null without one.</summary>
    public string? DraftText { get; init; }

    /// <summary>展開 or 收起, for a screen reader; null when a press opens the page.</summary>
    public string? ActionText { get; init; }

    /// <summary>Expands the row, or collapses it; null when a press opens the page.</summary>
    public IRelayCommand? ToggleCommand { get; init; }
}

/// <summary>A place of a list where the focus can stop, from top to bottom.</summary>
/// <param name="Key">The AutomationId of the row.</param>
/// <param name="ButtonId">That of the button to focus: the row's own, or the header of its collapsed section.</param>
/// <param name="IsWaiting">False also while an answer of the row counts down.</param>
internal sealed record InPlaceStop(string Key, string ButtonId, bool IsWaiting);

/// <summary>Where the developer left a list for the page of a row (back-to-origin decision).</summary>
/// <param name="Key">The AutomationId of the row.</param>
/// <param name="Offset">How far the page was scrolled.</param>
/// <param name="Rows">The rows as they stood, by which "next" goes on (next-order decision).</param>
internal sealed record ListPlace(string Key, double Offset, IReadOnlyList<(string Key, WaitAddress? Address)> Rows);

/// <summary>Asks the list to focus a button; with <paramref name="From"/> only when the focus is in that row, or has gone with it.</summary>
internal sealed record RowFocusRequest(string ButtonId, string? From);

/// <summary>
/// The rows of one list that expand in their place (expand-in-place decision): which one is expanded, what was sent from
/// the others, and where the focus goes next. The list gives it every snapshot, then shows what it says of each row.
/// </summary>
internal sealed class InPlaceRows
{
    private readonly WaitDesk _desk;
    private readonly Localizer _localizer;
    private readonly Action _changed;

    // What was sent from a row that is collapsed by now, until it waits again or takes its new place.
    private readonly Dictionary<string, string> _sent = new(StringComparer.Ordinal);

    private Dictionary<string, InPlaceSource> _sources = new(StringComparer.Ordinal);
    private IReadOnlyList<InPlaceStop> _stops = [];
    private InPlaceCardViewModel? _card;

    // The row that was pressed last, and the one to come back to when the list shows again.
    private ListPlace? _pressed;
    private ListPlace? _returning;

    // The row whose last matter has just been handled: the focus goes on once the new rows show.
    private string? _finished;

    /// <param name="changed">Derives the rows of the list again.</param>
    internal InPlaceRows(WaitDesk desk, Action changed)
    {
        _desk = desk;
        _localizer = desk.Localizer;
        _changed = changed;
        desk.Changed += (_, _) => changed();
        desk.Hub.Changed += (_, e) =>
        {
            if (e.IsConversationOnly && _card is { } card && e.State.In(card.Address.Repository) is { } state)
            {
                card.UpdateBackgrounds(state);
            }
        };
    }

    /// <summary>The focus has to move; raised once the rows are set.</summary>
    internal event EventHandler<RowFocusRequest>? FocusRequested;

    /// <summary>F8: the focus goes to the next row that waits, from where it is.</summary>
    internal event EventHandler? NextRequested;

    /// <summary>The list shows the rows of a new snapshot.</summary>
    internal event EventHandler? Settled;

    /// <summary>True while a row is expanded: the rows keep their places (frozen-while-in-use decision).</summary>
    internal bool IsExpanded => _card is not null;

    internal bool IsExpandedAt(string key) => _card?.Key == key;

    internal void RequestNext() => NextRequested?.Invoke(this, EventArgs.Empty);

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
    /// The next row that waits after the one of <paramref name="at"/>, in the places where the rows stood when the list was
    /// left; new ones come last. Null when nothing else waits.
    /// </summary>
    internal InPlaceSource? NextFrom(WaitAddress at, ListPlace? left)
    {
        var order = (left?.Rows ?? []).Concat(Standing()).DistinctBy(r => r.Key).ToList();
        var from = order.FindIndex(r => IsSame(r.Address, at));
        return order.Skip(from + 1).Concat(order.Take(Math.Max(from, 0)))
            .Where(r => _stops.Any(s => s.Key == r.Key && s.IsWaiting) && !IsSame(r.Address, at))
            .Select(r => _sources.GetValueOrDefault(r.Key))
            .FirstOrDefault(s => s is not null);
    }

    private List<(string Key, WaitAddress? Address)> Standing() => [.. _stops.Select(s => (s.Key, _sources.GetValueOrDefault(s.Key)?.Address))];

    private static bool IsSame(WaitAddress? a, WaitAddress b) =>
        a is not null && RepositoryPaths.Same(a.Repository, b.Repository) && a.WorkspaceId == b.WorkspaceId && a.SessionId == b.SessionId;

    /// <summary>The rows take their new places: what was sent from them has been seen.</summary>
    internal void ForgetSent() => _sent.Clear();

    /// <summary>重新啟動 agent or 不用處理 of a row: when it ends what the row shows, the developer did it.</summary>
    internal void Act(string key)
    {
        if (IsExpandedAt(key))
        {
            _card!.Act();
        }
    }

    /// <summary>Collapses the expanded row: its page goes, or another group opens.</summary>
    internal void Leave()
    {
        if (_card is not null)
        {
            Collapse();
            _changed();
        }
    }

    /// <summary>A press on a row that can expand. One is expanded at a time.</summary>
    /// <param name="open">Opens the page of the row, when nothing is left to handle in its place.</param>
    internal void Toggle(string key, Action open)
    {
        var wasExpanded = IsExpandedAt(key);
        Collapse();
        if (!wasExpanded && _sources.GetValueOrDefault(key) is { } source)
        {
            var card = new InPlaceCardViewModel(_desk, source, _changed);
            if (card.IsDone)
            {
                card.Close();
                _changed();
                open();
                return;
            }

            _card = card;
        }

        _changed();
        FocusRequested?.Invoke(this, new RowFocusRequest(_stops.FirstOrDefault(s => s.Key == key)?.ButtonId ?? key, null));
    }

    /// <summary>Esc in an expanded row: a 通過 that is not written yet is taken back, else the row collapses.</summary>
    /// <returns>False when the row is not expanded.</returns>
    internal bool StepBack(string key)
    {
        if (!IsExpandedAt(key))
        {
            return false;
        }

        if (!_card!.UndoPass())
        {
            Toggle(key, () => { });
        }

        return true;
    }

    /// <summary>Takes the rows of a new snapshot, before the list shows them.</summary>
    /// <returns>The expanded chat or new task that is no row any more, but whose card stays; null otherwise.</returns>
    internal InPlaceSource? Update(IReadOnlyList<InPlaceSource> sources)
    {
        _sources = new Dictionary<string, InPlaceSource>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            _sources.TryAdd(source.Key, source);
        }

        if (_card is not { } card)
        {
            return null;
        }

        InPlaceSource? kept = null;
        if (!_sources.TryGetValue(card.Key, out var now))
        {
            // A workspace that is gone took what waited there along.
            if (card.Source.Row.Kind == WorkRowKind.Workspace || _desk.Hub.State.In(card.Address.Repository) is not { } state)
            {
                Finish(card);
                return null;
            }

            kept = now = card.Source with
            {
                State = state,
                Row = card.Source.Row with { Section = null, Item = null, Others = [], Pause = null, WaitingSince = null, Activity = SessionActivity.Idle },
            };
        }

        card.Update(now);
        if (!card.IsDone)
        {
            if (kept is not null)
            {
                _sources[kept.Key] = kept;
            }

            return kept;
        }

        if (card.SentText is { } sent)
        {
            _sent[card.Key] = sent;
        }

        Finish(card);
        return null;
    }

    /// <summary>The row with its expansion, what was sent from it, and why a send did not arrive.</summary>
    internal T Show<T>(T view)
        where T : WorkRowView, IListRow
    {
        var key = view.AutomationId;
        if (!_sources.TryGetValue(key, out var source))
        {
            return view;
        }

        var error = ErrorOf(source, view.IsWaiting || view.PausedSessionId is not null);
        if (view.IsWaiting && view.Countdown is null)
        {
            _sent.Remove(key);
        }

        var sent = view.ReasonText is null ? _sent.GetValueOrDefault(key) : null;
        WorkRowView plain = view;
        return (T)(plain with
        {
            InPlace = Of(source, view.PressOpens),
            ReasonText = error is null ? view.ReasonText ?? sent : _localizer.Format("ask.rowError", error),
            HasSendError = view.HasSendError || error is not null,
            IsSent = sent is not null,
        });
    }

    /// <summary>The same for a row that is no <see cref="WorkRowView"/>.</summary>
    internal PendingRowViewModel Show(PendingRowViewModel view)
    {
        if (!_sources.TryGetValue(view.AutomationId, out var source))
        {
            return view;
        }

        var error = ErrorOf(source, source.Row.IsWaiting || source.Row.Pause is not null);
        if (source.Row.IsWaiting)
        {
            _sent.Remove(view.AutomationId);
        }

        var sent = view.IsRunning ? _sent.GetValueOrDefault(view.AutomationId) : null;
        return view with
        {
            InPlace = Of(source, () => { }),
            StatusText = error is not null ? _localizer.Format("ask.rowError", error) : sent ?? view.StatusText,
        };
    }

    /// <summary>The list shows the rows: the cards that need it hear that they are in sight, and the focus goes on.</summary>
    internal void Settle(IReadOnlyList<InPlaceStop> stops)
    {
        // The next row is the one below in the places of before, wherever the new ones are.
        var before = _stops.Where(s => stops.Any(n => n.Key == s.Key)).Select(s => stops.First(n => n.Key == s.Key)).ToList();
        _stops = stops;
        _card?.Settle();
        if (_finished is { } from)
        {
            _finished = null;
            GoOn(from, before);
        }

        Settled?.Invoke(this, EventArgs.Empty);
    }

    private void GoOn(string from, List<InPlaceStop> before)
    {
        var stops = _stops;
        IReadOnlyList<InPlaceStop> order = [.. before, .. stops.Where(s => !before.Contains(s))];
        var to = Next(order, order.ToList().FindIndex(s => s.Key == from)) ?? stops.FirstOrDefault(s => s.Key == from);
        if (to is not null)
        {
            FocusRequested?.Invoke(this, new RowFocusRequest(to.ButtonId, from));
        }
    }

    /// <summary>The button of the next row that waits after a row, or after the header of a section; null when none does.</summary>
    /// <param name="at">The AutomationId of the row or of its button; null starts at the top.</param>
    internal string? NextAfter(string? at) =>
        Next(_stops, at is null ? -1 : _stops.ToList().FindLastIndex(s => s.Key == at || s.ButtonId == at))?.ButtonId;

    // From the top again after the last one (next-order decision).
    private static InPlaceStop? Next(IReadOnlyList<InPlaceStop> stops, int from) =>
        stops.Skip(from + 1).Concat(stops.Take(from + 1)).FirstOrDefault(s => s.IsWaiting);

    private void Collapse()
    {
        var card = _card;
        _card = null;
        card?.Close();
    }

    // The hub is telling its change: the card goes later, for that may change the hub again.
    private void Finish(InPlaceCardViewModel card)
    {
        _card = null;
        _finished = card.Key;
        if (SynchronizationContext.Current is { } context)
        {
            context.Post(_ => card.Close(), null);
        }
        else
        {
            card.Close();
        }
    }

    private RowInPlace Of(InPlaceSource source, Action open)
    {
        var card = IsExpandedAt(source.Key) ? _card : null;
        var canExpand = card is not null || CanHandle(source);
        return new RowInPlace
        {
            CanExpand = canExpand,
            Card = card,
            DraftText = card is null && HasDraft(source) ? _localizer.Get("inPlace.draft") : null,
            ActionText = canExpand ? _localizer.Get(card is null ? "waitCard.expand" : "waitCard.collapse") : null,
            ToggleCommand = canExpand ? new RelayCommand(() => Toggle(source.Key, open)) : null,
        };
    }

    // which-rows: what a card of the row can take. A review stop, a terminal, a PR and what is ready to close have a page.
    private bool CanHandle(InPlaceSource source) => source.Row switch
    {
        { Item: PermissionItem } => _desk.Sessions is not null,
        { Item: FailedSessionItem } => true,
        { Item: DecisionGroupItem, WorkspaceId: { } id } => _desk.Conversations is not null && WorkspaceSessions.Find(source.State, id) is not null,
        { Item: VerifyItem } or { Item: null, Section: InboxSectionKey.Verify } => _desk.Checks is not null,
        { Section: null, Pause: not null } => _desk.Conversations is not null,
        _ => false,
    };

    // drafts-in-hub: what was begun on any screen.
    private bool HasDraft(InPlaceSource source)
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

    private string? ErrorOf(InPlaceSource source, bool isOpen)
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
