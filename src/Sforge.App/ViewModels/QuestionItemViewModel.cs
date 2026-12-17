using System.Windows.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>
/// An AskUserQuestion prompt of an app session in the inbox (ask-where, ask-mockup): agent 問你 N 個問題, one card per
/// question with option tiles and 其他, and 送出回答, which is enabled once every question has an answer.
/// </summary>
public sealed class QuestionItemViewModel : InboxItemViewModel
{
    public QuestionItemViewModel(PermissionItem item, IAgentSessions sessions, Localizer localizer) => throw new NotImplementedException();

    /// <inheritdoc />
    public override string Heading => KindText;

    public string RequestId => throw new NotImplementedException();

    /// <summary>agent 問你 N 個問題.</summary>
    public string KindText => throw new NotImplementedException();

    public IReadOnlyList<QuestionCardViewModel> Cards => throw new NotImplementedException();

    /// <summary>還有 N 題沒回答, or null when every question has an answer.</summary>
    public string? MissingText => throw new NotImplementedException();

    /// <summary>無法送出：{0} after a send that did not reach the agent; null otherwise.</summary>
    public string? SendErrorText => throw new NotImplementedException();

    /// <summary>送出回答: answers the prompt with every card's answer; it cannot run while a question has none.</summary>
    public ICommand SendCommand => throw new NotImplementedException();
}

/// <summary>One question of a <see cref="QuestionItemViewModel"/>.</summary>
public sealed class QuestionCardViewModel
{
    public string Header => throw new NotImplementedException();

    public string Question => throw new NotImplementedException();

    public bool MultiSelect => throw new NotImplementedException();

    public IReadOnlyList<QuestionOptionViewModel> Options => throw new NotImplementedException();

    /// <summary>其他 is picked; its text is <see cref="OtherText"/>.</summary>
    public bool IsOtherSelected { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }

    public string OtherText { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }

    /// <summary>The question has an answer: an option, or 其他 with text.</summary>
    public bool IsAnswered => throw new NotImplementedException();
}

/// <summary>One option tile: label, description, and whether it is picked.</summary>
public sealed class QuestionOptionViewModel
{
    public string Label => throw new NotImplementedException();

    public string? Description => throw new NotImplementedException();

    public bool IsSelected { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }

    /// <summary>InboxQuestionOption-{request}-{question}-{option}.</summary>
    public string AutomationId => throw new NotImplementedException();
}
