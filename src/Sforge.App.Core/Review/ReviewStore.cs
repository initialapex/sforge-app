using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sforge.App.Core.Review;

/// <summary>The review of a worktree on disk, under its <c>.sforge</c> folder.</summary>
public sealed class ReviewStore : IReviewStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public ReviewFile Load(string worktree)
    {
        var path = FilePath(worktree, ReviewPaths.ReviewFileName);
        if (!File.Exists(path))
        {
            return ReviewFile.Empty;
        }

        try
        {
            var review = JsonSerializer.Deserialize<ReviewFile>(File.ReadAllText(path), Json);
            return review is null
                ? ReviewFile.Empty
                : review with { Comments = review.Comments ?? [], Rounds = review.Rounds ?? [] };
        }
        catch (JsonException)
        {
            // A broken file reads as no review rather than stopping the page; the next save writes a good one.
            return ReviewFile.Empty;
        }
    }

    public void Save(string worktree, ReviewFile review)
    {
        ArgumentNullException.ThrowIfNull(review);
        var path = FilePath(worktree, ReviewPaths.ReviewFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Write beside the file, then replace it, so a crash never leaves half a review.
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(review, Json), new UTF8Encoding(false));
        File.Move(temp, path, overwrite: true);
    }

    public IReadOnlyDictionary<string, IReadOnlyList<string>> ReadReplies(string worktree)
    {
        var path = FilePath(worktree, ReviewPaths.RepliesFileName);
        try
        {
            return File.Exists(path)
                ? ReviewReplies.Parse(File.ReadAllText(path))
                : new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        }
        catch (IOException)
        {
            // The agent may be writing the file now; the watcher reads it again when the write ends.
            return new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        }
    }

    private static string FilePath(string worktree, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(worktree);
        return Path.Combine(worktree, ".sforge", name);
    }
}

/// <summary>Reads the agent's <c>review-replies.md</c> (reply-channel decision).</summary>
public static class ReviewReplies
{
    /// <summary>
    /// The text under each <c>## c&lt;n&gt;</c> heading, trimmed, by comment id; text before the first heading is
    /// ignored; a heading written more than once keeps every text, in order.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Parse(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var replies = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        string? id = null;
        var text = new StringBuilder();

        void Flush()
        {
            if (id is null)
            {
                return;
            }

            if (!replies.TryGetValue(id, out var list))
            {
                list = [];
                replies[id] = list;
            }

            list.Add(text.ToString().Trim());
        }

        foreach (var line in markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var heading = HeadingId(line);
            if (heading is not null)
            {
                Flush();
                id = heading;
                text.Clear();
            }
            else if (id is not null)
            {
                text.Append(line).Append('\n');
            }
        }

        Flush();
        return replies.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value, StringComparer.Ordinal);
    }

    // "## c12" (spaces around allowed) gives "c12"; any other line gives null.
    private static string? HeadingId(string line)
    {
        if (!line.StartsWith("## ", StringComparison.Ordinal))
        {
            return null;
        }

        var id = line[3..].Trim();
        return id.Length > 1 && id[0] == 'c' && id[1..].All(char.IsAsciiDigit) ? id : null;
    }
}
