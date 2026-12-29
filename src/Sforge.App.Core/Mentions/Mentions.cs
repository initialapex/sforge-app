using System.Text;
using System.Text.RegularExpressions;
using Sforge.App.Core.Processes;

namespace Sforge.App.Core.Mentions;

/// <summary>A repository whose files can be marked: the folder on disk that is searched (mention-search-folders).</summary>
public sealed record MentionRepository(string Name, string Folder);

/// <summary>A file or folder of a repository; <see cref="Path"/> is relative, with <c>/</c>, and ends with one for a folder.</summary>
public sealed record MentionEntry(MentionRepository Repository, string Path, DateTimeOffset? ChangedAt = null)
{
    public bool IsFolder => Path.EndsWith('/');
}

/// <summary>Lists what can be marked in a repository.</summary>
public interface IMentionFiles
{
    /// <summary>The files as they are on disk now, without the ignored ones, and their folders; null when the repository cannot be read.</summary>
    Task<IReadOnlyList<MentionEntry>?> ListAsync(MentionRepository repository, CancellationToken cancellationToken = default);
}

/// <summary>Asks git: tracked files, and new ones that are not ignored.</summary>
public sealed class GitMentionFiles : IMentionFiles
{
    // git reads one worktree; the limit only stops a hung git.
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(30);

    public GitMentionFiles(IProcessRunner runner) => Runner = runner;

    private IProcessRunner Runner { get; }

    public async Task<IReadOnlyList<MentionEntry>?> ListAsync(MentionRepository repository, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repository);
        var result = await Runner.RunAsync(
            new ProcessRequest("git", ["ls-files", "--cached", "--others", "--exclude-standard", "-z"], repository.Folder, ReadTimeout),
            cancellationToken).ConfigureAwait(false);
        return result is { Started: true, TimedOut: false, ExitCode: 0 } ? EntriesOf(repository, result.StdOut) : null;
    }

    // git also names tracked files that were deleted, and submodules and nested repositories: none of them is a file on disk.
    private static List<MentionEntry> EntriesOf(MentionRepository repository, string output)
    {
        var entries = new List<MentionEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        // Every name ends with a NUL; what follows the last one is the runner's line break.
        foreach (var path in output.Split('\0')[..^1])
        {
            // Exists and LastWriteTimeUtc share one look at the disk.
            var file = new FileInfo(Path.Combine(repository.Folder, path));
            if (!file.Exists || !seen.Add(path))
            {
                continue;
            }

            entries.Add(new MentionEntry(repository, path, file.LastWriteTimeUtc));
            for (var slash = path.LastIndexOf('/'); slash > 0; slash = path.LastIndexOf('/', slash - 1))
            {
                var folder = path[..(slash + 1)];
                if (!seen.Add(folder))
                {
                    break;
                }

                entries.Add(new MentionEntry(repository, folder));
            }
        }

        return entries;
    }
}

/// <summary>Finds entries by what was typed after the @ (mention-design).</summary>
public static class MentionSearch
{
    public const int Limit = 50;

    private const StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;

    /// <param name="query">What follows the @; <c>name:</c> in front searches that repository only. Empty: the current repository's files that changed last.</param>
    /// <param name="current">The repository that goes first among equal matches.</param>
    public static IReadOnlyList<MentionEntry> Find(IReadOnlyList<MentionEntry> entries, string query, MentionRepository current)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(query);
        if (query.Length == 0)
        {
            return [.. entries.Where(e => !e.IsFolder && e.Repository == current).OrderByDescending(e => e.ChangedAt).Take(Limit)];
        }

        IEnumerable<MentionEntry> searched = entries;
        var colon = query.IndexOf(':');
        if (colon > 0 && entries.FirstOrDefault(e => query.AsSpan(0, colon).Equals(e.Repository.Name, IgnoreCase)) is { Repository: var only })
        {
            searched = entries.Where(e => e.Repository == only);
            query = query[(colon + 1)..];
        }

