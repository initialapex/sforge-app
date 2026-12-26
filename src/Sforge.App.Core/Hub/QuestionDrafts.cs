using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Hub;

/// <summary>
/// What the developer chose for one question: the places of the picked options, and the text of 其他, null when 其他 is not
/// picked. Two with the same content are equal.
/// </summary>
public sealed record QuestionPick(IReadOnlyList<int> Options, string? Other = null)
{
    public static QuestionPick None { get; } = new([]);

    /// <summary>True when it says something: an option, or 其他 with a text.</summary>
    public bool HasContent => Options.Count > 0 || !string.IsNullOrWhiteSpace(Other);

    public bool Equals(QuestionPick? other) =>
        other is not null && Options.SequenceEqual(other.Options) && string.Equals(Other, other.Other, StringComparison.Ordinal);

    public override int GetHashCode() => HashCode.Combine(Options.Count, Other);
}

/// <summary>The 5 seconds before a picked answer is sent: when they end, or while they are held, what is left of them.</summary>
public sealed record SendCountdown(DateTimeOffset EndsAt, TimeSpan? HeldAt = null)
{
    public bool IsHeld => HeldAt is not null;

    public TimeSpan Remaining(DateTimeOffset now) => HeldAt ?? (EndsAt > now ? EndsAt - now : TimeSpan.Zero);
}

/// <summary>
/// The answers of a waiting AskUserQuestion prompt before they are sent, one pick per question (question-draft-store).
/// <see cref="Countdown"/> runs on a single question only; <see cref="SendError"/> says why the last send failed.
/// </summary>
public sealed record QuestionDraft(IReadOnlyList<QuestionPick> Picks)
{
    public SendCountdown? Countdown { get; init; }

    /// <summary>The key of the text (<see cref="Localization.Strings"/>) that says why; null when no send failed.</summary>
    public string? SendError { get; init; }

    public bool Equals(QuestionDraft? other) =>
        other is not null && Picks.SequenceEqual(other.Picks) && Countdown == other.Countdown && SendError == other.SendError;

    public override int GetHashCode() => HashCode.Combine(Picks.Count, Countdown, SendError);
}

/// <summary>The answer texts of picks, as claude gets them (original-text-back).</summary>
public static class QuestionAnswers
{
    /// <summary>
    /// The answer of one question; null while it has none. 其他 without text is no answer, also beside picked options of a
    /// question that takes several (ask-mockup).
    /// </summary>
    public static string? TextOf(AskQuestion question, QuestionPick pick)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(pick);
        return pick.Other is not null && string.IsNullOrWhiteSpace(pick.Other)
            ? null
            : AskUserQuestion.AnswerText([.. pick.Options.Select(o => question.Options[o].Label)], pick.Other);
    }

    /// <summary>
    /// The answers by question text, which is how claude reads them; null while a question has none. Two questions with the
    /// same text have one place there, so it holds both answers.
    /// </summary>
    public static IReadOnlyDictionary<string, string>? Of(IReadOnlyList<AskQuestion> questions, IReadOnlyList<string?> texts)
    {
        ArgumentNullException.ThrowIfNull(questions);
        ArgumentNullException.ThrowIfNull(texts);
        if (texts.Count != questions.Count || texts.Contains(null))
        {
            return null;
        }

        return questions.Zip(texts)
            .GroupBy(q => q.First.Question, q => q.Second!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => string.Join(", ", g.Distinct(StringComparer.Ordinal)), StringComparer.Ordinal);
    }
}

/// <summary>A withdrawn prompt whose answers were begun: it stays until the developer closes it (cancelled-leaves).</summary>
public sealed record CancelledQuestions(PermissionAsked Ask, QuestionDraft Draft, DateTimeOffset At)
{
    /// <summary>
    /// Those of a workspace of the current repository, oldest first, of every session it had: a new agent does not take
    /// what was written for the one before.
    /// </summary>
    public static IReadOnlyList<CancelledQuestions> In(HubState state, string workspaceId)
    {
        ArgumentNullException.ThrowIfNull(state);
        return [.. state.CancelledQuestions.Where(c =>
            state.Sessions.FirstOrDefault(s => s.SessionId == c.Ask.SessionId) is { } session && WorkspaceSessions.IsOf(state, session, workspaceId))];
    }
}

/// <summary>The draft of a prompt was set; null removes it.</summary>
public sealed record QuestionDraftSet(string RequestId, QuestionDraft? Draft, DateTimeOffset At) : HubInput(At);

/// <summary>
/// A part of the draft of a prompt changed. The hub makes the new draft from the one it has then, so two that change
/// different parts at the same time both keep theirs. <paramref name="Edit"/> gets null, and may return it, for no draft.
/// </summary>
internal sealed record QuestionDraftEdited(string RequestId, Func<QuestionDraft?, QuestionDraft?> Edit, DateTimeOffset At) : HubInput(At);

/// <summary>關閉 on the card of withdrawn questions.</summary>
public sealed record CancelledQuestionsDismissed(string RequestId, DateTimeOffset At) : HubInput(At);

/// <summary>The draft of a prompt changed; null when there is none.</summary>
public sealed record QuestionDraftChanged(string RequestId, QuestionDraft? Before, QuestionDraft? After) : HubChange;

/// <summary>The reason that the developer writes for denying a permission prompt; an empty one leaves none.</summary>
public sealed record DenyReasonSet(string RequestId, string Reason, DateTimeOffset At) : HubInput(At);

/// <summary>The reason begun for denying a prompt changed, or left with the prompt.</summary>
public sealed record DenyReasonChanged(string RequestId) : HubChange;
