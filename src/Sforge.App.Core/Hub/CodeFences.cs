using System.Text.RegularExpressions;

namespace Sforge.App.Core.Hub;

/// <summary>What a line of a markdown text is of a fenced code block.</summary>
public enum CodePart
{
    /// <summary>Outside every block.</summary>
    None,
    Open,
    Code,
    Close,
}

/// <summary>A line of a markdown text.</summary>
/// <param name="Mark">The mark that opened its code block, such as ```; null outside a block.</param>
public readonly record struct FencedLine(string Text, CodePart Part, string? Mark);

/// <summary>The one rule for which lines of a markdown text are code (one-fence-scan decision).</summary>
public static partial class CodeFences
{
    /// <summary>Each line and what it is of a code block. A block that is not closed is code to its end.</summary>
    public static IEnumerable<FencedLine> Scan(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return Lines(lines);
    }

    private static IEnumerable<FencedLine> Lines(IEnumerable<string> lines)
    {
        string? open = null;
        foreach (var line in lines)
        {
            var fence = FencePattern().Match(line);
            var mark = fence.Groups["mark"].Value;
            if (open is null)
            {
                open = fence.Success ? mark : null;
                yield return new(line, fence.Success ? CodePart.Open : CodePart.None, open);
            }
            else if (fence.Success && mark[0] == open[0] && mark.Length >= open.Length && string.IsNullOrWhiteSpace(fence.Groups["info"].Value))
            {
                yield return new(line, CodePart.Close, open);
                open = null;
            }
            else
            {
                yield return new(line, CodePart.Code, open);
            }
        }
    }

    // A code fence, also in a quote or a list; `code` between three backticks in one line is none.
    [GeneratedRegex(@"^\s*(?:(?:>|[-*+]|\d+[.)])\s+)*(?:(?<mark>`{3,})(?<info>[^`]*)|(?<mark>~{3,})(?<info>.*))$", RegexOptions.ExplicitCapture)]
    private static partial Regex FencePattern();
}
