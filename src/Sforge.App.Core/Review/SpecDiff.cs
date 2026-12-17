namespace Sforge.App.Core.Review;

/// <summary>How a line differs from the spec at the last submit (diff-view decision).</summary>
public enum ChangeKind
{
    Unchanged,
    Added,
    Changed,
    Removed,
}

/// <summary>How a piece of a word diff differs.</summary>
public enum DiffOp
{
    Same,
    Inserted,
    Deleted,
}

/// <summary>A piece of a word diff: a word with its trailing spaces, or one CJK character.</summary>
public sealed record DiffToken(string Text, DiffOp Op);

/// <summary>
/// One line of the compared spec. <see cref="Old"/> is null for an added line, <see cref="New"/> for a removed one.
/// <see cref="TextDiff"/> and <see cref="DetailDiff"/> are set for a changed line (empty otherwise).
/// </summary>
public sealed record LineChange(
    string Anchor,
    ChangeKind Kind,
    SpecLine? Old,
    SpecLine? New,
    IReadOnlyList<DiffToken> TextDiff,
    IReadOnlyList<DiffToken> DetailDiff);

/// <summary>Compares the spec lines at the last submit with the lines now, by anchor.</summary>
public static class SpecDiff
{
    /// <summary>
    /// The lines now in their order, each marked; a removed line follows the line that came before it in the old spec.
    /// </summary>
    public static IReadOnlyList<LineChange> Compare(IReadOnlyList<SpecLine> before, IReadOnlyList<SpecLine> after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var old = new Dictionary<string, SpecLine>(StringComparer.Ordinal);
        foreach (var line in before)
        {
            old.TryAdd(line.Anchor, line);
        }

        var result = new List<LineChange>(after.Count + before.Count);
        var now = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in after)
        {
            now.Add(line.Anchor);
            result.Add(Mark(old.GetValueOrDefault(line.Anchor), line));
        }

        // Each removed line goes right after the line that came before it in the old spec (kept or removed itself).
        string? previous = null;
        foreach (var line in before)
        {
            if (!now.Contains(line.Anchor))
            {
                var at = previous is null ? 0 : result.FindIndex(c => c.Anchor == previous) + 1;
                result.Insert(at, new LineChange(line.Anchor, ChangeKind.Removed, line, null, [], []));
            }

            previous = line.Anchor;
        }

        return result;
    }

    private static LineChange Mark(SpecLine? old, SpecLine now)
    {
        if (old is null)
        {
            return new LineChange(now.Anchor, ChangeKind.Added, null, now, [], []);
        }

        var sameText = old.Text == now.Text;
        var sameDetail = old.Detail == now.Detail;
        return sameText && sameDetail
            ? new LineChange(now.Anchor, ChangeKind.Unchanged, old, now, [], [])
            : new LineChange(now.Anchor, ChangeKind.Changed, old, now, Words(old.Text, now.Text), Words(old.Detail ?? string.Empty, now.Detail ?? string.Empty));
    }

    /// <summary>A word diff of two texts: Same + Inserted give <paramref name="after"/>, Same + Deleted give <paramref name="before"/>.</summary>
    public static IReadOnlyList<DiffToken> Words(string before, string after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var a = Tokenize(before);
        var b = Tokenize(after);

        // lcs[i, j]: the longest common subsequence of a[i..] and b[j..], compared by word without its spaces.
        var lcs = new int[a.Count + 1, b.Count + 1];
        for (var i = a.Count - 1; i >= 0; i--)
        {
            for (var j = b.Count - 1; j >= 0; j--)
            {
                lcs[i, j] = a[i].Word == b[j].Word ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        var tokens = new List<DiffToken>();
        int x = 0, y = 0;
        while (x < a.Count && y < b.Count)
        {
            if (a[x].Word == b[y].Word)
            {
                Same(tokens, a[x], b[y]);
                x++;
                y++;
            }
            else if (lcs[x + 1, y] >= lcs[x, y + 1])
            {
                Add(tokens, a[x++].Text, DiffOp.Deleted);
            }
            else
            {
                Add(tokens, b[y++].Text, DiffOp.Inserted);
            }
        }

        while (x < a.Count)
        {
            Add(tokens, a[x++].Text, DiffOp.Deleted);
        }

        while (y < b.Count)
        {
            Add(tokens, b[y++].Text, DiffOp.Inserted);
        }

        return tokens;
    }

    // A matched word whose trailing spaces differ: the word is the same, the spaces are deleted and inserted.
    private static void Same(List<DiffToken> tokens, Token old, Token now)
    {
        if (old.Text == now.Text)
        {
            Add(tokens, now.Text, DiffOp.Same);
            return;
        }

        Add(tokens, now.Word, DiffOp.Same);
        Add(tokens, old.Text[old.Word.Length..], DiffOp.Deleted);
        Add(tokens, now.Text[now.Word.Length..], DiffOp.Inserted);
    }

    // Appends a piece, joining it to the last one of the same kind so the runs stay few.
    private static void Add(List<DiffToken> tokens, string text, DiffOp op)
    {
        if (text.Length == 0)
        {
            return;
        }

        if (tokens.Count > 0 && tokens[^1].Op == op)
        {
            tokens[^1] = tokens[^1] with { Text = tokens[^1].Text + text };
            return;
        }

        tokens.Add(new DiffToken(text, op));
    }

    private readonly record struct Token(string Word, string Text);

    // Words with their trailing spaces; each CJK character is a word of its own. Leading spaces form a token.
    private static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        var i = 0;
        while (i < text.Length)
        {
            var start = i;
            if (IsCjk(text[i]))
            {
                i++;
            }
            else
            {
                while (i < text.Length && !char.IsWhiteSpace(text[i]) && !IsCjk(text[i]))
                {
                    i++;
                }
            }

            var wordEnd = i;
            while (i < text.Length && char.IsWhiteSpace(text[i]))
            {
                i++;
            }

            tokens.Add(new Token(text[start..wordEnd], text[start..i]));
        }

        return tokens;
    }

    private static bool IsCjk(char c) =>
        c is (>= '⺀' and <= '鿿') or (>= '가' and <= '힯') or (>= '豈' and <= '﫿') or (>= '＀' and <= '￯');
}
