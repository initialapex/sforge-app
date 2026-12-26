using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>The task branch and the base a Merge card merges it into (class-a-two-steps); either may be unknown.</summary>
public sealed record MergeTarget(string? Branch, string? Base);

/// <summary>
/// A question text split around its PR / MR link (workshop-answer-design): <see cref="Url"/> shows as a link that runs
/// <see cref="Open"/>; <see cref="Id"/> ends its AutomationId (DetailQuestionLink-&lt;r&gt;).
/// </summary>
public sealed record QuestionLink(string Before, string Url, string After, string Id, System.Windows.Input.ICommand Open);

/// <summary>
/// An AskUserQuestion prompt of an app session on the workshop's 概要 (ask-mockup,
/// workshop-answer-design): agent 問你 N 個問題, one card per question with option tiles and 其他, and 送出回答, which
/// is enabled once every question has an answer. The picks live in the hub (drafts-in-hub): the card shows them with
/// <see cref="Sync"/> and gives each pick to the desk, which sends it.
/// </summary>
public sealed partial class QuestionItemViewModel : AgentCardViewModel
{
    private readonly QuestionDesk _desk;
    private readonly ForgeHub _hub;
    private readonly Localizer _localizer;
    private readonly ILinkOpener? _links;
    private readonly Countdowns _countdowns;
    private readonly Guid _sessionId;

    // One single-select question sends on its pick, after the countdown (one-click).
    private readonly bool _oneClick;

    private QuestionDraft? _draft;

    // Per question, the last pick of this card that the hub has not told yet: what it tells before that is older.
    private readonly QuestionPick?[] _untold;

    // The last pick of this card until its countdown shows: the hub may take it only after the press has returned.
    private QuestionPick? _picked;

    // The countdown that runs is of a pick of this card.
    private bool _countsHere;

    // This card sent its answers: the prompt goes once the hub has heard of it, which other changes may come before.
    private bool _isSent;

    /// <summary>
    /// A PR / MR card adds 開啟 PR (via <paramref name="links"/>) and the auto-answer line. One single-select question
    /// sends its pick after the countdown (one-click), and a Merge card confirms option 1 with 確定合併到 the base of <paramref name="merge"/>, naming the merge of its branch
    /// (class-a-two-steps).
    /// </summary>
    public QuestionItemViewModel(
        PermissionItem item, QuestionDesk desk, ForgeHub hub, Localizer localizer, TimeProvider time, MergeTarget? merge, ILinkOpener? links)
        : base(localizer, time)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(desk);
        ArgumentNullException.ThrowIfNull(hub);
        _desk = desk;
        _hub = hub;
        _countdowns = new Countdowns(desk, hub, time, localizer);
        _localizer = localizer;
        _links = links;
        var ask = item.Permission.Ask;
        var questions = ask.Questions ?? throw new ArgumentException("The prompt has no questions.", nameof(item));
        RequestId = ask.RequestId;
        _sessionId = ask.SessionId;
        _untold = new QuestionPick?[questions.Count];
        Texts = new DecisionTexts(localizer);
        KindText = localizer.Format("ask.title", questions.Count);
        SendLabel = localizer.Get("ask.send");
        PrCard = PrCard.Read(questions);

        _oneClick = questions.Count == 1 && !questions[0].MultiSelect;
        var isMerge = PrCard?.Kind == PrCardKind.LocalMerge;
        OpenPrText = OpenPrTextOf(PrCard, localizer);
        if (OpenPrText is not null && PrCard is { } card)
        {
            var gitLab = card.Kind == PrCardKind.MergeRequest;
            AutoNoteText = localizer.Format(gitLab ? "detailCard.autoNote.gitlab" : "detailCard.autoNote.github", card.MergedLabel);
        }

