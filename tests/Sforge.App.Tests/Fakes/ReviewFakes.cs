using Sforge.App.Core.Review;

namespace Sforge.App.Tests.Fakes;

/// <summary>A review store in memory, by worktree; <see cref="Replies"/> stands for the agent's review-replies.md.</summary>
public sealed class FakeReviewStore : IReviewStore
{
    public Dictionary<string, ReviewFile> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, Dictionary<string, IReadOnlyList<string>>> Replies { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int Saves { get; private set; }

    public ReviewFile Load(string worktree) => Files.GetValueOrDefault(worktree) ?? ReviewFile.Empty;

    public void Save(string worktree, ReviewFile review)
    {
        Files[worktree] = review;
        Saves++;
    }

    public IReadOnlyDictionary<string, IReadOnlyList<string>> ReadReplies(string worktree) =>
        Replies.TryGetValue(worktree, out var replies) ? replies : new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>The agent wrote <paramref name="text"/> under "## <paramref name="commentId"/>".</summary>
    public void Reply(string worktree, string commentId, string text)
    {
        if (!Replies.TryGetValue(worktree, out var replies))
        {
            replies = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            Replies[worktree] = replies;
        }

        replies[commentId] = [.. replies.GetValueOrDefault(commentId) ?? [], text];
    }
}
