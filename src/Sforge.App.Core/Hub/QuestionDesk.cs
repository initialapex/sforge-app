using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Hub;

/// <summary>
/// The one way the app answers an AskUserQuestion prompt (countdown-owner): every screen puts its picks here, they are kept
/// in the hub, and a prompt is sent once, whoever is first. A pick on a single question that takes one option is sent after
/// <see cref="Delay"/>, also when its page is not shown any more.
/// </summary>
/// <remarks>
/// The hub holds the countdown; the desk only runs a timer for each one that it started. It never calls the hub or the
/// sessions while it holds its lock, because the hub tells it about changes under a lock of its own.
/// </remarks>
public sealed class QuestionDesk : IDisposable
{
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(5);

    // The text of a send that the agent did not take.
    private const string NotReceived = "ask.notReceived";

    private readonly ForgeHub _hub;
    private readonly IAgentSessions _sessions;
    private readonly TimeProvider _time;
    private readonly Action<Action> _post;
    private readonly Lock _lock = new();

    // The prompts whose answer is out: a second one is not sent. A send that is refused takes its prompt off again.
    private readonly HashSet<string> _sent = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Running> _running = new(StringComparer.Ordinal);
    private bool _disposed;

    /// <param name="post">Runs what the timer starts on the thread of the hub; null for the context the desk was created on.</param>
    public QuestionDesk(ForgeHub hub, IAgentSessions sessions, TimeProvider time, Action<Action>? post = null)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(sessions);
        ArgumentNullException.ThrowIfNull(time);
        _hub = hub;
        _sessions = sessions;
        _time = time;
        _post = post ?? DefaultPost(SynchronizationContext.Current);
        hub.Changed += OnHubChanged;
    }

    /// <summary>A second of the countdown of this request id went by, for the texts that show what is left.</summary>
    public event EventHandler<string>? Ticked;

    /// <summary>
    /// Sets the pick of one question. On a single question an option starts the countdown anew and 其他 stops it; option 1
    /// of a local Merge card has none, its card asks for the confirmation (undo-scope).
    /// </summary>
    /// <returns>The pick as the hub will have it; null when it takes none any more.</returns>
    public QuestionPick? Pick(string requestId, int question, QuestionPick pick)
    {
        ArgumentNullException.ThrowIfNull(pick);
        if (QuestionsOf(requestId) is not { } questions || question < 0 || question >= questions.Count || IsSent(requestId))
        {
            return null;
        }

        var kept = Fitting(questions[question], pick);
        var countsDown = CountsDown(questions, kept);
        if (countsDown)
        {
            lock (_lock)
            {
                if (!_disposed && !_running.ContainsKey(requestId))
                {
                    _running[requestId] = new Running(_time.CreateTimer(
                        _ => _post(() => OnTimer(requestId)), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan));
                }
            }
        }

        Edit(requestId, draft =>
        {
            var picks = draft?.Picks.ToArray() ?? NoPicks(questions);
            if (picks[question] == kept)
            {
                return draft;
            }

            picks[question] = kept;
            return new QuestionDraft(picks)
            {
                Countdown = countsDown ? new SendCountdown(_time.GetUtcNow() + Delay, IsHeld(requestId) ? Delay : null) : null,
            };
        });
        return kept;
    }

    /// <summary>復原: stops the countdown and takes back the pick.</summary>
    public void Undo(string requestId)
    {
        if (!IsSent(requestId))
        {
            Edit(requestId, draft => draft?.Countdown is null ? draft : null);
        }
    }

    /// <summary>
    /// Sends the drafted answers now (立即送出, 送出回答). False when a question has no answer, the prompt is gone or already
    /// sent, or the agent did not take it; then the draft stays and says why.
    /// </summary>
    public bool Send(string requestId) => Deliver(requestId, questions =>
        _hub.State.QuestionDrafts.GetValueOrDefault(requestId) is { } draft
        && QuestionAnswers.Of(questions, [.. questions.Zip(draft.Picks, QuestionAnswers.TextOf)]) is { } answers
            ? PermissionAnswer.Answered(answers)
            : null);

    /// <summary>Sends an answer that did not come from the draft, as the app's own for a merged PR; once per prompt.</summary>
    public bool Answer(string requestId, PermissionAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return Deliver(requestId, _ => answer);
    }

    /// <summary>
    /// The pointer or the focus came to (<paramref name="held"/>) or left <paramref name="place"/>, which shows the
    /// countdown: it stands still while any place holds it (pause-area).
    /// </summary>
    public void Hold(string requestId, string place, bool held)
    {
        lock (_lock)
        {
            if (!_running.TryGetValue(requestId, out var running) || !(held ? running.Holds.Add(place) : running.Holds.Remove(place)))
            {
                return;
            }
        }

        Edit(requestId, draft =>
        {
            var isHeld = IsHeld(requestId);
            if (draft?.Countdown is not { } countdown || countdown.IsHeld == isHeld)
            {
                return draft;
            }

            var now = _time.GetUtcNow();
            var left = countdown.Remaining(now);
            return draft with { Countdown = new SendCountdown(now + left, isHeld ? left : null) };
        });
    }

    /// <summary>The app closes: what still counts down is not sent.</summary>
    public void Dispose()
    {
        _hub.Changed -= OnHubChanged;
        lock (_lock)
        {
            _disposed = true;
            foreach (var running in _running.Values)
            {
                running.Timer.Dispose();
            }

            _running.Clear();
        }
    }

    private static Action<Action> DefaultPost(SynchronizationContext? context) =>
        context is null ? run => run() : run => context.Post(_ => run(), null);

    private static QuestionPick[] NoPicks(IReadOnlyList<AskQuestion> questions) => [.. questions.Select(_ => QuestionPick.None)];

    // A pick that the question can have: options that it has, and on one that takes a single answer an option or 其他.
    private static QuestionPick Fitting(AskQuestion question, QuestionPick pick)
    {
        int[] options = [.. pick.Options.Where(o => o >= 0 && o < question.Options.Count).Distinct().Order()];
        return question.MultiSelect ? new QuestionPick(options, pick.Other)
            : pick.Other is not null ? new QuestionPick([], pick.Other)
            : new QuestionPick([.. options.Take(1)]);
    }

    private static bool CountsDown(IReadOnlyList<AskQuestion> questions, QuestionPick pick) =>
        questions.Count == 1 && !questions[0].MultiSelect && pick.Options.Count == 1
        && !(pick.Options[0] == 0 && PrCard.Read(questions)?.Kind == PrCardKind.LocalMerge);

    // To the next whole second that is left, or to the end; never zero, which would run at once.
    private static TimeSpan ToNextSecond(TimeSpan left)
    {
        var due = left - TimeSpan.FromSeconds(Math.Ceiling(left.TotalSeconds) - 1);
        return due > TimeSpan.FromMilliseconds(1) ? due : TimeSpan.FromMilliseconds(1);
    }

    private IReadOnlyList<AskQuestion>? QuestionsOf(string requestId) =>
        _hub.State.Permissions.FirstOrDefault(p => p.Ask.RequestId == requestId)?.Ask.Questions;

    private bool IsSent(string requestId)
    {
        lock (_lock)
        {
            return _disposed || _sent.Contains(requestId);
        }
    }

    private bool IsHeld(string requestId)
    {
        lock (_lock)
        {
            return _running.TryGetValue(requestId, out var running) && running.Holds.Count > 0;
        }
    }

    private void Edit(string requestId, Func<QuestionDraft?, QuestionDraft?> edit) =>
        _hub.Apply(new QuestionDraftEdited(requestId, edit, _time.GetUtcNow()));

    private bool Deliver(string requestId, Func<IReadOnlyList<AskQuestion>, PermissionAnswer?> answerOf)
    {
        lock (_lock)
        {
            if (_disposed || !_sent.Add(requestId))
            {
                return false;
            }
        }

        if (QuestionsOf(requestId) is not { } questions || answerOf(questions) is not { } answer)
        {
            Reopen(requestId);
            return false;
        }

        if (_sessions.AnswerPermission(requestId, answer))
        {
            // The draft leaves with the prompt; until then nothing counts down any more.
            if (_hub.State.QuestionDrafts.GetValueOrDefault(requestId)?.Countdown is not null)
            {
                Edit(requestId, draft => draft is null ? null : draft with { Countdown = null });
            }

            return true;
        }

        Reopen(requestId);

        // Refused once more: the same reason is news again, and only a change reaches the screens and the screen reader.
        Edit(requestId, draft => draft?.SendError is null ? draft : draft with { SendError = null });
        Edit(requestId, draft => draft is null ? null : draft with { Countdown = null, SendError = NotReceived });
        return false;
    }

    private void Reopen(string requestId)
    {
        lock (_lock)
        {
            _sent.Remove(requestId);
        }
    }

    private void OnHubChanged(object? sender, HubChangedEventArgs e)
    {
        foreach (var change in e.Changes)
        {
            switch (change)
            {
                case PermissionRemoved removed:
                    Reopen(removed.Permission.Ask.RequestId);
                    Follow(removed.Permission.Ask.RequestId, null);
                    break;
                case QuestionDraftChanged changed when changed.Before?.Countdown != changed.After?.Countdown:
                    Follow(changed.RequestId, changed.After?.Countdown);
                    break;
            }
        }
    }

    // The timer runs for the countdown that the hub has now.
    private void Follow(string requestId, SendCountdown? countdown)
    {
        lock (_lock)
        {
            if (!_running.TryGetValue(requestId, out var running))
            {
                return;
            }

            if (countdown is null)
            {
                running.Timer.Dispose();
                _running.Remove(requestId);
                return;
            }

            running.Timer.Change(
                countdown.IsHeld ? Timeout.InfiniteTimeSpan : ToNextSecond(countdown.Remaining(_time.GetUtcNow())), Timeout.InfiniteTimeSpan);
        }
    }

    // It may come late, after the countdown was stopped, held or started anew: only what the hub says now counts.
    private void OnTimer(string requestId)
    {
        if (IsSent(requestId) || _hub.State.QuestionDrafts.GetValueOrDefault(requestId)?.Countdown is not { IsHeld: false } countdown)
        {
            return;
        }

        if (countdown.Remaining(_time.GetUtcNow()) <= TimeSpan.Zero)
        {
            Send(requestId);
            return;
        }

        Follow(requestId, countdown);
        Ticked?.Invoke(this, requestId);
    }

    private sealed class Running(ITimer timer)
    {
        public ITimer Timer { get; } = timer;

        /// <summary>The places that hold the countdown.</summary>
        public HashSet<string> Holds { get; } = new(StringComparer.Ordinal);
    }
}
