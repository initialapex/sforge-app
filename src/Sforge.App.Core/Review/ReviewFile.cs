using System.Text.Json.Serialization;

namespace Sforge.App.Core.Review;

/// <summary>Whether a comment waits in the developer's draft or went out with a review.</summary>
public enum CommentState
{
    Draft,
    Sent,
}

/// <summary>
/// One comment of a review (store decision). A thread's root has <see cref="ReplyTo"/> null and carries
/// <see cref="Resolved"/>; a follow-up names the root in <see cref="ReplyTo"/>. <see cref="LineText"/> is the line's
/// text when the comment was written; <see cref="Round"/> is the review it went out with.
/// </summary>
public sealed record ReviewComment(
    string Id,
    string Anchor,
    string LineText,
    string Text,
    CommentState State,
    string? ReplyTo,
    bool Resolved,
    DateTimeOffset CreatedAt,
    int? Round)
{
    /// <summary>
    /// On a resolved root: the agent knows it is resolved, from an all-resolved review or an approve (resolved-told
    /// decision). A file without it reads as not told.
    /// </summary>
    [JsonIgnore] // Stub: not stored yet.
    public bool ResolvedTold { get; init; }
}

/// <summary>One submitted review: its number from 1, when it went out, and the overall comment.</summary>
public sealed record ReviewRound(int Number, DateTimeOffset SentAt, string? Overall);

/// <summary>
/// The content of a worktree's <c>.sforge/review.json</c>: the comments, the submitted rounds, and the spec lines at
/// the last submit (<see cref="Snapshot"/>, null before the first), the base of the changes view.
/// </summary>
public sealed record ReviewFile(
    int NextId,
    IReadOnlyList<ReviewComment> Comments,
    IReadOnlyList<ReviewRound> Rounds,
    IReadOnlyList<SpecLine>? Snapshot)
{
    public static ReviewFile Empty { get; } = new(1, [], [], null);
}

/// <summary>Reads and writes a worktree's review: <c>.sforge/review.json</c> and the agent's <c>.sforge/review-replies.md</c>.</summary>
public interface IReviewStore
{
    /// <summary>The review of <paramref name="worktree"/>; <see cref="ReviewFile.Empty"/> when there is none.</summary>
    ReviewFile Load(string worktree);

    void Save(string worktree, ReviewFile review);

    /// <summary>The agent's replies by comment id (<see cref="ReviewReplies.Parse"/>); empty when the file is missing.</summary>
    IReadOnlyDictionary<string, IReadOnlyList<string>> ReadReplies(string worktree);
}

/// <summary>The file names of a review under a worktree's <c>.sforge</c> folder.</summary>
public static class ReviewPaths
{
    public const string ReviewFileName = "review.json";

    public const string RepliesFileName = "review-replies.md";

    /// <summary>The path the agent is asked to write, relative to the worktree.</summary>
    public const string RepliesRelative = ".sforge/review-replies.md";

    /// <summary>The review stops the lead writes; the app only reads it (review-files decision).</summary>
    public const string StopsFileName = "review-stop.json";

    /// <summary>The developer's answers to the review stops; the app writes it, the lead only reads it (review-files).</summary>
    public const string StopAnswersFileName = "review-stop-answers.json";
}
