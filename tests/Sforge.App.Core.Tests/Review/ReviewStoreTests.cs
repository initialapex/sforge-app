using Sforge.App.Core.Review;

namespace Sforge.App.Core.Tests.Review;

/// <summary>The review on disk: .sforge/review.json and the agent's .sforge/review-replies.md (store, reply-channel).</summary>
public sealed class ReviewStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 23, 40, 0, TimeSpan.FromHours(8));

    private readonly string _worktree = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));
    private readonly ReviewStore _store = new();

    public ReviewStoreTests() => Directory.CreateDirectory(Path.Combine(_worktree, ".sforge"));

    public void Dispose()
    {
        if (Directory.Exists(_worktree))
        {
            Directory.Delete(_worktree, recursive: true);
        }
    }

    [Fact]
    [Trait("AC", "spec-review.store")]
    public void Load_WithoutAFile_IsAnEmptyReview()
    {
        var review = _store.Load(_worktree);

        Assert.Empty(review.Comments);
        Assert.Empty(review.Rounds);
        Assert.Null(review.Snapshot);
    }

    [Fact]
    [Trait("AC", "spec-review.store")]
    public void SaveThenLoad_GivesTheSameReview()
    {
        var review = new ReviewFile(
            4,
            [
                new ReviewComment("c1", "Decision-store", "review.json", "為什麼不用記憶體？", CommentState.Sent, null, true, Now, 1),
                new ReviewComment("c2", "CaseStep-a.b-2", "send -> sent", "Also the error", CommentState.Draft, null, false, Now.AddMinutes(1), null),
                new ReviewComment("c3", "Decision-store", "review.json", "OK", CommentState.Draft, "c1", false, Now.AddMinutes(2), null),
            ],
            [new ReviewRound(1, Now, "整體看起來可以")],
            [new SpecLine("Goal", SpecLineKind.Goal, "The goal", null), new SpecLine("Decision-store", SpecLineKind.Decision, "review.json", "why")]);

        _store.Save(_worktree, review);
        var loaded = _store.Load(_worktree);

        Assert.True(File.Exists(Path.Combine(_worktree, ".sforge", ReviewPaths.ReviewFileName)));
        Assert.Equal(review.NextId, loaded.NextId);
        Assert.Equal(review.Comments, loaded.Comments);
        Assert.Equal(review.Rounds, loaded.Rounds);
        Assert.Equal(review.Snapshot, loaded.Snapshot);
    }

    [Fact]
    [Trait("AC", "spec-review.resolved-told-file")]
    public void ResolvedTold_IsFalseInAnOlderFile_AndIsKeptOnceSaved()
    {
        File.WriteAllText(
            Path.Combine(_worktree, ".sforge", ReviewPaths.ReviewFileName),
            """
            {
              "nextId": 2,
              "comments": [
                {
                  "id": "c1", "anchor": "Decision-store", "lineText": "review.json", "text": "Why?", "state": "sent",
                  "replyTo": null, "resolved": true, "createdAt": "2026-12-17T23:40:00+08:00", "round": 1
                }
              ],
              "rounds": [{ "number": 1, "sentAt": "2026-12-17T23:40:00+08:00", "overall": null }],
              "snapshot": null
            }
            """);

        var older = _store.Load(_worktree);

        var comment = Assert.Single(older.Comments);
        Assert.Equal(("c1", "Why?", true, false), (comment.Id, comment.Text, comment.Resolved, comment.ResolvedTold));

        _store.Save(_worktree, older with { Comments = [comment with { ResolvedTold = true }] });

        Assert.True(Assert.Single(_store.Load(_worktree).Comments).ResolvedTold);
    }

    [Fact]
    [Trait("AC", "spec-review.replies")]
    public void ReadReplies_ReadsTheAgentsFile_AndIsEmptyWithoutIt()
    {
        Assert.Empty(_store.ReadReplies(_worktree));

        File.WriteAllText(Path.Combine(_worktree, ".sforge", ReviewPaths.RepliesFileName), "## c1\n改成存檔了。\n");

        Assert.Equal(["改成存檔了。"], _store.ReadReplies(_worktree)["c1"]);
    }
}
