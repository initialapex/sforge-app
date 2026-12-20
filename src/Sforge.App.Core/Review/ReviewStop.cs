using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sforge.App.Core.Review;

/// <summary>What a review stop asks the developer to review: a mockup version, the spec before the gate, or low-confidence items.</summary>
public enum ReviewStopKind
{
    /// <summary><c>mockup</c>: a version of the ui-ux mockup (review-stop decision).</summary>
    Mockup,

    /// <summary><c>spec-final</c>: the whole spec before the spec gate (spec-review-stop decision).</summary>
    SpecFinal,

    /// <summary><c>spec-mid</c>: low-confidence items during the discussion (spec-review-stop decision).</summary>
    SpecMid,
}

/// <summary>
/// One stop of <c>.sforge/review-stop.json</c>, written by the lead (review-files decision). A mockup stop has
/// <see cref="Version"/> and <see cref="Ref"/> (the mockup file, relative to the worktree); a spec stop has
/// <see cref="Round"/>. <see cref="Summary"/> is the optional note the lead copies from the ui-ux proposal of a mockup
/// version (mockup-summary decision).
/// </summary>
public sealed record ReviewStop(string Id, ReviewStopKind Kind, int? Version, string? Ref, int? Round, DateTimeOffset RequestedAt, string? Summary = null);

/// <summary>The developer's answer to a stop.</summary>
public enum ReviewStopAnswerState
{
    /// <summary><c>accepted</c>: the mockup version is accepted (accept-note: one click, no text).</summary>
    Accepted,

    /// <summary><c>feedback</c>: a sketch went to the agent about the mockup version; <see cref="ReviewStopAnswer.Sketch"/> names it.</summary>
    Feedback,

    /// <summary><c>reviewed</c>: a review went out for the spec stop's round; the stop stays until the lead writes the next round.</summary>
    Reviewed,

    /// <summary><c>approved</c>: 規格 OK，開始 or 這幾項 OK，繼續 (approve-scope, approve-vs-gate).</summary>
    Approved,
}

/// <summary>One answer of <c>.sforge/review-stop-answers.json</c>, written by the app (review-files decision).</summary>
public sealed record ReviewStopAnswer(string StopId, ReviewStopAnswerState State, int? Sketch, int? Round, DateTimeOffset At);

/// <summary>Reads the lead's review stops and appends the developer's answers, under a worktree's <c>.sforge</c> folder.</summary>
public interface IReviewStopStore
{
    /// <summary>The stops of <c>review-stop.json</c> in file order; empty when the file is missing or unreadable.</summary>
    IReadOnlyList<ReviewStop> ReadStops(string worktree);

    /// <summary>
    /// The answers of <c>review-stop-answers.json</c> in file order; an answer that cannot be read is skipped. Empty when
    /// the file is missing or not JSON.
    /// </summary>
    IReadOnlyList<ReviewStopAnswer> ReadAnswers(string worktree);

    /// <summary>Adds <paramref name="answer"/> to <c>review-stop-answers.json</c>, keeping the earlier answers; never touches <c>review-stop.json</c>.</summary>
    void Append(string worktree, ReviewStopAnswer answer);

    /// <summary>
    /// <see cref="Append"/>, and the file name of the backup it made first when the rewrite would drop part of the old
    /// file (answers-backup decision); null when no backup was needed. A store that never backs up keeps this default.
    /// </summary>
    string? AppendWithBackup(string worktree, ReviewStopAnswer answer)
    {
        Append(worktree, answer);
        return null;
    }

    /// <summary>True when the mockup file <paramref name="reference"/> (relative to the worktree) exists.</summary>
    bool RefExists(string worktree, string reference);
}

/// <summary>The rules over the stops and their answers.</summary>
public static class ReviewStops
{
    /// <summary>
    /// The stops that wait for the developer, in file order: at most the newest mockup stop and the newest spec stop,
    /// each while <see cref="AnswerOf"/> finds no answer to it. An older stop that was never answered is superseded and
    /// waits no more (newest-stop-waits decision).
    /// </summary>
    public static IReadOnlyList<ReviewStop> Waiting(IReadOnlyList<ReviewStop> stops, IReadOnlyList<ReviewStopAnswer> answers)
    {
        ArgumentNullException.ThrowIfNull(stops);
        ArgumentNullException.ThrowIfNull(answers);
        var mockup = NewestMockup(stops);
        var spec = NewestSpec(stops);
        return [.. stops.Where(s => (ReferenceEquals(s, mockup) || ReferenceEquals(s, spec)) && AnswerOf(s, answers) is null)];
    }

    /// <summary>The mockup stop of the highest version, the later one in the file when two have it; null without one.</summary>
    public static ReviewStop? NewestMockup(IReadOnlyList<ReviewStop> stops)
    {
        ArgumentNullException.ThrowIfNull(stops);

        // MaxBy keeps the first of equal keys, so the file is read backwards.
        return stops.Where(s => s.Kind == ReviewStopKind.Mockup).Reverse().MaxBy(s => s.Version ?? 0);
    }

    /// <summary>
    /// The spec stop, spec-final or spec-mid, that was requested last, the later one in the file when two were requested
    /// at the same time; null without one.
    /// </summary>
    public static ReviewStop? NewestSpec(IReadOnlyList<ReviewStop> stops)
    {
        ArgumentNullException.ThrowIfNull(stops);
        return stops.Where(s => s.Kind != ReviewStopKind.Mockup).Reverse().MaxBy(s => s.RequestedAt);
    }

