using Sforge.App.Core.Sketches;

namespace Sforge.App.Core.Tests.Sketches;

/// <summary>
/// The canvas geometry (box-features decision): the 16 px grid, the parent of a box from its position, and moving a
/// parent with its children.
/// </summary>
public sealed class SketchLayoutTests
{
    private static readonly SketchBox A = new("a", "A", 0, 0, 400, 300, null);
    private static readonly SketchBox B = new("b", "B", 32, 32, 100, 50, null);

    private static SketchBox Of(IReadOnlyList<SketchBox> boxes, string id) => Assert.Single(boxes, b => b.Id == id);

    [Fact]
    [Trait("AC", "sketch.nesting")]
    public void ABoxFullyInsideAnother_HasItAsParent()
    {
        var boxes = SketchLayout.WithParents([A, B]);

        Assert.Equal("a", Of(boxes, "b").Parent);
        Assert.Null(Of(boxes, "a").Parent);
    }

    [Fact]
    [Trait("AC", "sketch.nesting")]
    public void MovingTheParent_MovesTheChildByTheSameAmount_AndKeepsItAChild()
    {
        var boxes = SketchLayout.WithParents([A, B]);

        var moved = SketchLayout.Move(boxes, "a", 64, 64);

        Assert.Equal((64d, 64d), (Of(moved, "a").X, Of(moved, "a").Y));
        Assert.Equal((96d, 96d), (Of(moved, "b").X, Of(moved, "b").Y));
        Assert.Equal("a", Of(moved, "b").Parent);
    }

    [Fact]
    [Trait("AC", "sketch.nesting")]
    public void ABoxDraggedHalfOutside_HasNoParent()
    {
        var boxes = SketchLayout.WithParents([A, B]);

        var moved = SketchLayout.Move(boxes, "b", 300, 0);

        Assert.Equal(332d, Of(moved, "b").X);
        Assert.Null(Of(moved, "b").Parent);
    }

    [Fact]
    [Trait("AC", "sketch.nesting")]
    public void TheSmallestHoldingBox_IsTheParent()
    {
        var c = new SketchBox("c", "C", 40, 40, 20, 20, null);

        var boxes = SketchLayout.WithParents([A, B, c]);

        Assert.Equal("b", Of(boxes, "c").Parent);
    }

    [Fact]
    [Trait("AC", "sketch.nesting")]
    public void Snap_GoesToTheNearest16()
    {
        Assert.Equal(32d, SketchLayout.Snap(37));
        Assert.Equal(48d, SketchLayout.Snap(41));
        Assert.Equal(0d, SketchLayout.Snap(7));
    }
}