        TitleText = PrCard is { Url: not null, Name: not null } open ? WorkRowTexts.PrOpen(localizer, open)
            : localizer.Format("wsSummary.now.question", questions.Count, WorkRowTexts.Headers(localizer, questions));
        if (isMerge)
        {
            // sforge's default base when the req names none.
            var target = string.IsNullOrWhiteSpace(merge?.Base) ? "develop" : merge.Base;
            TitleText = localizer.Format("waitCard.merge", target);
            ConfirmText = localizer.Format("detailCard.confirm", target);
            ConfirmNoteBefore = localizer.Get("detailCard.confirmNote.before");
            ConfirmCommandText = string.IsNullOrWhiteSpace(merge?.Branch) ? "git merge --no-ff" : "git merge --no-ff " + merge.Branch;
            ConfirmNoteAfter = localizer.Format("detailCard.confirmNote.after", target);
            ConfirmNoteText = ConfirmNoteBefore + ConfirmCommandText + ConfirmNoteAfter;
            ConfirmBackText = localizer.Get("detailCard.confirmBack");
            ConfirmEscText = localizer.Get("detailCard.confirmEsc");
        }

        Cards = [.. questions.Select((q, index) =>
        {
            var content = DecisionFormat.Of(q);
            return new QuestionCardViewModel(
                q, content, $"{RequestId}-{index}", localizer, Texts, isMerge ? localizer.Get("detailCard.classA") : null, pick => Pick(index, pick))
            {
                Link = index == 0 ? LinkOf(content.Question) : null,
            };
        })];
        Sync(hub.State);
    }

    public override string RequestId { get; }

    /// <summary>agent 問你 N 個問題.</summary>
    public override string KindText { get; }

    /// <summary>"PR #n 已開好，還沒合併", 等你決定：要不要合併到 &lt;base&gt;, or how many questions with their names.</summary>
    public override string TitleText { get; }

    /// <summary>The titles that the cards share with those of 規格.</summary>
    public DecisionTexts Texts { get; }

    /// <summary>The countdown of the picked answer; null when none runs (undo-on-leave).</summary>
    [ObservableProperty]
    private CountdownViewModel? _countdown;

    /// <summary>
    /// "點選項後 5 秒送出，期間可以復原。" while a card that sends on its pick waits for it, or that option 1 of a Merge card
    /// asks for a confirmation; null once the countdown, 送出回答 or the confirmation takes its place.
    /// </summary>
    [ObservableProperty]
    private string? _sendHintText;

    /// <summary>True for several questions: the overview of their answers shows above them.</summary>
    public bool HasIndex => Cards.Count > 1;

    /// <summary>送出回答.</summary>
    public string SendLabel { get; }

    /// <summary>True once an answer goes out from this card: it was sent, or it counts down.</summary>
    internal bool IsAnsweredHere => _isSent || _countsHere;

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

    /// <summary>True when the card sends on its pick: one single-select question (one-click).</summary>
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
        if (IsConfirming)
        {
            Send();
        }
    }

    /// <summary>返回: closes the confirm panel and unpicks option 1; sends nothing.</summary>
    [RelayCommand]
    private void ConfirmBack()
    {
        // Esc reaches here on any question card: only an open confirm panel has something to take back.
        if (IsConfirming)
        {
            Pick(0, QuestionPick.None);
        }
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

    /// <summary>"還有 N 題沒回答：&lt;names&gt;" (without the names for a single question), or null when every question has an answer.</summary>
    [ObservableProperty]
    private string? _missingText;

    /// <summary>送出回答 shows: always, except on a one-click card, where it is for 其他 and for a pick whose send failed.</summary>
    [ObservableProperty]
    private bool _showsSend = true;

    /// <summary>無法送出：{0} after a send that did not reach the agent; null otherwise.</summary>
    [ObservableProperty]
    private string? _sendErrorText;

    private bool CanSend() => !IsConfirming && Cards.All(c => c.IsAnswered);

    // The item leaves once the hub resolves the request; a send that failed is in the draft, which Sync shows.
    [RelayCommand(CanExecute = nameof(CanSend))]
    private void Send()
    {
        _isSent = true;
        _isSent = _desk.Send(RequestId);
    }

    /// <summary>Shows the draft that the hub has now, and what became of its countdown and its send.</summary>
    /// <returns>True when the options moved without the developer: the text before the question was completed only now.</returns>
    internal bool Sync(HubState state)
    {
        var draft = state.QuestionDrafts.GetValueOrDefault(RequestId);
        if (!ReferenceEquals(draft, _draft))
        {
            // A press counted, here or on another screen.
            _draft = draft;
            HintText = null;
        }

        var backgrounds = Cards.Select(c => c.BackgroundText).ToList();
        var background = Cards.Any(c => c.Content.Cause is null) ? QuestionBackground.Of(state, _sessionId, RequestId) : null;
        Countdown = _countdowns.Of(state, RequestId, "DetailQuestionCountdown");
        var isPickOfHere = Countdown is not null && _picked is not null && draft!.Picks[0] == _picked;
        _countsHere = Countdown is not null && (_countsHere || isPickOfHere);
        _picked = isPickOfHere ? null : _picked;
        foreach (var (card, index) in Cards.Select((c, i) => (c, i)))
        {
            var told = draft?.Picks[index] ?? QuestionPick.None;
            _untold[index] = _untold[index] == told ? null : _untold[index];
            card.Sync(_untold[index] ?? told, background, Countdown is not null);
        }

        // The confirm panel belongs to a picked option 1, on whichever screen it was picked (class-a-two-steps).
        IsConfirming = ConfirmText is not null && Cards[0].Options[0].IsSelected;
        SendErrorText = draft?.SendError is { } error ? _localizer.Format("ask.sendError", _localizer.Get(error)) : null;
        ShowsSend = !_oneClick || Cards[0].IsOtherSelected || (Cards[0].IsAnswered && _untold[0] is null && Countdown is null && !IsConfirming);
        SendHintText = !_oneClick || ShowsSend || Countdown is not null || IsConfirming ? null
            : ConfirmText is null ? _localizer.Get("ask.sendHint")
            : _localizer.Format("waitCard.confirmHint", Cards[0].Options[0].Label);
        MissingText = ShowsSend ? Missing() : null;
        SendCommand.NotifyCanExecuteChanged();
        return !Cards.Select(c => c.BackgroundText).SequenceEqual(backgrounds);
    }

    /// <summary>The page goes out of sight: the pointer is not on its countdown any more, which goes on.</summary>
    internal void Release() => _countdowns.Release();

    private string? Missing()
    {
        List<string> missing = [.. Cards.Where(c => !c.IsAnswered).Select(c => c.Header)];
        return missing.Count == 0 ? null
            : HasIndex ? _localizer.Format("ask.missingNamed", missing.Count, string.Join(_localizer.Get("ask.headerSep"), missing))
            : _localizer.Format("ask.missing", missing.Count);
    }

    // The hub's answer comes back through the page; a pick that it did not take is taken back here.
    private void Pick(int question, QuestionPick pick)
    {
        _picked = pick;
        _untold[question] = _desk.Pick(RequestId, question, pick);
        Sync(_hub.State);
    }
}

