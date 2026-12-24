using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Sforge.App.Core.Cli;

namespace Sforge.App.Core.Permissions;

/// <summary>
/// One option of a decision as a card shows it. <see cref="Label"/> is the shown name, <see cref="Original"/> the text that
/// goes back to the agent (original-text-back). An explanation in the settled format is in <see cref="Pros"/> and
/// <see cref="Cons"/>; any other one is in <see cref="Description"/> as it was written.
/// </summary>
public sealed record DecisionOption(string Label, string Original)
{
    public IReadOnlyList<string> Pros { get; init; } = [];

    public IReadOnlyList<string> Cons { get; init; } = [];

    /// <summary>The explanation as written, when it is not in the format; null otherwise.</summary>
    public string? Description { get; init; }

    /// <summary>The preview of an AskUserQuestion option, with its line breaks; null without one.</summary>
    public string? Preview { get; init; }
}

/// <summary>
/// What a decision card shows, the same for an AskUserQuestion question and an Open entry (shared-layout). What the agent
/// did not write is null or empty, and what cannot be read is there as it was written (tolerant-format).
/// </summary>
public sealed record DecisionContent(string Question, IReadOnlyList<DecisionOption> Options)
{
    /// <summary>Why the question is asked; null when the agent did not say.</summary>
    public string? Cause { get; init; }

    /// <summary>The place of the one recommended option; null when none is, or it is not clear which (recommend-visible).</summary>
    public int? Recommended { get; init; }

    /// <summary>The reason of the recommendation.</summary>
    public string? Why { get; init; }

    /// <summary>The recommendation as written, when it cannot be marked on one option; null otherwise.</summary>
    public string? RecommendText { get; init; }

    /// <summary>What a wrong choice costs (if-wrong-line); an Open entry only.</summary>
    public string? IfWrong { get; init; }

    /// <summary>The evidence of an Open entry.</summary>
    public string? Evidence { get; init; }

    /// <summary>The tradeoffs of an Open entry as written, when they do not match its options; null otherwise.</summary>
    public string? RawTradeoffs { get; init; }

    /// <summary>The fields of an Open entry without question and options, as written; null otherwise.</summary>
    public string? Raw { get; init; }

    /// <summary>True when a part uses the marks of the format but cannot be read: the card says so.</summary>
    public bool IsUnread { get; init; }
}

/// <summary>Reads the decision format of sforge (skills/forge/reference/decision-format.md; settled-format decision).</summary>
/// <remarks>An explanation is read whole or not at all: what is left out of a card would never be missed.</remarks>
public static partial class DecisionFormat
{
    /// <summary>One language's lead words, in their order, with the marks that end a part and divide its items.</summary>
    private sealed record Marks(string Pros, string Cons, string Recommend, char End, char Item, bool EndNeedsSpace);

    private static readonly Marks Chinese = new("優點：", "缺點：", "建議：", '。', '；', EndNeedsSpace: false);

    // "3.5" and "App.xaml" have the mark inside a word: only one before a space or at the end ends a part.
    private static readonly Marks English = new("Pros:", "Cons:", "Recommended:", '.', ';', EndNeedsSpace: true);

    /// <summary>What one explanation says; <see cref="Reason"/> is set on the recommended option only.</summary>
    private sealed record Parts(IReadOnlyList<string> Pros, IReadOnlyList<string> Cons, string? Reason);

    /// <summary>One question of an AskUserQuestion call: its last line is the question, the lines before are the cause.</summary>
    public static DecisionContent Of(AskQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);
        var lines = Lines(question.Question);
        var options = new List<DecisionOption>();
        var recommended = new List<(int Place, string? Reason, string Text)>();
        var isUnread = false;
        foreach (var (option, place) in question.Options.Select((o, i) => (o, i)))
        {
            // Older agents end the label of the recommended option with it (ask-recommendation).
            var label = RecommendedLabel().Replace(option.Label, string.Empty) is { Length: > 0 } bare ? bare : option.Label;
            var parts = Read(option.Description);
            isUnread |= parts is null && UsesMarks(option.Description);
            options.Add(new DecisionOption(label, option.Label)
            {
                Pros = parts?.Pros ?? [],
                Cons = parts?.Cons ?? [],
                Description = parts is null ? option.Description : null,
                Preview = option.Preview,
            });
            if (parts?.Reason is not null || label != option.Label)
            {
                recommended.Add((place, parts?.Reason, parts?.Reason is { } reason ? $"{label}: {reason}" : option.Label));
            }
        }

