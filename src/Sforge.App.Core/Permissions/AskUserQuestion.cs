using System.Text.Json;

namespace Sforge.App.Core.Permissions;

/// <summary>One choice of an AskUserQuestion question: the label the answer names, and an optional explanation.</summary>
public sealed record AskOption(string Label, string? Description);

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
    public static IReadOnlyList<AskQuestion>? Read(string toolName, JsonElement input) => throw new NotImplementedException();

    /// <summary>
    /// The answer text of one question (ask-multi-wire): the picked labels joined with ", ", then <paramref name="other"/>
    /// (其他's text) when it has any; null when nothing was picked and <paramref name="other"/> is blank.
    /// </summary>
    public static string? AnswerText(IReadOnlyList<string> picked, string? other) => throw new NotImplementedException();
}