/// <summary>
/// One question of a <see cref="QuestionItemViewModel"/>. A single-select question keeps one pick (an option or 其他);
/// a multiSelect one toggles each option and 其他.
/// </summary>
public sealed partial class QuestionCardViewModel : ObservableObject
{
    private readonly Action<QuestionPick> _pick;
    private readonly Localizer _localizer;

    // True while the card shows the hub's draft: those changes are not new picks.
    private bool _syncing;

    /// <summary>
    /// <paramref name="classAText"/> marks option 1, and <paramref name="pick"/> hears every choice of the developer.
    /// </summary>
    internal QuestionCardViewModel(
        AskQuestion question, DecisionContent content, string key, Localizer localizer, DecisionTexts texts, string? classAText, Action<QuestionPick> pick)
    {
        _pick = pick;
        _localizer = localizer;
        GroupName = "DetailQuestion|" + key;
        Key = key;
        Header = question.Header;
        Question = question.Question;
        Content = content;
        Texts = texts;
        HintText = content.IsUnread ? localizer.Get("decision.unread") : null;
        RecommendNote = content.RecommendText is null ? null : localizer.Get("decision.severalRecommended");
        MultiSelect = question.MultiSelect;
        MultiText = question.MultiSelect ? localizer.Get("ask.multi") : null;
        OtherLabel = localizer.Get("inbox.card.other");
        OtherPlaceholder = localizer.Get("inbox.card.otherPlaceholder");
        Options = [.. content.Options.Select((o, index) => new QuestionOptionViewModel(o, $"{key}-{index}", content.Recommended == index, texts, Picked)
        {
            ClassAText = index == 0 ? classAText : null,
        })];
        WaitingText = localizer.Get("inbox.card.waiting");
        _stateText = WaitingText;
    }

