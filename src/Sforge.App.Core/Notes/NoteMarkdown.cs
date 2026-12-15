using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Sforge.App.Core.Notes;

/// <summary>
/// The Markdown file of one project: <c># &lt;project&gt;</c>, then the non-empty categories in the fixed order as
/// <c>## &lt;heading&gt;</c>, each note one task item (<c>- [ ]</c>, <c>- [x]</c> when done) with its id, times and pending
/// mark in a hidden comment, and the original text as an indented quote when the agent tidied it.
/// </summary>
/// <remarks>
/// An item: <c>- [ ] &lt;text&gt; &lt;!-- note:&lt;id&gt; created:&lt;time&gt;[ done:&lt;time&gt;][ pending] --&gt;</c>, newest first.
/// With a tidied text, the original follows as <c>  &gt; line</c> lines; without one, the original's extra lines follow
/// indented two spaces (a line that starts with <c>&gt;</c> or <c>\</c> gets a <c>\</c> in front so it reads back as text).
/// </remarks>
public static partial class NoteMarkdown
{
    private const string Indent = "  ";
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:sszzz";

    private static readonly string[] ReservedNames =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    ];

    /// <summary>The file's text for <paramref name="project"/>.</summary>
    public static string Write(NoteProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var text = new StringBuilder();
        text.Append("# ").Append(OneLine(project.Name)).Append('\n');
        foreach (var category in NoteCategories.All)
        {
            var notes = project.Notes.Where(n => n.Category == category).OrderByDescending(n => n.Created).ToList();
            if (notes.Count == 0)
            {
                continue;
            }

            text.Append('\n').Append("## ").Append(NoteCategories.Heading(category)).Append("\n\n");
            foreach (var note in notes)
            {
                WriteItem(text, note);
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Reads a file written by <see cref="Write"/>; lines it does not know are skipped. The project's name is the
    /// <c>#</c> heading, or <paramref name="fallbackName"/> (the file name) without one.
    /// </summary>
    public static NoteProject Read(string markdown, string fallbackName)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        string? name = null;

        // Items under an unknown heading (or none) are kept as Unsorted, so a rewrite of the file does not lose them.
        var category = NoteCategory.Unsorted;
        var notes = new List<Note>();
        ItemReader? item = null;
        foreach (var line in Lines(markdown))
        {
            if (item is not null && line.StartsWith(Indent, StringComparison.Ordinal))
            {
                item.Add(line[Indent.Length..]);
                continue;
            }

            if (item is not null)
            {
                notes.Add(item.ToNote());
                item = null;
            }

            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                category = NoteCategories.FromHeading(line[3..]) ?? NoteCategory.Unsorted;
            }
            else if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                name ??= line[2..].Trim();
            }
            else
            {
                item = ItemReader.TryStart(line, category);
            }
        }

        if (item is not null)
        {
            notes.Add(item.ToNote());
        }

        return new NoteProject(string.IsNullOrEmpty(name) ? fallbackName : name, notes);
    }

    /// <summary>The file name of a project (<c>&lt;name&gt;.md</c>), with the characters Windows forbids replaced.</summary>
    public static string FileNameOf(string projectName)
    {
        ArgumentNullException.ThrowIfNull(projectName);
        var invalid = Path.GetInvalidFileNameChars();
        var name = new string([.. projectName.Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c)]).TrimEnd('.', ' ');
        if (name.Length == 0)
        {
            name = "_";
        }

        // Windows reserves these names also with an extension ("CON.md"), so the stem before the first dot counts.
        var dot = name.IndexOf('.', StringComparison.Ordinal);
        var stem = dot < 0 ? name : name[..dot];
        if (ReservedNames.Contains(stem, StringComparer.OrdinalIgnoreCase))
        {
            name = stem + "_" + name[stem.Length..];
        }

        return name + ".md";
    }

    /// <summary>
    /// The characters of <paramref name="projectName"/> that a project name cannot hold (those Windows forbids in a file
    /// name), joined by spaces; null when the name is fine.
    /// </summary>
    public static string? InvalidCharactersIn(string projectName)
    {
        ArgumentNullException.ThrowIfNull(projectName);
        var invalid = Path.GetInvalidFileNameChars();
        var found = projectName.Where(c => Array.IndexOf(invalid, c) >= 0).Distinct().ToList();
        return found.Count == 0 ? null : string.Join(' ', found);
    }

    private static void WriteItem(StringBuilder text, Note note)
    {
        var original = Lines(note.Original).ToList();
        var shown = note.Text is null ? original[0] : OneLine(note.Text);
        text.Append(note.IsDone ? "- [x] " : "- [ ] ").Append(shown)
            .Append(" <!-- note:").Append(note.Id)
            .Append(" created:").Append(note.Created.ToString(TimeFormat, CultureInfo.InvariantCulture));
        if (note.Done is { } done)
        {
            text.Append(" done:").Append(done.ToString(TimeFormat, CultureInfo.InvariantCulture));
        }

        if (note.Pending)
        {
            text.Append(" pending");
        }

        text.Append(" -->\n");
        if (note.Text is not null)
        {
            foreach (var line in original)
            {
                text.Append(Indent).Append(line.Length == 0 ? ">" : "> " + line).Append('\n');
            }
        }
        else
        {
            foreach (var line in original.Skip(1))
            {
                var escaped = line.StartsWith('>') || line.StartsWith('\\') ? "\\" + line : line;
                text.Append(Indent).Append(escaped).Append('\n');
            }
        }
    }

    private static string[] Lines(string text) => text.ReplaceLineEndings("\n").Split('\n');

    private static string OneLine(string text) => text.ReplaceLineEndings(" ").Trim();

    private static DateTimeOffset? TimeOf(Group group) =>
        group.Success && DateTimeOffset.TryParseExact(group.Value, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : null;

    [GeneratedRegex(@"^- \[(?<done>[ xX])\] (?<text>.*?) ?<!-- note:(?<id>\S+) created:(?<created>\S+)(?: done:(?<doneAt>\S+))?(?<pending> pending)? -->\s*$")]
    private static partial Regex ItemPattern();

    // One item being read: its first line, then the indented lines below it.
    private sealed class ItemReader(string id, DateTimeOffset created, DateTimeOffset? done, bool pending, NoteCategory category, string text)
    {
        private readonly List<string> _quote = [];
        private readonly List<string> _more = [];

        public static ItemReader? TryStart(string line, NoteCategory category)
        {
            var match = ItemPattern().Match(line);
            if (!match.Success || TimeOf(match.Groups["created"]) is not { } created)
            {
                return null;
            }

            // The check box wins over the comment, so a box checked or cleared by hand in an editor counts;
            // a box checked by hand has no done time, so it takes the creation time.
            DateTimeOffset? done = match.Groups["done"].Value == " " ? null : TimeOf(match.Groups["doneAt"]) ?? created;

            return new ItemReader(match.Groups["id"].Value, created, done, match.Groups["pending"].Success, category, match.Groups["text"].Value);
        }

        public void Add(string line)
        {
            if (line.StartsWith('>'))
            {
                _quote.Add(line.StartsWith("> ", StringComparison.Ordinal) ? line[2..] : line[1..]);
            }
            else
            {
                _more.Add(line.StartsWith('\\') ? line[1..] : line);
            }
        }

        public Note ToNote() => _quote.Count > 0
            ? new Note(id, created, string.Join('\n', _quote), text, category, pending, done)
            : new Note(id, created, string.Join('\n', [text, .. _more]), null, category, pending, done);
    }
}
