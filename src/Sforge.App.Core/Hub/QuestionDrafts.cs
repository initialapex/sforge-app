using Sforge.App.Core.Permissions;

namespace Sforge.App.Core.Hub;

/// <summary>
/// What the developer chose for one question: the places of the picked options, and the text of 其他, null when 其他 is not
/// picked. Two with the same content are equal.
/// </summary>
public sealed record QuestionPick(IReadOnlyList<int> Options, string? Other = null)
{
    public static QuestionPick None { get; } = new([]);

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

    public string? SendError { get; init; }
}

/// <summary>A withdrawn prompt whose answers were begun: it stays until the developer closes it (cancelled-leaves).</summary>
public sealed record CancelledQuestions(PermissionAsked Ask, QuestionDraft Draft, DateTimeOffset At);

/// <summary>The draft of a prompt was set; null removes it.</summary>
public sealed record QuestionDraftSet(string RequestId, QuestionDraft? Draft, DateTimeOffset At) : HubInput(At);

/// <summary>關閉 on the card of withdrawn questions.</summary>
public sealed record CancelledQuestionsDismissed(string RequestId, DateTimeOffset At) : HubInput(At);

/// <summary>The draft of a prompt changed; null when there is none.</summary>
public sealed record QuestionDraftChanged(string RequestId, QuestionDraft? Before, QuestionDraft? After) : HubChange;
