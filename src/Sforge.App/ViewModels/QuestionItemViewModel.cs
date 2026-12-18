using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>Where a question item shows: the inbox, or the workshop's 概要 (workshop-answer-design).</summary>
public enum QuestionPlace
{
    Inbox,
    Workshop,
}

/// <summary>
/// An AskUserQuestion prompt of an app session in the inbox (ask-where, ask-mockup): agent 問你 N 個問題, one card per
/// question with option tiles and 其他, and 送出回答, which is enabled once every question has an answer.
/// </summary>
public sealed partial class QuestionItemViewModel : InboxItemViewModel
{
    private readonly IAgentSessions _sessions;
    private readonly Localizer _localizer;

    public QuestionItemViewModel(PermissionItem item, IAgentSessions sessions, Localizer localizer)
        : this(item, sessions, localizer, QuestionPlace.Inbox, null, null)
    {
    }

    /// <summary>
    /// A question item at <paramref name="place"/>. On the workshop: one single-select question sends on its pick
    /// (one-click), a PR / MR card adds 開啟 PR (via <paramref name="links"/>) and the auto-answer line, and a Merge card
    /// confirms option 1 with 確定合併到 <paramref name="baseBranch"/> (class-a-two-steps).
    /// </summary>
    public QuestionItemViewModel(PermissionItem item, IAgentSessions sessions, Localizer localizer, QuestionPlace place, string? baseBranch, ILinkOpener? links)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(localizer);
        _sessions = sessions;
        _localizer = localizer;
        var ask = item.Permission.Ask;
        var questions = ask.Questions ?? throw new ArgumentException("The prompt has no questions.", nameof(item));
        WorkspaceId = item.WorkspaceId;
        RequestId = ask.RequestId;
        KindText = localizer.Format("ask.title", questions.Count);
        SendLabel = localizer.Get("ask.send");
        Cards = [.. questions.Select((q, index) => new QuestionCardViewModel(q, $"{RequestId}-{index}", localizer, Changed))];
        Changed();
    }

    /// <inheritdoc />
    public override string Heading => KindText;

    public string RequestId { get; }

    /// <summary>agent 問你 N 個問題.</summary>
    public string KindText { get; }

    /// <summary>送出回答.</summary>
    public string SendLabel { get; }

    public IReadOnlyList<QuestionCardViewModel> Cards { get; }

    /// <summary>The PR, MR or Merge card the prompt is; null for any other question.</summary>
    public PrCard? PrCard => null;

    /// <summary>"開啟 PR #n ↗" of a PR / MR card on the workshop; null otherwise.</summary>
    public string? OpenPrText => null;

    /// <summary>"在 GitHub 合併後不用回來點：…" of a PR / MR card on the workshop; null otherwise.</summary>
    public string? AutoNoteText => null;

    /// <summary>"確定合併到 &lt;base&gt;" of a Merge card on the workshop; null otherwise.</summary>
    public string? ConfirmText => null;

    /// <summary>The class A confirm panel of a Merge card is open: option 1 is picked, nothing is sent yet.</summary>
    [ObservableProperty]
    private bool _isConfirming;

    /// <summary>Opens the PR / MR link; answers nothing.</summary>
    [RelayCommand]
    private void OpenPr()
    {
    }

    /// <summary>確定合併到 &lt;base&gt;: sends option 1.</summary>
    [RelayCommand]
    private void Confirm()
    {
    }

    /// <summary>返回: closes the confirm panel and unpicks option 1; sends nothing.</summary>
    [RelayCommand]
    private void ConfirmBack()
    {
    }

    /// <summary>還有 N 題沒回答, or null when every question has an answer.</summary>
    [ObservableProperty]
    private string? _missingText;

    /// <summary>無法送出：{0} after a send that did not reach the agent; null otherwise.</summary>
    [ObservableProperty]
    private string? _sendErrorText;

    private bool CanSend() => Cards.All(c => c.IsAnswered);

    // The item leaves once the hub resolves the request; a request that is already gone cannot be answered.
    [RelayCommand(CanExecute = nameof(CanSend))]
    private void Send()
    {
        var answers = Cards.ToDictionary(c => c.Question, c => c.Answer!, StringComparer.Ordinal);
        SendErrorText = _sessions.AnswerPermission(RequestId, PermissionAnswer.Answered(answers))
            ? null
            : _localizer.Format("ask.sendError", _localizer.Get("chat.ask.withdrawn"));
    }

    private void Changed()
    {
        var missing = Cards.Count(c => !c.IsAnswered);
        MissingText = missing > 0 ? _localizer.Format("ask.missing", missing) : null;
        SendCommand.NotifyCanExecuteChanged();
    }
}

