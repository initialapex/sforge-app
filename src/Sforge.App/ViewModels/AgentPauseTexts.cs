using System.Globalization;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>What an agent that stopped said, or which usage limit stopped it, in the same words in the lists and on the detail page.</summary>
internal static class AgentPauseTexts
{
    private const int TailLines = 3;

    /// <summary>The usage limit, else the end of the last line of what it said (paused-in-lists decision); null without either.</summary>
    public static string? InList(Localizer localizer, TimeProvider time, AgentPause pause) =>
        pause.Limit is { } limit ? Limit(localizer, time, limit) : LastLine(pause.Text) is { } line ? LastSentence.Of(line) : null;

    /// <summary>
    /// Which limit is reached and when it resets, or that it did reset (usage-limit, limit-after-reset decisions). A kind
    /// of limit that the app does not know is only called a usage limit.
    /// </summary>
    public static string Limit(Localizer localizer, TimeProvider time, UsageLimitReached limit)
    {
        // Weekly limits of one model have names of their own, such as seven_day_opus.
        var key = limit.LimitType switch
        {
            "five_hour" => "limit.fiveHour",
            { } type when type.StartsWith("seven_day", StringComparison.Ordinal) => "limit.week",
            _ => "limit.other",
        };
        return limit.ResetsAt is not { } at ? localizer.Get(key)
            : localizer.Format(key + (at > time.GetUtcNow() ? ".at" : ".over"), At(localizer, time, at));
    }

    /// <summary>
    /// The last lines that say something, as they were written but for the rows of a table; all of a short text. When they
    /// begin inside a code block, its fence comes first, so that they still read as code (repeat-the-fence decision).
    /// </summary>
    public static string Tail(string text)
    {
        List<FencedLine> tail = [.. CodeFences.Scan(TextLines(text)).TakeLast(TailLines)];
        List<string> lines = [.. tail.Select(l => l.Text)];

        // A block without what is above it: not one whose list item or quote starts on the line of its fence.
        if (tail is [{ Mark: { } mark } first, ..] && (first.Part != CodePart.Open || first.Text.TrimStart().StartsWith(mark, StringComparison.Ordinal)))
        {
            // An indented fence belongs to a list item that is cut off; the repeated one needs its end at the start of the line.
            if (tail.FindIndex(l => l.Part == CodePart.Close) is >= 0 and var end)
            {
                lines[end] = mark;
            }

            lines = [mark, .. first.Part == CodePart.Open ? lines.Skip(1) : lines];
        }

        return string.Join('\n', lines);
    }

    /// <summary>True when <see cref="Tail"/> leaves something out.</summary>
    public static bool IsCut(string text) => TextLines(text).Skip(TailLines).Any();

    // The last lines alone do not show that they are rows of a table, so tables become text first.
    private static IEnumerable<string> TextLines(string text) => MarkdownTables.Flatten(text).Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0);

    // A line that is only a mark, such as the end of a code block, says nothing.
    private static string? LastLine(string? text) =>
        text is null ? null : TextLines(text).Reverse().Select(Core.Hub.LastLine.PlainText).FirstOrDefault(l => l.Length > 0);

    internal static string At(Localizer localizer, TimeProvider time, DateTimeOffset at)
    {
        var local = WorkspacesViewModel.Local(time, at);
        var clock = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        return local.Date == time.GetLocalNow().Date
            ? localizer.Format("limit.today", clock)
            : localizer.Format("limit.day", local.ToString("MM/dd", CultureInfo.InvariantCulture), localizer.Get("finished.weekdays").Split(',')[(int)local.DayOfWeek], clock);
    }
}