        return
        [
            .. searched
                .Select(e => (Entry: e, Rank: RankOf(e.Path, query)))
                .Where(m => m.Rank is not null)
                .OrderBy(m => m.Rank)
                .ThenBy(m => m.Entry.IsFolder)
                .ThenBy(m => m.Entry.Repository != current)
                .ThenBy(m => m.Entry.Path.Length)
                .ThenBy(m => m.Entry.Path, StringComparer.Ordinal)
                .Take(Limit)
                .Select(m => m.Entry),
        ];
    }

    // The kind of the match, the best one first; null: none.
    private static int? RankOf(ReadOnlySpan<char> path, ReadOnlySpan<char> query)
    {
        var trimmed = path.TrimEnd('/');
        var nameStart = trimmed.LastIndexOf('/') + 1;
        var name = trimmed[nameStart..];
        if (name.StartsWith(query, IgnoreCase))
        {
            return 0;
        }

        if (name.Contains(query, IgnoreCase))
        {
            return 1;
        }

        if (path.Contains(query, IgnoreCase))
        {
            return 2;
        }

        // docs/man goes on searching in docs/, where Tab went: the folder must match, and the rest is looked for in the name.
        var restStart = query.LastIndexOf('/') + 1;
        var rest = query[restStart..];
        if (!path[..nameStart].Contains(query[..restStart], IgnoreCase))
        {
            return null;
        }

        if (name.Contains(rest, IgnoreCase))
        {
            return 3;
        }

        // Not across the path: @scott would find s(cripts)/co(py)/... there.
        return HasInOrder(name, rest) ? 4 : null;
    }

    private static bool HasInOrder(ReadOnlySpan<char> name, ReadOnlySpan<char> letters)
    {
        var found = 0;
        foreach (var letter in name)
        {
            if (found < letters.Length && char.ToUpperInvariant(letter) == char.ToUpperInvariant(letters[found]))
            {
                found++;
            }
        }

        return found == letters.Length;
    }
}

/// <summary>How a marked file is written: short in the box and in the conversation, as a path claude reads in the message (mention-format).</summary>
public static partial class MentionText
{
    /// <summary><c>@src/a.cs</c>, with <paramref name="withRepository"/> <c>@sforge:src/a.cs</c>, and in quotation marks when claude needs them.</summary>
    public static string Write(MentionEntry entry, bool withRepository)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var path = withRepository ? entry.Repository.Name + ":" + entry.Path : entry.Path;
        return path.All(c => c is > ' ' and <= '~') ? "@" + path : Quoted(path);
    }

    /// <summary>
    /// Writes each picked mention as <c>@"path"</c>: relative in the folder the agent works in, else the full path. A
    /// mention that was typed by hand stays as it is.
    /// </summary>
    public static string ToMessage(string text, IReadOnlyCollection<MentionEntry> picked, string agentFolder)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(picked);
        var written = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in picked)
        {
            var isAgents = IsSameFolder(entry.Repository.Folder, agentFolder);
            var path = Quoted(isAgents ? entry.Path : Path.Combine(entry.Repository.Folder, entry.Path.Replace('/', Path.DirectorySeparatorChar)));
            written[Write(entry, withRepository: true)] = path;

            // Without a name it is the agent's own repository's.
            if (isAgents)
            {
                written[Write(entry, withRepository: false)] = path;
            }
        }

        if (written.Count == 0)
        {
            return text;
        }

        // One pass, so a path that was written is not looked at again; the longest first, so none is cut short.
        var pattern = new StringBuilder(NotInAWord).Append("(?:");
        pattern.AppendJoin('|', written.Keys.OrderByDescending(w => w.Length).Select(w => Regex.Escape(w) + (w.EndsWith('"') ? string.Empty : PathEnds)));
        return Regex.Replace(text, pattern.Append(')').ToString(), match =>
        {
            // claude only sees a mention at the start or after white space.
            var needsBlank = match.Index > 0 && !char.IsWhiteSpace(text[match.Index - 1]);
            return (needsBlank ? " " : string.Empty) + written[match.Value];
        });
    }

    /// <summary>The message with the short form of each mention of these repositories, the agent's own first.</summary>
    public static string ToShown(string message, IReadOnlyList<MentionRepository> repositories)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(repositories);
        return repositories.Count == 0 ? message : QuotedMention().Replace(message, match => ShownOf(match.Groups[1].Value, repositories) ?? match.Value);
    }

    // Not the end of an e-mail address.
    private const string NotInAWord = "(?<![A-Za-z0-9._%+-])";

    // The path does not go on: a dot counts as the end of a sentence unless a letter or digit follows.
    private const string PathEnds = @"(?![A-Za-z0-9_/\\-]|\.[A-Za-z0-9])";

    [GeneratedRegex(NotInAWord + "@\"([^\"\r\n]+)\"")]
    private static partial Regex QuotedMention();

    private static string? ShownOf(string path, IReadOnlyList<MentionRepository> repositories)
    {
        if (!Path.IsPathFullyQualified(path))
        {
            return Write(new MentionEntry(repositories[0], path), withRepository: false);
        }

        // The innermost folder: a worktree lies below its repository.
        var repository = repositories
            .Where(r => path.StartsWith(WithSeparator(r.Folder), StringComparison.OrdinalIgnoreCase))
            .MaxBy(r => WithSeparator(r.Folder).Length);
        return repository is null
            ? null
            : Write(
                new MentionEntry(repository, path[WithSeparator(repository.Folder).Length..].Replace(Path.DirectorySeparatorChar, '/')),
                withRepository: repository != repositories[0]);
    }

    private static string Quoted(string path) => "@\"" + path + "\"";

    private static bool IsSameFolder(string one, string other) =>
        string.Equals(WithSeparator(one), WithSeparator(other), StringComparison.OrdinalIgnoreCase);

    private static string WithSeparator(string folder) => Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar;
}
