using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Text.Unicode;

namespace Sforge.App.Core.Sketches;

/// <summary>
/// The sketches of a worktree on disk, under <c>.sforge/sketches</c> (handoff-format, review-files-format): a sent sketch
/// is <c>sketch-&lt;n&gt;.json</c> with <c>sketch-&lt;n&gt;.png</c>, a draft is <c>sketch-&lt;n&gt;.draft.json</c> in the
/// same format, and a captured base is <c>sketch-&lt;n&gt;.base.png</c>.
/// </summary>
public sealed partial class SketchStore : ISketchStore
{
    // The agent reads the JSON: Chinese labels stay readable instead of \u escapes.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    public IReadOnlyList<SketchDocument> List(string worktree)
    {
        var folder = Folder(worktree);
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var sketches = new Dictionary<int, SketchDocument>();
        foreach (var path in Directory.EnumerateFiles(folder, "sketch-*.json"))
        {
            if (FileName().Match(Path.GetFileName(path)) is not { Success: true } match
                || !int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                || Read(path) is not { } sketch)
            {
                continue;
            }

            // A sent sketch wins over a draft of the same number that a crash left behind.
            var isDraft = match.Groups["draft"].Success;
            if (!isDraft || !sketches.ContainsKey(number))
            {
                sketches[number] = sketch with { Number = number, SentAt = isDraft ? null : sketch.SentAt };
            }
        }

        return [.. sketches.Values.OrderBy(s => s.Number)];
    }

    public void SaveDraft(string worktree, SketchDocument sketch)
    {
        ArgumentNullException.ThrowIfNull(sketch);
        Write(DraftPath(worktree, sketch.Number), Encoding.UTF8.GetBytes(JsonSerializer.Serialize(ToFile(sketch with { SentAt = null }), Json)));
    }

    public void DeleteDraft(string worktree, int number)
    {
        Delete(DraftPath(worktree, number));
        Delete(BasePath(worktree, number));
    }

    public void WriteSent(string worktree, SketchDocument sketch, byte[] png)
    {
        ArgumentNullException.ThrowIfNull(sketch);
        ArgumentNullException.ThrowIfNull(png);

        // The PNG first: once the JSON is there, the sketch is sent and both files are complete.
        Write(Path.Combine(worktree, SketchPaths.PngRelative(sketch.Number)), png);
        Write(Path.Combine(worktree, SketchPaths.JsonRelative(sketch.Number)), Encoding.UTF8.GetBytes(JsonSerializer.Serialize(ToFile(sketch), Json)));
        Delete(DraftPath(worktree, sketch.Number));
    }

    public void SaveBaseImage(string worktree, int number, byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        Write(BasePath(worktree, number), png);
    }

    public byte[]? ReadBaseImage(string worktree, int number)
    {
        try
        {
            var path = BasePath(worktree, number);
            return File.Exists(path) ? File.ReadAllBytes(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Folder(string worktree)
    {
        ArgumentException.ThrowIfNullOrEmpty(worktree);
        return Path.Combine(worktree, SketchPaths.FolderRelative);
    }

    private static string DraftPath(string worktree, int number) =>
        Path.Combine(Folder(worktree), string.Create(CultureInfo.InvariantCulture, $"sketch-{number}.draft.json"));

    private static string BasePath(string worktree, int number) =>
        Path.Combine(Folder(worktree), string.Create(CultureInfo.InvariantCulture, $"sketch-{number}.base.png"));

    // Written beside the file, then moved over it, so the agent never reads half a sketch.
    private static void Write(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
    }

    private static void Delete(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    // The sketch of the file; null when it is being written or not a sketch (no sketch rather than a crash).
    private static SketchDocument? Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<SketchFile>(File.ReadAllText(path), Json) is { } file ? FromFile(file) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static SketchFile ToFile(SketchDocument sketch) => new(
        sketch.Number,
        new BaseFile(sketch.Base.Kind, sketch.Base.Version, sketch.Base.Ref, sketch.Base.PixelWidth, sketch.Base.PixelHeight, sketch.Base.Scale),
        sketch.Note,
        [.. sketch.Boxes.Select(b => new BoxFile(b.Id, b.Label, b.X, b.Y, b.W, b.H, b.Parent))],
        [.. sketch.Strokes.Select(s => s.Kind == SketchStroke.ArrowKind && s.Points.Count >= 2
            ? new StrokeFile(s.Id, s.Kind, null, Pair(s.Points[0]), Pair(s.Points[^1]))
            : new StrokeFile(s.Id, s.Kind, [.. s.Points.Select(Pair)], null, null))],
        sketch.SentAt);

    private static SketchDocument FromFile(SketchFile file)
    {
        var b = file.Base;
        var sketchBase = b is null
            ? SketchBase.Blank
            : new SketchBase(b.Kind ?? SketchBase.BlankKind, b.Version, b.Ref, b.PixelWidth ?? 1280, b.PixelHeight ?? 720, b.Scale is > 0 ? b.Scale.Value : 1.0);
        var strokes = (file.Strokes ?? []).OfType<StrokeFile>().Select((s, k) => new SketchStroke(
            string.IsNullOrEmpty(s.Id) ? "s" + (k + 1).ToString(CultureInfo.InvariantCulture) : s.Id,
            s.Kind ?? SketchStroke.PenKind,
            s.Kind == SketchStroke.ArrowKind ? [.. new[] { s.From, s.To }.OfType<double[]>().Select(Point)] : [.. (s.Points ?? []).OfType<double[]>().Select(Point)]));
        return new SketchDocument(
            file.Sketch,
            sketchBase,
            file.Note ?? string.Empty,
            [.. (file.Boxes ?? []).OfType<BoxFile>().Where(x => !string.IsNullOrEmpty(x.Id)).Select(x => new SketchBox(x.Id!, x.Label ?? string.Empty, x.X, x.Y, x.W, x.H, x.Parent))],
            [.. strokes.Where(s => s.Points.Count > 0)],
            file.SentAt);
    }

    private static double[] Pair(SketchPoint point) => [point.X, point.Y];

    private static SketchPoint Point(double[] pair) => pair.Length >= 2 ? new SketchPoint(pair[0], pair[1]) : default;

    [GeneratedRegex(@"^sketch-(?<n>\d+)(?<draft>\.draft)?\.json$", RegexOptions.CultureInvariant)]
    private static partial Regex FileName();

    // review-files-format: sketch, base{kind,version,ref,pixelWidth,pixelHeight,scale}, note, boxes[...], strokes[pen points |
    // arrow from,to]; sentAt marks a sent sketch.
    private sealed record SketchFile(
        int Sketch,
        BaseFile? Base,
        string? Note,
        IReadOnlyList<BoxFile?>? Boxes,
        IReadOnlyList<StrokeFile?>? Strokes,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? SentAt);

    private sealed record BaseFile(string? Kind, int? Version, string? Ref, int? PixelWidth, int? PixelHeight, double? Scale);

    private sealed record BoxFile(string? Id, string? Label, double X, double Y, double W, double H, string? Parent);

    private sealed record StrokeFile(
        string? Id,
        string? Kind,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<double[]>? Points,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double[]? From,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double[]? To);
}
