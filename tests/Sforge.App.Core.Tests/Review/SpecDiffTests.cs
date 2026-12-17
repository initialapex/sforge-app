using Sforge.App.Core.Review;

namespace Sforge.App.Core.Tests.Review;

/// <summary>Changes since the last submit, by anchor, with a word diff (diff-view decision).</summary>
public sealed class SpecDiffTests
{
    private static SpecLine Line(string anchor, string text, string? detail = null) =>
        new(anchor, anchor.StartsWith("Decision-", StringComparison.Ordinal) ? SpecLineKind.Decision : SpecLineKind.CaseStep, text, detail);

    private static string Join(IEnumerable<DiffToken> tokens, params DiffOp[] ops) =>
        string.Concat(tokens.Where(t => ops.Contains(t.Op)).Select(t => t.Text));

    [Fact]
    [Trait("AC", "spec-review.diff")]
    public void Compare_MarksEachLineByAnchor()
    {
        SpecLine[] before = [Line("Decision-a", "same"), Line("Decision-b", "stay WPF"), Line("Decision-c", "gone")];
        SpecLine[] after = [Line("Decision-a", "same"), Line("Decision-b", "stay native WPF"), Line("Decision-d", "new")];

        var changes = SpecDiff.Compare(before, after).ToDictionary(c => c.Anchor);

        Assert.Equal(ChangeKind.Unchanged, changes["Decision-a"].Kind);
        Assert.Equal(ChangeKind.Changed, changes["Decision-b"].Kind);
        Assert.Equal(ChangeKind.Removed, changes["Decision-c"].Kind);
        Assert.Equal(ChangeKind.Added, changes["Decision-d"].Kind);
        Assert.Null(changes["Decision-d"].Old);
        Assert.Null(changes["Decision-c"].New);
    }

    [Fact]
    [Trait("AC", "spec-review.diff")]
    public void Compare_AChangedWhy_IsAChangedLine_WithADetailDiff()
    {
        var change = Assert.Single(SpecDiff.Compare([Line("Decision-a", "same", "old why")], [Line("Decision-a", "same", "new why")]));

        Assert.Equal(ChangeKind.Changed, change.Kind);
        Assert.Equal("new why", Join(change.DetailDiff, DiffOp.Same, DiffOp.Inserted));
        Assert.Equal("old why", Join(change.DetailDiff, DiffOp.Same, DiffOp.Deleted));
    }

    [Fact]
    [Trait("AC", "spec-review.diff")]
    public void Compare_ARemovedLine_FollowsTheLineBeforeItInTheOldSpec()
    {
        SpecLine[] before = [Line("CaseStep-x-1", "one"), Line("CaseStep-x-2", "two"), Line("CaseStep-y-1", "three")];
        SpecLine[] after = [Line("CaseStep-x-1", "one"), Line("CaseStep-y-1", "three")];

        var anchors = SpecDiff.Compare(before, after).Select(c => c.Anchor);

        Assert.Equal(["CaseStep-x-1", "CaseStep-x-2", "CaseStep-y-1"], anchors);
    }

    [Fact]
    [Trait("AC", "spec-review.diff")]
    public void Compare_KeepsTheOrderOfTheLinesNow()
    {
        SpecLine[] before = [Line("Decision-a", "a")];
        SpecLine[] after = [Line("Decision-z", "z"), Line("Decision-a", "a"), Line("Decision-m", "m")];

        Assert.Equal(["Decision-z", "Decision-a", "Decision-m"], SpecDiff.Compare(before, after).Select(c => c.Anchor));
    }

    [Fact]
    [Trait("AC", "spec-review.diff")]
    public void Words_SameAndInserted_GiveTheNewText_SameAndDeleted_GiveTheOldText()
    {
        var tokens = SpecDiff.Words("stay WPF for now", "stay native WPF");

        Assert.Equal("stay native WPF", Join(tokens, DiffOp.Same, DiffOp.Inserted));
        Assert.Equal("stay WPF for now", Join(tokens, DiffOp.Same, DiffOp.Deleted));
        Assert.Equal("native", Join(tokens, DiffOp.Inserted).Trim());
        Assert.Equal("for now", Join(tokens, DiffOp.Deleted).Trim());
    }

    [Fact]
    [Trait("AC", "spec-review.diff")]
    public void Words_ChineseText_IsComparedPerCharacter()
    {
        var tokens = SpecDiff.Words("維持原生介面", "維持網頁介面");

        Assert.Equal("網頁", Join(tokens, DiffOp.Inserted));
        Assert.Equal("原生", Join(tokens, DiffOp.Deleted));
        Assert.Equal("維持介面", Join(tokens, DiffOp.Same));
    }

    [Fact]
    [Trait("AC", "spec-review.diff")]
    public void Compare_AnUnchangedLine_HasNoDiff()
    {
        var change = Assert.Single(SpecDiff.Compare([Line("Decision-a", "same", "why")], [Line("Decision-a", "same", "why")]));

        Assert.Equal(ChangeKind.Unchanged, change.Kind);
        Assert.Empty(change.TextDiff);
        Assert.Empty(change.DetailDiff);
    }
}