/// <summary>
/// One question of a <see cref="QuestionItemViewModel"/>. A single-select question keeps one pick (an option or 其他);
/// a multiSelect one toggles each option and 其他.
/// </summary>
public sealed partial class QuestionCardViewModel : ObservableObject
{
    private readonly Action _changed;
    private readonly string _waitingText;
    private readonly string _pickedText;

    internal QuestionCardViewModel(AskQuestion question, string key, Localizer localizer, Action changed)
    {
        _changed = changed;
        _waitingText = localizer.Get("inbox.card.waiting");
        _pickedText = localizer.Get("inbox.card.picked");
        Key = key;
        Header = question.Header;
        Question = question.Question;
        MultiSelect = question.MultiSelect;
        MultiText = question.MultiSelect ? localizer.Get("ask.multi") : null;
        OtherLabel = localizer.Get("inbox.card.other");
        OtherPlaceholder = localizer.Get("inbox.card.otherPlaceholder");
        Options = [.. question.Options.Select((o, index) => new QuestionOptionViewModel(o.Label, o.Description, $"InboxQuestionOption-{key}-{index}", Picked))];
        _stateText = _waitingText;
    }

    /// <summary>"{request}-{question index}": the suffix of the card's AutomationIds.</summary>
    public string Key { get; }

    /// <summary>The radio group of a single-select card's options and 其他.</summary>
    public string GroupName => "InboxQuestion|" + Key;

    public string Header { get; }

    public string Question { get; }

    public bool MultiSelect { get; }

    /// <summary>可複選 for a multiSelect question; null otherwise.</summary>
    public string? MultiText { get; }

    /// <summary>其他.</summary>
    public string OtherLabel { get; }

    public string OtherPlaceholder { get; }

    public IReadOnlyList<QuestionOptionViewModel> Options { get; }

    /// <summary>其他 is picked; its text is <see cref="OtherText"/>.</summary>
    [ObservableProperty]
    private bool _isOtherSelected;

    [ObservableProperty]
    private string _otherText = string.Empty;

    /// <summary>The question has an answer: an option, or 其他 with text.</summary>
    [ObservableProperty]
    private bool _isAnswered;

    /// <summary>The chip on the card: 等你決定, or 已選，待送出 once it has an answer.</summary>
    [ObservableProperty]
    private string _stateText;

    /// <summary>
    /// The answer text claude gets (ask-multi-wire); null while the question has none. 其他 picked without text is no
    /// answer, also beside picked options of a multiSelect question (ask-mockup), as the conversation's card counts it.
    /// </summary>
    internal string? Answer =>
        IsOtherSelected && string.IsNullOrWhiteSpace(OtherText)
            ? null
            : AskUserQuestion.AnswerText([.. Options.Where(o => o.IsSelected).Select(o => o.Label)], IsOtherSelected ? OtherText : null);

    partial void OnIsOtherSelectedChanged(bool value)
    {
        if (value && !MultiSelect)
        {
            Clear(null);
        }

        Update();
    }

    partial void OnOtherTextChanged(string value) => Update();

    private void Picked(QuestionOptionViewModel option, bool selected)
    {
        if (selected && !MultiSelect)
        {
            Clear(option);
            IsOtherSelected = false;
        }

        Update();
    }

    // Unselects every option but keep.
    private void Clear(QuestionOptionViewModel? keep)
    {
        foreach (var other in Options.Where(o => o != keep))
        {
            other.IsSelected = false;
        }
    }

    private void Update()
    {
        IsAnswered = Answer is not null;
        StateText = IsAnswered ? _pickedText : _waitingText;
        _changed();
    }
}

/// <summary>One option tile: label, description, and whether it is picked.</summary>
public sealed partial class QuestionOptionViewModel : ObservableObject
{
    private readonly Action<QuestionOptionViewModel, bool> _picked;

    internal QuestionOptionViewModel(string label, string? description, string automationId, Action<QuestionOptionViewModel, bool> picked)
    {
        Label = label;
        Description = description;
        AutomationId = automationId;
        _picked = picked;
    }

    public string Label { get; }

    public string? Description { get; }

    /// <summary>"class A · 兩步" on option 1 of a Merge card on the workshop; null otherwise.</summary>
    public string? ClassAText { get; init; }

    /// <summary>InboxQuestionOption-{request}-{question}-{option}.</summary>
    public string AutomationId { get; }

    [ObservableProperty]
    private bool _isSelected;

    partial void OnIsSelectedChanged(bool value) => _picked(this, value);
}
