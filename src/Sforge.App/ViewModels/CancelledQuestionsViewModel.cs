using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>A question that had an answer when it was cancelled; <paramref name="TypedText"/> is the part of 其他 in it.</summary>
public sealed record CancelledAnswer(string Question, string Answer, string AutomationId, string? TypedText);

/// <summary>A question of the cancelled prompt as the agent asked it, to read only.</summary>
public sealed record CancelledQuestion(string Header, DecisionContent Content)
{
    public required IReadOnlyList<DecisionOptionViewModel> Options { get; init; }

    /// <summary>The titles of the parts.</summary>
    public required DecisionTexts Texts { get; init; }

    /// <summary>"{request}-{question index}": the suffix of its AutomationIds.</summary>
    public required string Key { get; init; }

    /// <summary>Why the recommendations are under the options and not marked on them; null when they are not there.</summary>
    public string? RecommendNote { get; init; }
}

/// <summary>The card of questions that were cancelled after the developer began to answer (cancelled-kept).</summary>
public sealed partial class CancelledQuestionsViewModel : ObservableObject, IArriving
{
    private readonly ForgeHub _hub;
    private readonly IClipboardService? _clipboard;
    private readonly TimeProvider _time;
    private readonly Localizer _localizer;

    public CancelledQuestionsViewModel(CancelledQuestions questions, ForgeHub hub, IClipboardService? clipboard, Localizer localizer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(questions);
        ArgumentNullException.ThrowIfNull(localizer);
        _hub = hub;
        _clipboard = clipboard;
        _localizer = localizer;
        _time = time;
        Arrival = new ArrivalClock(time);
        RequestId = questions.Ask.RequestId;
        KindText = localizer.Format("ask.title", questions.Draft.Picks.Count);
        TitleText = localizer.Get("ask.cancelled");
        NoteText = localizer.Format(
            "ask.cancelledNote", WorkspacesViewModel.Local(time, questions.At).ToString("HH:mm", CultureInfo.InvariantCulture));
        DismissLabel = localizer.Get("ask.dismiss");
        DetailsShowText = localizer.Get("ask.cancelledShow");
        DetailsHideText = localizer.Get("ask.cancelledHide");
        Texts = new DecisionTexts(localizer);
        _copyLabel = localizer.Get("ask.copyAnswer");
        Questions = [.. (questions.Ask.Questions ?? []).Select((q, index) => Original(q, $"{RequestId}-{index}"))];
        Answers =
        [
            .. Questions.Zip(questions.Draft.Picks)
                .Select((q, index) => (q.First.Content, Answer: DecisionTexts.PickText(q.First.Content, q.Second, localizer), TypedText: q.Second.Other, Index: index))
                .Where(q => q.Answer is not null)
                .Select(q => new CancelledAnswer(q.Content.Question, q.Answer!, $"DetailQuestionCancelledAnswer-{RequestId}-{q.Index}", q.TypedText)),
        ];
    }

    private CancelledQuestion Original(AskQuestion question, string key)
    {
        var content = DecisionFormat.Of(question);
        return new CancelledQuestion(question.Header, content)
        {
            Options =
            [
                .. content.Options.Select((o, index) => new DecisionOptionViewModel(
                    o, $"DetailQuestionCancelledOption-{key}-{index}", $"{key}-{index}", content.Recommended == index, Texts)),
            ],
            Texts = Texts,
            Key = key,
            RecommendNote = content.RecommendText is null ? null : _localizer.Get("decision.severalRecommended"),
        };
    }

    public string RequestId { get; }

    public ArrivalClock Arrival { get; }

    /// <summary>這張卡剛出現… after a press that did not count; null otherwise.</summary>
    [ObservableProperty]
    private string? _hintText;

    public void OnEarlyPress() => HintText = _localizer.Get("inbox.permission.early");

    /// <summary>agent 問你 N 個問題.</summary>
    public string KindText { get; }

    /// <summary>這些問題已取消，你的回答沒有送出。</summary>
    public string TitleText { get; }

    /// <summary>"agent 在 HH:mm 停止了這次提問。內容留在這裡，直到你關閉。".</summary>
    public string NoteText { get; }

    /// <summary>The questions that had an answer, in their order.</summary>
    public IReadOnlyList<CancelledAnswer> Answers { get; }

    /// <summary>All questions as they were asked, behind 看原本的題目與選項.</summary>
    public IReadOnlyList<CancelledQuestion> Questions { get; }

    /// <summary>The titles inside <see cref="Questions"/>.</summary>
    public DecisionTexts Texts { get; }

    /// <summary>關閉.</summary>
    public string DismissLabel { get; }

    /// <summary>看原本的題目與選項.</summary>
    public string DetailsShowText { get; }

    /// <summary>收起原本的題目與選項.</summary>
    public string DetailsHideText { get; }

    /// <summary>複製我的回答, or 已複製 once they were copied.</summary>
    [ObservableProperty]
    private string _copyLabel;

    /// <summary>複製我的回答: each question with its answer.</summary>
    [RelayCommand]
    private void Copy()
    {
        HintText = null;
        if (_clipboard?.TrySetText(string.Join("\n\n", Answers.Select(a => $"{a.Question}\n{a.Answer}"))) == true)
        {
            CopyLabel = _localizer.Get("ask.copied");
        }
    }

    /// <summary>關閉.</summary>
    [RelayCommand]
    private void Dismiss() => _hub.Apply(new CancelledQuestionsDismissed(RequestId, _time.GetUtcNow()));
}
