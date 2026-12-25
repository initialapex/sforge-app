using System.Text.Json;

namespace Sforge.App.Core.Permissions;

/// <summary>One choice of an AskUserQuestion question: the label the answer names, and an optional explanation.</summary>
public sealed record AskOption(string Label, string? Description)
{
    /// <summary>What the option would look like, shown with its line breaks (preview-shown); null without one.</summary>
    public string? Preview { get; init; }
}

/// <summary>One question of an AskUserQuestion call: a short header, the question, 2-4 options, and whether several may be picked.</summary>
public sealed record AskQuestion(string Header, string Question, IReadOnlyList<AskOption> Options, bool MultiSelect);

/// <summary>
/// claude's AskUserQuestion tool as the app answers it (ask-no-permission): it reaches the permission tool like any
/// tool, the app shows its questions instead of a permission card, and the answer goes back as an allow whose
/// <c>updatedInput</c> carries <c>answers</c>, question text to answer text (ask-answer-wire).
/// </summary>
public static class AskUserQuestion
{
    public const string ToolName = "AskUserQuestion";

    /// <summary>
    /// The questions of an AskUserQuestion call; null for any other tool, and for an input that has no readable
    /// question (no questions array, or a question without text or options), which shows the permission card (ask-fallback).
    /// </summary>
    public static IReadOnlyList<AskQuestion>? Read(string toolName, JsonElement input)
    {
        if (toolName != ToolName
            || input.ValueKind != JsonValueKind.Object
            || !input.TryGetProperty("questions", out var questions)
            || questions.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var read = new List<AskQuestion>();
        foreach (var question in questions.EnumerateArray())
        {
            if (ReadQuestion(question) is not { } one)
            {
                return null;
            }

            read.Add(one);
        }

        return read.Count > 0 ? read : null;
    }

    /// <summary>
    /// The answer text of one question (ask-multi-wire): the picked labels joined with ", ", then <paramref name="other"/>
    /// (其他's text) when it has any; null when nothing was picked and <paramref name="other"/> is blank.
    /// </summary>
    public static string? AnswerText(IReadOnlyList<string> picked, string? other)
    {
        ArgumentNullException.ThrowIfNull(picked);
        var parts = string.IsNullOrWhiteSpace(other) ? picked : [.. picked, other.Trim()];
        return parts.Count > 0 ? string.Join(", ", parts) : null;
    }

    // A question needs its text and at least one option with a label; anything less cannot be answered.
    private static AskQuestion? ReadQuestion(JsonElement question)
    {
        if (question.ValueKind != JsonValueKind.Object
            || Text(question, "question") is not { } text
            || !question.TryGetProperty("options", out var options)
            || options.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var read = new List<AskOption>();
        foreach (var option in options.EnumerateArray())
        {
            if (option.ValueKind != JsonValueKind.Object || Text(option, "label") is not { } label)
            {
                return null;
            }

            read.Add(new AskOption(label, Text(option, "description")) { Preview = Text(option, "preview") });
        }

        var multi = question.TryGetProperty("multiSelect", out var m) && m.ValueKind == JsonValueKind.True;
        return read.Count > 0 ? new AskQuestion(Text(question, "header") ?? string.Empty, text, read, multi) : null;
    }

    // A non-blank string property, or null.
    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : null;
}
