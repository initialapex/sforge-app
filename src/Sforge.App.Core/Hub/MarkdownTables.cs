using System.Text.RegularExpressions;

namespace Sforge.App.Core.Hub;

/// <summary>Finds the pipe tables in a markdown text, where agents also write one right below its introduction.</summary>
public static partial class MarkdownTables
{
    private enum Part
    {
        None,
        Header,
        Rule,
        Row,
    }

    /// <summary>The text with a blank line above and below each table: Markdig takes a table only between them.</summary>
    public static string Apart(string markdown)
    {
        List<string> apart = [];
        var previous = Part.None;
        foreach (var (line, part) in Parts(markdown))
        {
            if ((part == Part.Header || (part == Part.None && previous != Part.None)) && apart.Count > 0 && !string.IsNullOrWhiteSpace(line)
                && !string.IsNullOrWhiteSpace(apart[^1]))
            {
                apart.Add(string.Empty);
            }

            apart.Add(line);
            previous = part;
        }

        return string.Join('\n', apart);
    }

    /// <summary>The text with each table row as a line of its cells, "a · b", and without the rule below the header.</summary>
    public static string Flatten(string markdown) => string.Join(
        '\n', Parts(markdown).Where(l => l.Part != Part.Rule).Select(l => l.Part == Part.None ? l.Line : Row(l.Line.Trim())));

    // Each line and what it is of a table; no table is in a code block.
    private static List<(string Line, Part Part)> Parts(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        List<(string Line, Part Part)> parts = [];
        var isCode = false;
        foreach (var line in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            var (above, before) = parts.Count > 0 ? parts[^1] : (string.Empty, Part.None);
            var part = Part.None;
            if (CodeFence().IsMatch(line))
            {
                isCode = !isCode;
            }
            else if (!isCode && HasPipe(line))
            {
                if (before is Part.None or Part.Row && HasPipe(above) && TableRule().IsMatch(line))
                {
                    parts[^1] = (above, Part.Header);
                    part = Part.Rule;
                }
                else if (before != Part.None)
                {
                    part = Part.Row;
                }
            }

            parts.Add((line, part));
        }

        return parts;
    }

    private static bool HasPipe(string line) => line.Contains('|', StringComparison.Ordinal);

    private static string Row(string line)
    {
        // No line holds a line break, so it can stand for the pipes between the cells.
        var cells = PipeOrLiteral().Replace(line, m => m.Value == "|" ? "\n" : m.Value.Replace("\\|", "|", StringComparison.Ordinal))
            .Split('\n').Select(c => c.Trim()).ToList();
        if (cells.Count > 1 && cells[^1].Length == 0)
        {
            cells.RemoveAt(cells.Count - 1);
        }

        if (cells.Count > 1 && cells[0].Length == 0)
        {
            cells.RemoveAt(0);
        }

        // A cell such as "#", "-" or "1." starts no heading or list.
        return BlockMark().Replace(string.Join(" · ", cells), m => m.Groups["number"].Value + "\\" + m.Groups["mark"].Value);
    }

    [GeneratedRegex(@"^\s*(```|~~~)")]
    private static partial Regex CodeFence();

    // Such as |---|:-:|.
    [GeneratedRegex(@"^ {0,3}\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$")]
    private static partial Regex TableRule();

    // A pipe between two cells, or what holds one that is text: an escape, or inline code.
    [GeneratedRegex(@"\\.|(?<!`)(`+)(?!`).+?(?<!`)\1(?!`)|\|")]
    private static partial Regex PipeOrLiteral();

    [GeneratedRegex(@"^(?:(?<mark>[#>+=~-]|\*(?=\s|$))|(?<number>\d+)(?<mark>[.)])(?=\s|$))")]
    private static partial Regex BlockMark();
}
