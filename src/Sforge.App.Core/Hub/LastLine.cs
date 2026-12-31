using System.Text.RegularExpressions;
using Markdig;

namespace Sforge.App.Core.Hub;

/// <summary>The last finished sentence that a workspace's agent wrote, and when (last-line-text decision).</summary>
public sealed partial record LastLine(string Text, DateTimeOffset At)
{
    private const string WideMarks = "。！？";
    private const string Marks = ".!?";
    private const string Closers = "」』）)】”\"'*_`";

    // Without HTML, "List<int>" keeps its type name instead of losing it as a tag. Bold also ends between punctuation and a
    // Chinese character, as the cards show it.
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().DisableHtml().UseCjkFriendlyEmphasis().Build();

    /// <summary>
    /// The last finished line of the lead's text that is neither blank nor code, without its markdown marks; a line still
    /// being written counts up to its last sentence mark. Null when there is none.
    /// </summary>
    public static LastLine? Of(Transcript transcript)
    {
        ArgumentNullException.ThrowIfNull(transcript);
        for (var at = transcript.Entries.Count - 1; at >= 0; at--)
        {
            if (transcript.Entries[at] is AgentMessage message && LastOf(message) is { } line)
            {
                return new LastLine(line, message.At);
            }
        }

        return null;
    }

    /// <summary>
    /// What a whole text begins with, without its markdown marks: its first line that is no heading, no code and no mark
    /// alone; its first heading when it has nothing else. Null when there is none.
    /// </summary>
    public static string? FirstOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<(bool IsHeading, string Text)> lines = [.. Prose(text, isComplete: true).Select(l => (HeadingPattern().IsMatch(l), PlainText(l))).Where(l => HasWords(l.Item2))];
        return lines.Find(l => !l.IsHeading).Text ?? lines.FirstOrDefault().Text;
    }

    /// <summary>Markdown as it reads, without its marks.</summary>
    public static string PlainText(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        return Markdown.ToPlainText(markdown.Trim(), Pipeline).Trim();
    }

    private static string? LastOf(AgentMessage message) =>
        Prose(message.Text, message.IsComplete).AsEnumerable().Reverse().Select(PlainText).FirstOrDefault(HasWords);

    // A line without a letter or a digit is only a mark, such as a rule or the edge of a table.
    private static bool HasWords(string line) => line.Any(char.IsLetterOrDigit);

    // The finished lines outside code blocks. A block that is not closed yet is code to its end.
    private static List<string> Prose(string text, bool isComplete)
    {
        var lines = text.Split('\n');
        List<string> prose = [];
        string? open = null;
        for (var i = 0; i < lines.Length; i++)
        {
            var fence = FencePattern().Match(lines[i]);
            var mark = fence.Groups["mark"].Value;
            if (open is not null)
            {
                if (fence.Success && mark[0] == open[0] && mark.Length >= open.Length && string.IsNullOrWhiteSpace(fence.Groups["info"].Value))
                {
                    open = null;
                }
            }
            else if (fence.Success)
            {
                open = mark;
            }
            else
            {
                prose.Add(isComplete || i < lines.Length - 1 ? lines[i] : UpToLastMark(lines[i]));
            }
        }

        return prose;
    }

    // The dot inside "v1.2" or "a.cs" ends no sentence.
    private static string UpToLastMark(string line)
    {
        for (var i = line.Length - 1; i >= 0; i--)
        {
            if (WideMarks.Contains(line[i]) || (Marks.Contains(line[i]) && IsEnd(line, i + 1)))
            {
                var end = i + 1;
                while (end < line.Length && Closers.Contains(line[end]))
                {
                    end++;
                }

                return line[..end];
            }
        }

        return string.Empty;
    }

    private static bool IsEnd(string line, int next)
    {
        while (next < line.Length && Closers.Contains(line[next]))
        {
            next++;
        }

        return next == line.Length || char.IsWhiteSpace(line[next]);
    }

    // A line that begins with #, or that is bold as a whole without the end of a sentence.
    [GeneratedRegex(@"^\s*(#{1,6}\s|\*\*[^*]*[^*。！？.!?]\*\*\s*$)", RegexOptions.ExplicitCapture)]
    private static partial Regex HeadingPattern();

    // A code fence, also in a quote or a list; `code` between three backticks in one line is none.
    [GeneratedRegex(@"^\s*(?:(?:>|[-*+]|\d+[.)])\s+)*(?:(?<mark>`{3,})(?<info>[^`]*)|(?<mark>~{3,})(?<info>.*))$", RegexOptions.ExplicitCapture)]
    private static partial Regex FencePattern();
}
