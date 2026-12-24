using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;

namespace Sforge.App.ViewModels;

/// <summary>
/// What happened to an answer, for a screen reader: each start of a countdown, undo, send, failed send and cancellation of
/// begun answers once, never a second or a hold.
/// </summary>
/// <remarks>
/// The only voice for these in the app. It follows the hub and not a page, so it says them whichever screens show the
/// question, also when none does; the pages and the chat page must stay silent about them.
/// </remarks>
public sealed partial class QuestionStatusViewModel : ObservableObject
{
    private readonly Localizer _localizer;

    public QuestionStatusViewModel(ForgeHub hub, Localizer localizer)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(localizer);
        _localizer = localizer;
        hub.Changed += (_, e) => Say(e);
    }

    /// <summary>What was said last (QuestionStatus); null before the first.</summary>
    [ObservableProperty]
    private string? _text;

    private void Say(HubChangedEventArgs e)
    {
        if (e.Changes.Select(change => TextOf(change, e)).FirstOrDefault(t => t is not null) is { } text)
        {
            // The same text twice is said twice.
            Text = null;
            Text = text;
        }
    }

    private string? TextOf(HubChange change, HubChangedEventArgs e) => change switch
    {
        QuestionDraftChanged { After: { Countdown: not null } after } c when c.Before?.Countdown is null || !c.Before.Picks.SequenceEqual(after.Picks) =>
            QuestionsOf(e.State, c.RequestId) is { } questions
                ? $"{_localizer.Format("ask.willSend", DecisionTexts.PickText(DecisionFormat.Of(questions[0]), after.Picks[0], _localizer) ?? string.Empty)} · {_localizer.Format("ask.sendsIn", (int)QuestionDesk.Delay.TotalSeconds)}"
                : null,
        QuestionDraftChanged { After.SendError: { } error } c when c.Before?.SendError != error => _localizer.Format("ask.sendError", _localizer.Get(error)),

        // The draft of a prompt that is over leaves too: that is no undo.
        QuestionDraftChanged { Before.Countdown: not null, After: null } c when QuestionsOf(e.State, c.RequestId) is not null => _localizer.Get("ask.undone"),
        PermissionRemoved { Permission.Ask.RequestId: var id } => Ended(id, e),
        _ => null,
    };

    // An answer that the app found by itself is said only to a developer who had begun to answer.
    private string? Ended(string requestId, HubChangedEventArgs e) =>
        e.State.Receipts.FirstOrDefault(r => r.Ask.RequestId == requestId) is { } receipt
            ? !receipt.Answer.ByApp || e.Changes.Any(c => c is QuestionDraftChanged draft && draft.RequestId == requestId) ? _localizer.Get("inbox.card.sent") : null
            : e.State.CancelledQuestions.Any(c => c.Ask.RequestId == requestId) ? _localizer.Get("ask.cancelled") : null;

    private static IReadOnlyList<AskQuestion>? QuestionsOf(HubState state, string requestId) =>
        state.Permissions.FirstOrDefault(p => p.Ask.RequestId == requestId)?.Ask.Questions;
}
