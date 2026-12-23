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

/// <summary>The task branch and the base a Merge card merges it into (class-a-two-steps); either may be unknown.</summary>
public sealed record MergeTarget(string? Branch, string? Base);

/// <summary>
/// A question text split around its PR / MR link (workshop-answer-design): <see cref="Url"/> shows as a link that runs
/// <see cref="Open"/>; <see cref="Id"/> ends its AutomationId (DetailQuestionLink-&lt;r&gt;).
/// </summary>
public sealed record QuestionLink(string Before, string Url, string After, string Id, System.Windows.Input.ICommand Open);

/// <summary>
/// An AskUserQuestion prompt of an app session in the inbox (ask-where, ask-mockup) or on the workshop's 概要
/// (workshop-answer-design): agent 問你 N 個問題, one card per question with option tiles and 其他, and 送出回答, which
/// is enabled once every question has an answer.
/// </summary>
public sealed partial class QuestionItemViewModel : InboxItemViewModel
{
    private readonly IAgentSessions _sessions;
    private readonly Localizer _localizer;
    private readonly ILinkOpener? _links;

    // On the workshop, one single-select question sends on its pick (one-click).
    private readonly bool _oneClick;

    public QuestionItemViewModel(PermissionItem item, IAgentSessions sessions, Localizer localizer)
        : this(item, sessions, localizer, QuestionPlace.Inbox, null, null)
    {
    }

    /// <summary>
    /// A question item at <paramref name="place"/>. A PR / MR card adds 開啟 PR (via <paramref name="links"/>) and the
    /// auto-answer line at both places. On the workshop only: one single-select question sends on its pick (one-click), and
    /// a Merge card confirms option 1 with 確定合併到 the base of <paramref name="merge"/>, naming the merge of its branch
    /// (class-a-two-steps).
    /// </summary>
    public QuestionItemViewModel(PermissionItem item, IAgentSessions sessions, Localizer localizer, QuestionPlace place, MergeTarget? merge, ILinkOpener? links)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(localizer);
        _sessions = sessions;
        _localizer = localizer;
        _links = links;
        var ask = item.Permission.Ask;
        var questions = ask.Questions ?? throw new ArgumentException("The prompt has no questions.", nameof(item));
        WorkspaceId = item.WorkspaceId;
        RequestId = ask.RequestId;
        KindText = localizer.Format("ask.title", questions.Count);
        SendLabel = localizer.Get("ask.send");
        PrCard = PrCard.Read(questions);

        var workshop = place == QuestionPlace.Workshop;
        _oneClick = workshop && questions.Count == 1 && !questions[0].MultiSelect;
        var isMerge = workshop && PrCard?.Kind == PrCardKind.LocalMerge;
        OpenPrText = OpenPrTextOf(PrCard, localizer);
        if (OpenPrText is not null && PrCard is { } card)
        {
            var gitLab = card.Kind == PrCardKind.MergeRequest;
            AutoNoteText = localizer.Format(gitLab ? "detailCard.autoNote.gitlab" : "detailCard.autoNote.github", card.MergedLabel);
        }

        if (isMerge)
        {
            // sforge's default base when the req names none.
            var target = string.IsNullOrWhiteSpace(merge?.Base) ? "develop" : merge.Base;
            ConfirmText = localizer.Format("detailCard.confirm", target);
            ConfirmNoteBefore = localizer.Get("detailCard.confirmNote.before");
            ConfirmCommandText = string.IsNullOrWhiteSpace(merge?.Branch) ? "git merge --no-ff" : "git merge --no-ff " + merge.Branch;
            ConfirmNoteAfter = localizer.Format("detailCard.confirmNote.after", target);
            ConfirmNoteText = ConfirmNoteBefore + ConfirmCommandText + ConfirmNoteAfter;
            ConfirmBackText = localizer.Get("detailCard.confirmBack");
            ConfirmEscText = localizer.Get("detailCard.confirmEsc");
        }