    /// <summary>"{request}-{question index}": the suffix of the card's AutomationIds.</summary>
    public string Key { get; }

    /// <summary>The radio group of a single-select card's options and 其他.</summary>
    public string GroupName { get; }

    public string Header { get; }

    public string Question { get; }

    /// <summary>What the card shows (shared-layout); <see cref="Question"/> stays the text the agent knows.</summary>
    public DecisionContent Content { get; }

    /// <summary>The titles of the parts.</summary>
    public DecisionTexts Texts { get; }

    /// <summary>優缺點的格式看不懂，選項說明照原文顯示。 when it is so; null otherwise.</summary>
    public string? HintText { get; }

    /// <summary>Why the recommendations are under the options and not marked on them; null when they are not there.</summary>
    public string? RecommendNote { get; }

    /// <summary>What the agent wrote before it asked, when the question has no cause; null otherwise (background-fallback).</summary>
    [ObservableProperty]
    private string? _backgroundText;

    /// <summary>The answer in the overview of several questions (DetailQuestionIndex-…); null while there is none.</summary>
    [ObservableProperty]
    private string? _answerText;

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

    /// <summary>等你決定: the chip keeps its width while a countdown runs, so the options below the header do not move.</summary>
    public string WaitingText { get; }

    /// <summary>The chip on the card: 等你決定, 已選，待送出 once it has an answer, or 將送出 while that counts down.</summary>
    [ObservableProperty]
    private string _stateText;

    /// <summary>Shows the hub's draft of this question.</summary>
    internal void Sync(QuestionPick pick, string? background, bool countsDown)
    {
        _syncing = true;
        try
        {
            foreach (var (option, index) in Options.Select((o, i) => (o, i)))
            {
                option.IsSelected = pick.Options.Contains(index);
            }

            // The text stays while 其他 is not picked, for when it is picked again.
            OtherText = pick.Other ?? OtherText;
            IsOtherSelected = pick.Other is not null;
            IsAnswered = pick.HasContent && (pick.Other is null || !string.IsNullOrWhiteSpace(pick.Other));
            AnswerText = IsAnswered ? DecisionTexts.PickText(Content, pick, _localizer) : null;
            StateText = _localizer.Get(countsDown ? "ask.willSendState" : IsAnswered ? "inbox.card.picked" : "inbox.card.waiting");
            BackgroundText = Content.Cause is null ? background : null;
        }
        finally
        {
            _syncing = false;
        }
    }

    partial void OnIsOtherSelectedChanged(bool value) => Picked(value);

    partial void OnOtherTextChanged(string value)
    {
        if (IsOtherSelected)
        {
            Picked(true);
        }
    }

    private void Picked(QuestionOptionViewModel option, bool selected) => Picked(selected, option);

    // A radio button loses its check because another one got it, which is the pick; only a check box takes its own back.
    private void Picked(bool selected, QuestionOptionViewModel? option = null)
    {
        if (_syncing || (!selected && !MultiSelect))
        {
            return;
        }

        _pick(MultiSelect ? new QuestionPick([.. Enumerable.Range(0, Options.Count).Where(i => Options[i].IsSelected)], IsOtherSelected ? OtherText : null)
            : option is null ? new QuestionPick([], OtherText)
            : new QuestionPick([Options.ToList().IndexOf(option)]));
    }
}

/// <summary>One option tile of a question.</summary>
public sealed class QuestionOptionViewModel : DecisionOptionViewModel
{
    private readonly Action<QuestionOptionViewModel, bool> _picked;

    internal QuestionOptionViewModel(DecisionOption option, string key, bool isRecommended, DecisionTexts texts, Action<QuestionOptionViewModel, bool> picked)
        : base(option, "DetailQuestionOption-" + key, key, isRecommended, texts)
    {
        _picked = picked;
    }

    /// <summary>The explanation as written; null when it is in the pros and cons of <see cref="DecisionOptionViewModel.Option"/>.</summary>
    public string? Description => Option.Description;

    protected override void OnPicked(bool selected) => _picked(this, selected);
}