        return new DecisionContent(lines.Count > 0 ? lines[^1] : question.Question, options)
        {
            Cause = lines.Count > 1 ? string.Join("\n", lines.Take(lines.Count - 1)) : null,
            Recommended = recommended.Count == 1 ? recommended[0].Place : null,
            Why = recommended.Count == 1 ? recommended[0].Reason : null,
            RecommendText = recommended.Count > 1 ? string.Join("\n", recommended.Select(r => r.Text)) : null,
            IsUnread = isUnread,
        };
    }

    /// <summary>An Open entry of the req file.</summary>
    public static DecisionContent Of(OpenView entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var names = OptionsOf(entry);
        var question = entry.Question?.Trim() ?? string.Empty;
        if (question.Length == 0 && names.Count == 0)
        {
            return new DecisionContent(string.Empty, []) { Raw = Present(string.Join("\n", (entry.Fields ?? NoFields).Select(f => $"{f.Key}: {f.Value}"))) };
        }

        var tradeoffs = Field(entry, "tradeoffs");
        var explained = tradeoffs is null ? null : TradeoffsOf(tradeoffs, names.Count);
        var options = names.Select((name, place) =>
        {
            var parts = explained is null ? null : Read(explained[place]);

            // The format has no recommendation here, so one that stands here is not left out unseen.
            parts = parts?.Reason is null ? parts : null;
            return new DecisionOption(name, name)
            {
                Pros = parts?.Pros ?? [],
                Cons = parts?.Cons ?? [],
                Description = parts is null ? explained?[place] : null,
            };
        }).ToList();
        var recommend = Present(entry.Recommend);
        var recommended = recommend is null ? null : Match(names, recommend);
        return new DecisionContent(question, options)
        {
            Cause = Field(entry, "cause"),
            Recommended = recommended,
            Why = Present(entry.Why),
            RecommendText = recommended is null ? recommend : null,
            IfWrong = Field(entry, "if-wrong"),
            Evidence = Present(entry.Evidence),
            RawTradeoffs = explained is null ? tradeoffs : null,
            IsUnread = (tradeoffs is not null && explained is null) || options.Any(o => UsesMarks(o.Description)),
        };
    }

    /// <summary>The option names of an Open entry, in order (open-card-rule): split at "|", without empty ones.</summary>
    public static IReadOnlyList<string> OptionsOf(OpenView entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return [.. entry.Options.SelectMany(o => o.Split('|')).Select(o => o.Trim()).Where(o => o.Length > 0)];
    }

    private static readonly IReadOnlyDictionary<string, string> NoFields = new Dictionary<string, string>();

    private static string? Field(OpenView entry, string name) => Present((entry.Fields ?? NoFields).GetValueOrDefault(name));

    private static string? Present(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static List<string> Lines(string text) =>
        [.. text.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0)];

    // The explanation of each option, in their order; null unless each has exactly one numbered line.
    private static string[]? TradeoffsOf(string text, int options)
    {
        var lines = Lines(text);
        var explained = new string?[options];
        if (lines.Count != options)
        {
            return null;
        }

        foreach (var line in lines)
        {
            if (NumberedLine().Match(line) is not { Success: true } match
                || !int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                || number < 1 || number > options || explained[number - 1] is not null)
            {
                return null;
            }

            explained[number - 1] = match.Groups["text"].Value;
        }

        return explained!;
    }

    // The one option that the recommendation means: by its name, and only when no name is equal by its number (recommend-visible).
    private static int? Match(IReadOnlyList<string> names, string recommend)
    {
        // The name as it is written comes first: "C#" and "C" differ only in what the looser comparison leaves out.
        foreach (var same in new Func<string, bool>[] { n => n == recommend, n => Normal(n) is { Length: > 0 } name && name == Normal(recommend) })
        {
            var equal = Enumerable.Range(0, names.Count).Where(i => same(names[i])).ToList();
            if (equal.Count > 0)
            {
                return equal.Count == 1 ? equal[0] : null;
            }
        }

        return int.TryParse(recommend.Normalize(NormalizationForm.FormKC), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number >= 1 && number <= names.Count
                ? number - 1
                : null;
    }

    // Without spaces and punctuation, and full-width letters as the plain ones.
    private static string Normal(string text) =>
        string.Concat(text.Normalize(NormalizationForm.FormKC).Where(c => !char.IsWhiteSpace(c) && !char.IsPunctuation(c)));

    // Null for a text that is not in the format from its first to its last character.
    private static Parts? Read(string? text)
    {
        var rest = text?.Trim() ?? string.Empty;
        var marks = new[] { Chinese, English }.FirstOrDefault(m => LeadOf(rest, m) is not null);
        if (marks is null)
        {
            return null;
        }

        IReadOnlyList<string> pros = [], cons = [];
        var last = -1;
        while (LeadOf(rest, marks) is (var lead, var place))
        {
            // Each part once, in the order of the format.
            if (place <= last)
            {
                return null;
            }

            last = place;
            rest = rest[lead.Length..].Trim();
            if (place == 2)
            {
                // The reason is the last part and a sentence of its own: it goes to the end.
                return rest.Length == 0 || HasLead(rest, marks) ? null : new Parts(pros, cons, rest);
            }

            var end = EndOf(rest, marks);
            var part = rest[..end];
            var items = part.Split(marks.Item, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (items.Length == 0 || HasLead(part, marks))
            {
                return null;
            }

            if (place == 0)
            {
                pros = items;
            }
            else
            {
                cons = items;
            }

            rest = rest[Math.Min(end + 1, rest.Length)..].Trim();
        }

        return rest.Length == 0 ? new Parts(pros, cons, null) : null;
    }

    private static (string Lead, int Place)? LeadOf(string text, Marks marks)
    {
        string[] leads = [marks.Pros, marks.Cons, marks.Recommend];
        var place = Array.FindIndex(leads, l => text.StartsWith(l, StringComparison.Ordinal));
        return place < 0 ? null : (leads[place], place);
    }

    private static bool HasLead(string text, Marks marks) =>
        text.Contains(marks.Pros, StringComparison.Ordinal) || text.Contains(marks.Cons, StringComparison.Ordinal) || text.Contains(marks.Recommend, StringComparison.Ordinal);

    // Where the part ends: at its mark, or with the text.
    private static int EndOf(string text, Marks marks)
    {
        for (var at = text.IndexOf(marks.End); at >= 0; at = text.IndexOf(marks.End, at + 1))
        {
            if (!marks.EndNeedsSpace || at + 1 == text.Length || char.IsWhiteSpace(text[at + 1]))
            {
                return at;
            }
        }

        return text.Length;
    }

    // A lead word where a part could begin: a plain sentence that only has the word in it is no attempt at the format.
    private static bool UsesMarks(string? text) => text is not null && LeadAtStart().IsMatch(text);

    [GeneratedRegex(@"(?:^|[。；.;\s])\s*(?:優點|缺點|建議|Pros|Cons|Recommended)[：:]", RegexOptions.CultureInvariant)]
    private static partial Regex LeadAtStart();

    [GeneratedRegex(@"\s*[(（]\s*(?:Recommended|建議)\s*[)）]\s*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex RecommendedLabel();

    [GeneratedRegex(@"^(?<n>\d+)[.．、)]\s*(?<text>\S.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberedLine();
}
