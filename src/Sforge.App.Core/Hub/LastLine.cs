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
        List<(bool IsHeading, string Text)> lines = [.. Prose(text).Select(l => (HeadingPattern().IsMatch(l), PlainText(l))).Where(l => HasWords(l.Item2))];
        return lines.Find(l => !l.IsHeading).Text ?? lines.FirstOrDefault().Text;
    }

    /// <summary>Markdown as it reads, without its marks.</summary>
    public static string PlainText(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        return Markdown.ToPlainText(markdown.Trim(), Pipeline).Trim();
    }

    private static string? LastOf(AgentMessage message) =>
        Prose(message.IsComplete ? message.Text : Finished(message.Text)).Reverse().Select(PlainText).FirstOrDefault(HasWords);

    // A line without a letter or a digit is only a mark, such as a rule or the edge of a table.
    private static bool HasWords(string line) => line.Any(char.IsLetterOrDigit);

    // The lines outside code blocks, a table row as its cells: one line alone does not show that it is a row.
    private static IEnumerable<string> Prose(string text) =>
        CodeFences.Scan(MarkdownTables.Flatten(text).Split('\n')).Where(l => l.Part == CodePart.None).Select(l => l.Text);

    // A text that is still being written, its last line up to the last sentence mark.
    private static string Finished(string text)
    {
        var last = text.LastIndexOf('\n') + 1;
        return text[..last] + UpToLastMark(text[last..]);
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
}
