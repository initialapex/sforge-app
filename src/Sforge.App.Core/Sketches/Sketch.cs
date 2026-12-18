namespace Sforge.App.Core.Sketches;

/// <summary>
/// One sketch of a workshop's 草圖 tab (handoff-format decision): what it is drawn on, the developer's one-line note,
/// the boxes and the strokes. <see cref="SentAt"/> is null for a draft. Coordinates are DPI-independent units: base
/// image pixels divided by <see cref="SketchBase.Scale"/> (capture-scale decision).
/// </summary>
public sealed record SketchDocument(
    int Number,
    SketchBase Base,
    string Note,
    IReadOnlyList<SketchBox> Boxes,
    IReadOnlyList<SketchStroke> Strokes,
    DateTimeOffset? SentAt);

/// <summary>
/// What a sketch is drawn on: <see cref="Kind"/> is <c>blank</c> or <c>mockup</c> (with the mockup's
/// <see cref="Version"/> and <see cref="Ref"/>); the base image's size in pixels and the display scale it was captured at
/// (a blank base is 1280×720 at scale 1).
/// </summary>
public sealed record SketchBase(string Kind, int? Version, string? Ref, int PixelWidth, int PixelHeight, double Scale)
{
    public const string BlankKind = "blank";

    public const string MockupKind = "mockup";

    /// <summary>The blank canvas: 1280×720 at scale 1.</summary>
    public static SketchBase Blank { get; } = new(BlankKind, null, null, 1280, 720, 1.0);
}

/// <summary>A labelled box; <see cref="Parent"/> is the id of the smallest box it lies fully inside, or null (box-features).</summary>
public sealed record SketchBox(string Id, string Label, double X, double Y, double W, double H, string? Parent);

/// <summary>A stroke: <see cref="Kind"/> <c>pen</c> (free hand, its points) or <c>arrow</c> (straight, two points: from, to).</summary>
public sealed record SketchStroke(string Id, string Kind, IReadOnlyList<SketchPoint> Points)
{
    public const string PenKind = "pen";

    public const string ArrowKind = "arrow";
}

/// <summary>A point in sketch units.</summary>
public readonly record struct SketchPoint(double X, double Y);

/// <summary>Keeps a worktree's sketches: drafts survive a restart; a sent sketch is its JSON and PNG under <c>.sforge/sketches</c>.</summary>
public interface ISketchStore
{
    /// <summary>Every sketch of the worktree, drafts and sent ones, by number; empty when there is none.</summary>
    IReadOnlyList<SketchDocument> List(string worktree);

    /// <summary>Saves a draft (its <see cref="SketchDocument.SentAt"/> is null), replacing the draft of the same number.</summary>
    void SaveDraft(string worktree, SketchDocument sketch);

    /// <summary>Removes the draft of <paramref name="number"/>; nothing happens when there is none.</summary>
    void DeleteDraft(string worktree, int number);

    /// <summary>
    /// Writes the sent sketch as <c>.sforge/sketches/sketch-&lt;n&gt;.json</c> and <c>sketch-&lt;n&gt;.png</c>; from then on
    /// <see cref="List"/> returns it as sent, not as a draft.
    /// </summary>
    void WriteSent(string worktree, SketchDocument sketch, byte[] png);

    /// <summary>
    /// Keeps the captured mockup screen that sketch <paramref name="number"/> is drawn on, so a draft shows it again after
    /// a restart; a store that keeps no images ignores it.
    /// </summary>
    void SaveBaseImage(string worktree, int number, byte[] png)
    {
    }

    /// <summary>The base image kept for sketch <paramref name="number"/>; null when there is none.</summary>
    byte[]? ReadBaseImage(string worktree, int number) => null;
}

/// <summary>Where the sketches live, relative to the worktree.</summary>
public static class SketchPaths
{
    public const string FolderRelative = ".sforge/sketches";

    /// <summary><c>.sforge/sketches/sketch-&lt;n&gt;.json</c>.</summary>
    public static string JsonRelative(int number) => $"{FolderRelative}/sketch-{number}.json";

    /// <summary><c>.sforge/sketches/sketch-&lt;n&gt;.png</c>.</summary>
    public static string PngRelative(int number) => $"{FolderRelative}/sketch-{number}.png";
}
