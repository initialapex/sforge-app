using System.Globalization;
using Markdig;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>What an agent that stopped said, or which usage limit stopped it, in the same words in the lists and on the detail page.</summary>
internal static class AgentPauseTexts
{
    private const int TailLines = 3;

    // Without HTML, "List<int>" keeps its type name instead of losing it as a tag.
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().DisableHtml().Build();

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

    /// <summary>The last lines that say something, as they were written; all of a short text.</summary>
    public static string Tail(string text) => string.Join('\n', Lines(text).TakeLast(TailLines));

    /// <summary>True when <see cref="Tail"/> leaves something out.</summary>
    public static bool IsCut(string text) => Lines(text).Skip(TailLines).Any();

    private static IEnumerable<string> Lines(string text) => text.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0);

    // A line that is only a mark, such as the end of a code block, says nothing.
    private static string? LastLine(string? text) =>
        text is null ? null : Lines(text).Reverse().Select(l => Markdown.ToPlainText(l.Trim(), Pipeline).Trim()).FirstOrDefault(l => l.Length > 0);

    private static string At(Localizer localizer, TimeProvider time, DateTimeOffset at)
    {
        var local = WorkspacesViewModel.Local(time, at);
        var clock = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        return local.Date == time.GetLocalNow().Date
            ? localizer.Format("limit.today", clock)
            : localizer.Format("limit.day", local.ToString("MM/dd", CultureInfo.InvariantCulture), localizer.Get("finished.weekdays").Split(',')[(int)local.DayOfWeek], clock);
    }
}