    /// <summary>The newest answer to <paramref name="stop"/> (for a spec stop: of its round); null when there is none.</summary>
    public static ReviewStopAnswer? AnswerOf(ReviewStop stop, IReadOnlyList<ReviewStopAnswer> answers)
    {
        ArgumentNullException.ThrowIfNull(stop);
        ArgumentNullException.ThrowIfNull(answers);

        // The app only appends, so the last matching answer is the newest.
        return answers.LastOrDefault(a =>
            string.Equals(a.StopId, stop.Id, StringComparison.Ordinal) && (stop.Kind == ReviewStopKind.Mockup || a.Round == stop.Round));
    }
}

/// <summary>The review stops of a worktree on disk: <c>.sforge/review-stop.json</c> and <c>.sforge/review-stop-answers.json</c>.</summary>
public sealed class ReviewStopStore(TimeProvider? time = null) : IReviewStopStore
{
    // review-files-format: lower-case kebab names ("spec-final", "accepted"); absent fields are left out.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower, allowIntegerValues: false) },
    };

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public IReadOnlyList<ReviewStop> ReadStops(string worktree)
    {
        var file = Read<StopsFile>(FilePath(worktree, ReviewPaths.StopsFileName));

        // An entry without an id or with an unknown kind is the lead's mistake: it is skipped, the others still show.
        return [.. (file?.Stops ?? []).Where(s => !string.IsNullOrEmpty(s?.Id) && KindOf(s.Kind) is not null)
            .Select(s => new ReviewStop(s!.Id!, KindOf(s.Kind)!.Value, s.Version, s.Ref, s.Round, s.RequestedAt ?? DateTimeOffset.MinValue,
                string.IsNullOrWhiteSpace(s.Summary) ? null : s.Summary))];
    }

    public IReadOnlyList<ReviewStopAnswer> ReadAnswers(string worktree)
    {
        var path = FilePath(worktree, ReviewPaths.StopAnswersFileName);
        try
        {
            return File.Exists(path) ? ParseAnswers(File.ReadAllText(path)).Answers : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public void Append(string worktree, ReviewStopAnswer answer) => AppendWithBackup(worktree, answer);

    public string? AppendWithBackup(string worktree, ReviewStopAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var path = FilePath(worktree, ReviewPaths.StopAnswersFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Read without swallowing errors: a file the app cannot read now must not be replaced by the new answer alone.
        var (answers, isLossy) = File.Exists(path) ? ParseAnswers(File.ReadAllText(path)) : ([], false);
        var backup = isLossy ? Backup(path) : null;

        // Write beside the file, then replace it, so the lead never reads half an answer list.
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new AnswersFile([.. answers, answer]), Json), new UTF8Encoding(false));
        File.Move(temp, path, overwrite: true);
        return backup is null ? null : Path.GetFileName(backup);
    }

    public bool RefExists(string worktree, string reference)
    {
        ArgumentException.ThrowIfNullOrEmpty(worktree);
        return !string.IsNullOrWhiteSpace(reference) && File.Exists(Path.Combine(worktree, reference));
    }

    // The readable answers of the file's text, and whether a rewrite from them would lose part of the file: the text is
    // not an object with an answers array, or an entry was skipped (answers-backup decision).
    private static (IReadOnlyList<ReviewStopAnswer> Answers, bool IsLossy) ParseAnswers(string text)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            return ([], true);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("answers", out var entries)
                || entries.ValueKind != JsonValueKind.Array)
            {
                return ([], true);
            }

            var answers = new List<ReviewStopAnswer>();
            foreach (var entry in entries.EnumerateArray())
            {
                if (AnswerOf(entry) is { } answer)
                {
                    answers.Add(answer);
                }
            }

            return (answers, answers.Count != entries.GetArrayLength());
        }
    }

    // One entry as an answer; null when it is not an object, has an unknown state or a wrong type, or lacks its stop id.
    private static ReviewStopAnswer? AnswerOf(JsonElement entry)
    {
        try
        {
            return entry.ValueKind == JsonValueKind.Object && entry.Deserialize<ReviewStopAnswer>(Json) is { } answer
                && !string.IsNullOrEmpty(answer.StopId) ? answer : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Copies the file byte for byte to <name>.bad-<local yyyyMMddHHmmss>, with -2, -3... when that second has one already.
    private string Backup(string path)
    {
        var stamp = _time.GetLocalNow().ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        for (var n = 1; ; n++)
        {
            var backup = n == 1 ? $"{path}.bad-{stamp}" : FormattableString.Invariant($"{path}.bad-{stamp}-{n}");
            if (File.Exists(backup))
            {
                continue;
            }

            try
            {
                File.Copy(path, backup, overwrite: false);
                return backup;
            }
            catch (IOException) when (File.Exists(backup))
            {
                // Another writer took the name between the check and the copy: try the next one.
            }
        }
    }

    private static string FilePath(string worktree, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(worktree);
        return Path.Combine(worktree, ".sforge", name);
    }

    // The file's content; null when it is missing, being written, or not the expected JSON (no stop rather than a crash).
    private static T? Read<T>(string path)
        where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static ReviewStopKind? KindOf(string? kind) => kind switch
    {
        "mockup" => ReviewStopKind.Mockup,
        "spec-final" => ReviewStopKind.SpecFinal,
        "spec-mid" => ReviewStopKind.SpecMid,
        _ => null,
    };

    private sealed record StopsFile(IReadOnlyList<StopEntry?>? Stops);

    private sealed record StopEntry(string? Id, string? Kind, int? Version, string? Ref, int? Round, DateTimeOffset? RequestedAt, string? Summary);

    private sealed record AnswersFile(IReadOnlyList<ReviewStopAnswer> Answers);
}
