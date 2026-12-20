using System.Text.Json;
using Sforge.App.Core.Sketches;

namespace Sforge.App.Core.Tests.Sketches;

/// <summary>
/// The sketches on disk (handoff-format decision): drafts survive a restart, and a sent sketch is
/// .sforge/sketches/sketch-&lt;n&gt;.json with the boxes, their parents and the strokes, next to sketch-&lt;n&gt;.png.
/// </summary>
public sealed class SketchStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 20, 3, 0, TimeSpan.FromHours(8));

    private readonly string _worktree = Path.Combine(Path.GetTempPath(), "sforge-app-tests", Guid.NewGuid().ToString("N"));

    public SketchStoreTests() => Directory.CreateDirectory(Path.Combine(_worktree, ".sforge"));

    public void Dispose()
    {
        if (Directory.Exists(_worktree))
        {
            Directory.Delete(_worktree, recursive: true);
        }
    }

    // Sketch 1 of sketch.send: a toolbar with a search box inside it, a pen stroke and an arrow.
    private static SketchDocument SketchOne(DateTimeOffset? sentAt) => new(
        1,
        SketchBase.Blank,
        "工具列移到上面",
        [new SketchBox("b1", "工具列", 208, 64, 1056, 88, null), new SketchBox("b2", "搜尋", 224, 96, 288, 32, "b1")],
        [
            new SketchStroke("s1", SketchStroke.PenKind, [new(40, 40), new(60, 52), new(90, 48)]),
            new SketchStroke("s2", SketchStroke.ArrowKind, [new(1040, 640), new(1160, 110)]),
        ],
        sentAt);

    private string File(string relative) => Path.Combine(_worktree, relative.Replace('/', Path.DirectorySeparatorChar));

    [Fact]
    [Trait("AC", "sketch.send")]
    public void WriteSent_WritesThePngAndTheJson_WithBoxesParentsAndStrokes()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

        new SketchStore().WriteSent(_worktree, SketchOne(Now), png);

        Assert.Equal(png, System.IO.File.ReadAllBytes(File(".sforge/sketches/sketch-1.png")));
        using var json = JsonDocument.Parse(System.IO.File.ReadAllText(File(".sforge/sketches/sketch-1.json")));
        var root = json.RootElement;
        Assert.Equal(1, root.GetProperty("sketch").GetInt32());
        Assert.Equal("工具列移到上面", root.GetProperty("note").GetString());
        Assert.Equal("blank", root.GetProperty("base").GetProperty("kind").GetString());
        var boxes = root.GetProperty("boxes");
        Assert.Equal(2, boxes.GetArrayLength());
        Assert.Equal("工具列", boxes[0].GetProperty("label").GetString());
        Assert.Equal(JsonValueKind.Null, boxes[0].GetProperty("parent").ValueKind);
        Assert.Equal("b1", boxes[1].GetProperty("parent").GetString());
        Assert.Equal(224, boxes[1].GetProperty("x").GetDouble());
        var strokes = root.GetProperty("strokes");
        Assert.Equal("pen", strokes[0].GetProperty("kind").GetString());
        Assert.Equal(3, strokes[0].GetProperty("points").GetArrayLength());
        Assert.Equal("arrow", strokes[1].GetProperty("kind").GetString());
        Assert.Equal(1040, strokes[1].GetProperty("from")[0].GetDouble());
        Assert.Equal(110, strokes[1].GetProperty("to")[1].GetDouble());
    }

    [Fact]
    [Trait("AC", "sketch.send")]
    public void AfterWriteSent_TheSketchIsListedOnce_AsSent()
    {
        var store = new SketchStore();
        store.SaveDraft(_worktree, SketchOne(null));

        store.WriteSent(_worktree, SketchOne(Now), [1]);

        var listed = Assert.Single(store.List(_worktree));
        Assert.Equal(Now, listed.SentAt);
    }

    [Fact]
    [Trait("AC", "sketch.draft-persist")]
    public void ADraft_SurvivesANewStore_WithTheSameContent()
    {
        new SketchStore().SaveDraft(_worktree, SketchOne(null));

        var listed = Assert.Single(new SketchStore().List(_worktree));

        Assert.Equal(1, listed.Number);
        Assert.Null(listed.SentAt);
        Assert.Equal("工具列移到上面", listed.Note);
        Assert.Equal(
            [("b1", "工具列", 208d, 64d, 1056d, 88d, (string?)null), ("b2", "搜尋", 224d, 96d, 288d, 32d, "b1")],
            listed.Boxes.Select(b => (b.Id, b.Label, b.X, b.Y, b.W, b.H, b.Parent)));
        Assert.Equal([SketchStroke.PenKind, SketchStroke.ArrowKind], listed.Strokes.Select(s => s.Kind));
        Assert.Equal([new SketchPoint(1040, 640), new SketchPoint(1160, 110)], listed.Strokes[1].Points);
    }

    [Fact]
    [Trait("AC", "sketch.draft-persist")]
    public void DeleteDraft_RemovesIt()
    {
        var store = new SketchStore();
        store.SaveDraft(_worktree, SketchOne(null));

        store.DeleteDraft(_worktree, 1);

        Assert.Empty(new SketchStore().List(_worktree));
    }
}