        var prefix = workshop ? "Detail" : "Inbox";
        Cards = [.. questions.Select((q, index) => new QuestionCardViewModel(
            q, $"{RequestId}-{index}", localizer, Changed, prefix, isMerge ? localizer.Get("detailCard.classA") : null, OnPicked)
        {
            Link = index == 0 ? LinkOf(q.Question) : null,
        })];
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
    public PrCard? PrCard { get; }

    /// <summary>"開啟 PR #n ↗" of a PR / MR card; null otherwise.</summary>
    public string? OpenPrText { get; }

    /// <summary>"在 GitHub 合併後不用回來點：…" of a PR / MR card; null otherwise.</summary>
    public string? AutoNoteText { get; }

    /// <summary>"確定合併到 &lt;base&gt;" of a Merge card on the workshop; null otherwise.</summary>
    public string? ConfirmText { get; }

    /// <summary>What the confirmed merge does, in the confirm panel of a Merge card on the workshop; null otherwise.</summary>
    public string? ConfirmNoteText { get; }

    /// <summary>The part of <see cref="ConfirmNoteText"/> before <see cref="ConfirmCommandText"/>.</summary>
    public string? ConfirmNoteBefore { get; }

    /// <summary>"git merge --no-ff &lt;branch&gt;", shown in the mono font; null without a confirm panel.</summary>
    public string? ConfirmCommandText { get; }

    /// <summary>The part of <see cref="ConfirmNoteText"/> after <see cref="ConfirmCommandText"/>.</summary>
    public string? ConfirmNoteAfter { get; }

    /// <summary>返回 of the confirm panel; null without one.</summary>
    public string? ConfirmBackText { get; }

    /// <summary>The muted "Esc 返回" hint of the confirm panel; null without one.</summary>
    public string? ConfirmEscText { get; }

    /// <summary>True when the card sends on its pick: one single-select question on the workshop (one-click).</summary>
    public bool IsOneClick => _oneClick;

    /// <summary>The class A confirm panel of a Merge card is open: option 1 is picked, nothing is sent yet.</summary>
    [ObservableProperty]
    private bool _isConfirming;

    /// <summary>"開啟 PR #n ↗" or "開啟 MR !n ↗" for a card with a link; null for any other question.</summary>
    internal static string? OpenPrTextOf(PrCard? card, Localizer localizer) =>
        card is { Url: not null, Number: { } number }
            ? localizer.Format(card.Kind == PrCardKind.MergeRequest ? "detailCard.openMr" : "detailCard.openPr", number)
            : null;

    /// <summary>Opens the PR / MR link; answers nothing.</summary>
    [RelayCommand]
    private void OpenPr()
    {
        if (OpenPrText is not null && PrCard?.Url is { } url)
        {
            _links?.Open(url);
        }
    }

    /// <summary>確定合併到 &lt;base&gt;: sends option 1.</summary>
    [RelayCommand]
    private void Confirm()
    {
        if (!IsConfirming)
        {
            return;
        }

        IsConfirming = false;
        Send();
    }

    /// <summary>返回: closes the confirm panel and unpicks option 1; sends nothing.</summary>
    [RelayCommand]
    private void ConfirmBack()
    {
        // Esc reaches here on any question card: only an open confirm panel has something to take back.
        if (!IsConfirming)
        {
            return;
        }

        IsConfirming = false;
        Cards[0].Options[0].IsSelected = false;
    }

    // The PR / MR URL in the question of a PR / MR card, as a link that opens it (pr-card-extra).
    private QuestionLink? LinkOf(string question)
    {
        if (OpenPrText is null || PrCard?.Url is not { } url)
        {
            return null;
        }

        var at = question.IndexOf(url, StringComparison.Ordinal);
        return at < 0 ? null : new QuestionLink(question[..at], url, question[(at + url.Length)..], RequestId, OpenPrCommand);
    }

    /// <summary>還有 N 題沒回答, or null when every question has an answer.</summary>
    [ObservableProperty]
    private string? _missingText;

