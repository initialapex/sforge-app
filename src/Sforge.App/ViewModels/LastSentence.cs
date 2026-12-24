namespace Sforge.App.ViewModels;

/// <summary>
/// The last sentence of a line, found by its position only (paused-no-guess decision). A mark that may be no end of a
/// sentence, as in "v1.2.0", "a.cs" or "e.g. x", is none: then the line stays longer.
/// </summary>
internal static class LastSentence
{
    private const string Openers = "([{（［｛「『《〈【“";
    private const string Closers = ")]}）］｝」』》〉】”";
    private const string WideEnds = "。！？";
    private const string Ends = ".!?";

    // The dot after these belongs to the word.
    private static readonly HashSet<string> Abbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        "mr", "mrs", "ms", "dr", "prof", "sr", "jr", "st", "vs", "etc", "cf", "al", "no", "nr", "fig", "sec", "ch", "vol", "pp", "ver", "approx", "inc", "ltd", "co", "corp",
    };

    /// <summary>"… " and the last sentence of <paramref name="line"/>, or all of it when it holds only one.</summary>
    public static string Of(string line)
    {
        var start = 0;
        var depth = 0;
        var isQuoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"')
            {
                isQuoted = !isQuoted;
            }
            else if (Openers.Contains(c))
            {
                depth++;
            }
            else if (Closers.Contains(c))
            {
                depth = Math.Max(0, depth - 1);
            }
            else if (depth == 0 && !isQuoted && IsEnd(c))
            {
                var first = i;
                while (i + 1 < line.Length && IsEnd(line[i + 1]))
                {
                    i++;
                }

                if (NextSentence(line, first, i) is { } next)
                {
                    start = next;
                }
            }
        }

        return start == 0 ? line : "… " + line[start..];
    }

    private static bool IsEnd(char c) => WideEnds.Contains(c) || Ends.Contains(c);

    // Where the sentence after the marks first..last starts; null when the marks may end none, or nothing is said after them.
    private static int? NextSentence(string line, int first, int last)
    {
        var next = last + 1;
        while (next < line.Length && char.IsWhiteSpace(line[next]))
        {
            next++;
        }

        if (!line.Skip(next).Any(char.IsLetterOrDigit))
        {
            return null;
        }

        if (WideEnds.Contains(line[last]))
        {
            return next;
        }

        var said = line[next..].TrimStart([.. Openers, '"', '\'']);
        var isNewStart = next > last + 1 && said.Length > 0
            && (char.IsUpper(said[0]) || char.GetUnicodeCategory(said[0]) == System.Globalization.UnicodeCategory.OtherLetter || (line[last] != '.' && char.IsDigit(said[0])));
        return isNewStart && (line[last] != '.' || !IsPartOfWord(line[..first])) ? next : null;
    }

    // The dot of an abbreviation, of an initial, and of a number in a list.
    private static bool IsPartOfWord(string before)
    {
        var word = before[(before.LastIndexOfAny([' ', '\t', '\u3000']) + 1)..].TrimStart([.. Openers, '"', '\'']);
        return Abbreviations.Contains(word) || word.All(char.IsDigit) || word.Split('.').All(part => part.Length == 1 && char.IsAsciiLetter(part[0]));
    }
}
