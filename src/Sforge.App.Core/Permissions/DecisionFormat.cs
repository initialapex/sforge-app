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
public static class DecisionFormat
{
    public static DecisionContent Of(AskQuestion question) => throw new NotImplementedException();

    public static DecisionContent Of(OpenView entry) => throw new NotImplementedException();
}
