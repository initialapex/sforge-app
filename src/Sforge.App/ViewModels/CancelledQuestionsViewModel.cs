using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>A question that had an answer when it was cancelled.</summary>
public sealed record CancelledAnswer(string Question, string Answer, string AutomationId);

/// <summary>The card of questions that were cancelled after the developer began to answer (cancelled-kept).</summary>
public sealed partial class CancelledQuestionsViewModel : ObservableObject
{
    public CancelledQuestionsViewModel(CancelledQuestions questions, ForgeHub hub, IClipboardService? clipboard, Localizer localizer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(questions);
        _ = (hub, clipboard, localizer, time);
        RequestId = questions.Ask.RequestId;
    }

    public string RequestId { get; }

    /// <summary>這些問題已取消，你的回答沒有送出。</summary>
    public string TitleText => throw new NotImplementedException();

    /// <summary>The questions that had an answer, in their order.</summary>
    public IReadOnlyList<CancelledAnswer> Answers => throw new NotImplementedException();

    /// <summary>複製我的回答: each question with its answer.</summary>
    [RelayCommand]
    private void Copy() => throw new NotImplementedException();

    /// <summary>關閉.</summary>
    [RelayCommand]
    private void Dismiss() => throw new NotImplementedException();
}
