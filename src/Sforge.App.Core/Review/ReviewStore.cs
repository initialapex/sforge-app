namespace Sforge.App.Core.Review;

/// <summary>The review of a worktree on disk, under its <c>.sforge</c> folder.</summary>
public sealed class ReviewStore : IReviewStore
{
    public ReviewFile Load(string worktree) => throw new NotImplementedException();

    public void Save(string worktree, ReviewFile review) => throw new NotImplementedException();

    public IReadOnlyDictionary<string, IReadOnlyList<string>> ReadReplies(string worktree) => throw new NotImplementedException();
}

/// <summary>Reads the agent's <c>review-replies.md</c> (reply-channel decision).</summary>
public static class ReviewReplies
{
    /// <summary>
    /// The text under each <c>## c&lt;n&gt;</c> heading, trimmed, by comment id; text before the first heading is
    /// ignored; a heading written more than once keeps every text, in order.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Parse(string markdown) => throw new NotImplementedException();
}
