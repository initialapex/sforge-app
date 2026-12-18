namespace Sforge.App.Core.Review;

/// <summary>What a review stop asks the developer to review: a mockup version, the spec before the gate, or low-confidence items.</summary>
public enum ReviewStopKind
{
    /// <summary><c>mockup</c>: a version of the ui-ux mockup (review-stop decision).</summary>
    Mockup,

    /// <summary><c>spec-final</c>: the whole spec before the spec gate (spec-review-stop decision).</summary>
    SpecFinal,

    /// <summary><c>spec-mid</c>: low-confidence items during the discussion (spec-review-stop decision).</summary>
    SpecMid,
}

/// <summary>
/// One stop of <c>.sforge/review-stop.json</c>, written by the lead (review-files decision). A mockup stop has
/// <see cref="Version"/> and <see cref="Ref"/> (the mockup file, relative to the worktree); a spec stop has
/// <see cref="Round"/>.
/// </summary>
public sealed record ReviewStop(string Id, ReviewStopKind Kind, int? Version, string? Ref, int? Round, DateTimeOffset RequestedAt);

/// <summary>The developer's answer to a stop.</summary>
public enum ReviewStopAnswerState
{
    /// <summary><c>accepted</c>: the mockup version is accepted (accept-note: one click, no text).</summary>
    Accepted,

    /// <summary><c>feedback</c>: a sketch went to the agent about the mockup version; <see cref="ReviewStopAnswer.Sketch"/> names it.</summary>
    Feedback,

    /// <summary><c>reviewed</c>: a review went out for the spec stop's round; the stop stays until the lead writes the next round.</summary>
    Reviewed,

    /// <summary><c>approved</c>: 規格 OK，開始 or 這幾項 OK，繼續 (approve-scope, approve-vs-gate).</summary>
    Approved,
}

/// <summary>One answer of <c>.sforge/review-stop-answers.json</c>, written by the app (review-files decision).</summary>
public sealed record ReviewStopAnswer(string StopId, ReviewStopAnswerState State, int? Sketch, int? Round, DateTimeOffset At);

/// <summary>Reads the lead's review stops and appends the developer's answers, under a worktree's <c>.sforge</c> folder.</summary>
public interface IReviewStopStore
{
    /// <summary>The stops of <c>review-stop.json</c> in file order; empty when the file is missing or unreadable.</summary>
    IReadOnlyList<ReviewStop> ReadStops(string worktree);

    /// <summary>The answers of <c>review-stop-answers.json</c> in file order; empty when the file is missing or unreadable.</summary>
    IReadOnlyList<ReviewStopAnswer> ReadAnswers(string worktree);

    /// <summary>Adds <paramref name="answer"/> to <c>review-stop-answers.json</c>, keeping the earlier answers; never touches <c>review-stop.json</c>.</summary>
    void Append(string worktree, ReviewStopAnswer answer);

    /// <summary>True when the mockup file <paramref name="reference"/> (relative to the worktree) exists.</summary>
    bool RefExists(string worktree, string reference);
}

/// <summary>The rules over the stops and their answers.</summary>
public static class ReviewStops
{
    /// <summary>
    /// The stops that wait for the developer, in file order: a stop waits while no answer names its id; a spec stop
    /// waits while no answer names its id with its round (a new round of the same stop waits again).
    /// </summary>
    public static IReadOnlyList<ReviewStop> Waiting(IReadOnlyList<ReviewStop> stops, IReadOnlyList<ReviewStopAnswer> answers) =>
        throw new NotImplementedException();

    /// <summary>The newest answer to <paramref name="stop"/> (for a spec stop: of its round); null when there is none.</summary>
    public static ReviewStopAnswer? AnswerOf(ReviewStop stop, IReadOnlyList<ReviewStopAnswer> answers) =>
        throw new NotImplementedException();
}

/// <summary>The review stops of a worktree on disk: <c>.sforge/review-stop.json</c> and <c>.sforge/review-stop-answers.json</c>.</summary>
public sealed class ReviewStopStore : IReviewStopStore
{
    public IReadOnlyList<ReviewStop> ReadStops(string worktree) => throw new NotImplementedException();

    public IReadOnlyList<ReviewStopAnswer> ReadAnswers(string worktree) => throw new NotImplementedException();

    public void Append(string worktree, ReviewStopAnswer answer) => throw new NotImplementedException();

    public bool RefExists(string worktree, string reference) => throw new NotImplementedException();
}