    /// <summary>送出回答 shows: always, except on a one-click card until 其他 is picked (one-click).</summary>
    [ObservableProperty]
    private bool _showsSend = true;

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

    // One-click: an option picked on a one-question workshop card sends it, except option 1 of a Merge card, which
    // opens the class A confirm instead (class-a-two-steps). 其他 keeps 送出回答.
    private void OnPicked(QuestionOptionViewModel option)
    {
        if (!_oneClick)
        {
            return;
        }

        if (ConfirmText is not null && ReferenceEquals(option, Cards[0].Options[0]))
        {
            IsConfirming = true;
            return;
        }

        IsConfirming = false;
        Send();
    }

    private void Changed()
    {
        var missing = Cards.Count(c => !c.IsAnswered);
        // A one-click card needs no count until 其他 brings 送出回答 back.
        ShowsSend = !_oneClick || Cards[0].IsOtherSelected;
        MissingText = missing > 0 && ShowsSend ? _localizer.Format("ask.missing", missing) : null;
        SendCommand.NotifyCanExecuteChanged();

        // The confirm panel belongs to a picked option 1: 其他 or another pick closes it.
        if (IsConfirming && !Cards[0].Options[0].IsSelected)
        {
            IsConfirming = false;
        }
    }
}

/// <summary>
/// One question of a <see cref="QuestionItemViewModel"/>. A single-select question keeps one pick (an option or 其他);
/// a multiSelect one toggles each option and 其他.
/// </summary>
public sealed partial class QuestionCardViewModel : ObservableObject
{
    private readonly Action _changed;
    private readonly Action<QuestionOptionViewModel>? _onPicked;
    private readonly string _waitingText;
    private readonly string _pickedText;

    internal QuestionCardViewModel(AskQuestion question, string key, Localizer localizer, Action changed)
        : this(question, key, localizer, changed, "Inbox", null, null)
    {
    }

    /// <summary>
    /// A card whose AutomationIds start with <paramref name="prefix"/> (Inbox or Detail); <paramref name="classAText"/> marks
    /// option 1, and <paramref name="picked"/> hears every option the developer picks.
    /// </summary>
    internal QuestionCardViewModel(AskQuestion question, string key, Localizer localizer, Action changed, string prefix, string? classAText, Action<QuestionOptionViewModel>? picked)
    {
        _changed = changed;
        _onPicked = picked;
        GroupName = prefix + "Question|" + key;
        _waitingText = localizer.Get("inbox.card.waiting");
        _pickedText = localizer.Get("inbox.card.picked");
        Key = key;
        Header = question.Header;
        Question = question.Question;
        MultiSelect = question.MultiSelect;
        MultiText = question.MultiSelect ? localizer.Get("ask.multi") : null;
        OtherLabel = localizer.Get("inbox.card.other");
        OtherPlaceholder = localizer.Get("inbox.card.otherPlaceholder");
        Options = [.. question.Options.Select((o, index) => new QuestionOptionViewModel(o.Label, o.Description, $"{prefix}QuestionOption-{key}-{index}", Picked)
        {
            ClassAText = index == 0 ? classAText : null,
        })];
        _stateText = _waitingText;
    }

    /// <summary>"{request}-{question index}": the suffix of the card's AutomationIds.</summary>
    public string Key { get; }

    /// <summary>The radio group of a single-select card's options and 其他; the workshop's differs from the inbox's.</summary>
    public string GroupName { get; }

    public string Header { get; }

    public string Question { get; }

    /// <summary>The question split around its PR / MR link on a PR / MR card; null for a plain question.</summary>
    public QuestionLink? Link { get; init; }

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
        if (selected)
        {
            _onPicked?.Invoke(option);
        }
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

    /// <summary>InboxQuestionOption-{request}-{question}-{option}, or DetailQuestionOption-… on the workshop.</summary>
    public string AutomationId { get; }

    [ObservableProperty]
    private bool _isSelected;

    partial void OnIsSelectedChanged(bool value) => _picked(this, value);
}
