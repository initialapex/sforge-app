using Sforge.App.Core.Review;

namespace Sforge.App.Core.Tests.Review;

/// <summary>The agent's answers in review-replies.md, one "## c&lt;n&gt;" heading per comment (reply-channel).</summary>
public sealed class ReviewRepliesTests
{
    [Fact]
    [Trait("AC", "spec-review.replies")]
    public void Parse_TheTextUnderEachHeading_IsThatCommentsReply()
    {
        var replies = ReviewReplies.Parse("## c1\nYes, changed to a file.\n\n## c2\n第一行\n- 第二行\n");

        Assert.Equal(["Yes, changed to a file."], replies["c1"]);
        Assert.Equal(["第一行\n- 第二行"], replies["c2"]);
    }

    [Fact]
    [Trait("AC", "spec-review.replies")]
    public void Parse_TextBeforeTheFirstHeading_IsIgnored()
    {
        var replies = ReviewReplies.Parse("# Replies\nSome intro.\n## c3\nDone.\n");

        Assert.Equal(["c3"], replies.Keys);
        Assert.Equal(["Done."], replies["c3"]);
    }

    [Fact]
    [Trait("AC", "spec-review.replies")]
    public void Parse_AHeadingWrittenTwice_KeepsBothTextsInOrder()
    {
        var replies = ReviewReplies.Parse("## c1\nFirst answer.\n## c2\nOther.\n## c1\nSecond answer.\n");

        Assert.Equal(["First answer.", "Second answer."], replies["c1"]);
    }

    [Fact]
    [Trait("AC", "spec-review.replies")]
    public void Parse_CrLfLineEnds_GiveTheSameReplies()
    {
        var replies = ReviewReplies.Parse("## c1\r\nYes.\r\n## c2\r\nNo.\r\n");

        Assert.Equal(["Yes."], replies["c1"]);
        Assert.Equal(["No."], replies["c2"]);
    }
}
