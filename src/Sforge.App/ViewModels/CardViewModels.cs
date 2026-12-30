using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>Changes what a list shows without building again what stays the same, so shown items keep their controls.</summary>
internal static class Collections
{
    /// <summary><paramref name="current"/> when <paramref name="next"/> has equal items: a new list builds every control again.</summary>
    public static IReadOnlyList<T> Keep<T>(IReadOnlyList<T> current, IReadOnlyList<T> next) => current.SequenceEqual(next) ? current : next;

    /// <summary>Updates an observable list in place to a new order of the same or new items.</summary>
    public static void Sync<T>(ObservableCollection<T> target, IReadOnlyList<T> wanted)
        where T : class
    {
        for (var i = target.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(target[i]))
            {
                target.RemoveAt(i);
            }
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            if (i < target.Count && ReferenceEquals(target[i], wanted[i]))
            {
                continue;
            }

            var at = target.IndexOf(wanted[i]);
            if (at >= 0)
            {
                target.Move(at, i);
            }
            else
            {
                target.Insert(i, wanted[i]);
            }
        }
    }
}

/// <summary>A prompt of an app session that waits on the workshop's 概要: a permission or a question.</summary>
public abstract partial class AgentCardViewModel : ObservableObject, IWaitItem
{
    private readonly Localizer _localizer;

    protected AgentCardViewModel(Localizer localizer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _localizer = localizer;
        Arrival = new ArrivalClock(time);
    }

    public abstract string RequestId { get; }

    /// <summary>The kind, such as 等你允許: what a screen reader reads for the card.</summary>
    public abstract string KindText { get; }

    public abstract string TitleText { get; }

    public string Matter => "prompt:" + RequestId;

    public virtual bool IsWarning => false;

    /// <summary>How long ago the agent asked.</summary>
    [ObservableProperty]
    private string? _timeText;

    public ArrivalClock Arrival { get; }

    /// <summary>這張卡剛出現… after a press that did not count; null otherwise.</summary>
    [ObservableProperty]
    private string? _hintText;

    public void OnEarlyPress() => HintText = _localizer.Get("inbox.permission.early");
}

/// <summary>
/// A permission prompt of an app session. Risky: warning style, 仍要允許一次 then 拒絕… with deny the default; Normal:
/// 拒絕… then (這段 session 都允許 &lt;rule&gt; when the prompt offers a rule) 允許一次, with allow once the default (the
/// default button is the last one); Unchecked: as Normal without a default. A prompt whose answer was refused stays with
/// 關閉 only (refused-permission).
/// </summary>
public sealed partial class PermissionItemViewModel : AgentCardViewModel
{
    private readonly PermissionAsked _ask;
    private readonly Action<PermissionAnswer> _answer;
    private readonly ForgeHub? _hub;
    private readonly TimeProvider _time;
    private readonly Localizer _localizer;
    private readonly Action<string> _dismiss;

    // What was typed here and the hub has not told yet: what it tells before that is older. Null otherwise.
    private string? _typed;

    // True while the card shows the hub's reason: that change is not typed here, and going back it would never end.
    private bool _syncing;

    /// <param name="dismiss">Takes a refused prompt off every place that shows it.</param>
    public PermissionItemViewModel(PermissionItem item, IAgentSessions sessions, Localizer localizer, TimeProvider time, Action<string> dismiss)
        : this(item, answer => sessions.AnswerPermission(item.Permission.Ask.RequestId, answer), null, localizer, time, dismiss)
    {
    }

    /// <param name="hub">Keeps the reason that is typed for a denial (drafts-in-hub); null keeps it in the card only.</param>
    /// <param name="dismiss">Takes a refused prompt off every place that shows it.</param>
    internal PermissionItemViewModel(
        PermissionItem item, Action<PermissionAnswer> answer, ForgeHub? hub, Localizer localizer, TimeProvider time, Action<string> dismiss)
        : base(localizer, time)
    {
        ArgumentNullException.ThrowIfNull(item);
        _ask = item.Permission.Ask;
        _answer = answer;
        _hub = hub;
        _time = time;
        _localizer = localizer;
        _dismiss = dismiss;
        View = ConversationText.Permission(_ask, localizer);
        DenyLabel = localizer.Get("inbox.permission.deny");
        DenyPlaceholder = localizer.Get("inbox.permission.denyPlaceholder");
        DenyCancelLabel = localizer.Get("inbox.permission.denyCancel");
        DenyConfirmLabel = localizer.Get("inbox.permission.denyConfirm");
        UncheckedLabel = localizer.Get("inbox.permission.unchecked");
        DescriptionLabel = localizer.Get("inbox.permission.description");
        NotAllShownText = localizer.Get("inbox.permission.notAllShown");
        CloseLabel = localizer.Get("inbox.permission.close");
        if (hub is not null)
        {
            Sync(hub.State);
        }
    }

    /// <summary>
    /// Shows the reason that the hub has. One that was begun on another screen opens the box: it shows, not only the button
    /// that leads to it.
    /// </summary>
    internal void Sync(HubState state)
    {
        var reason = state.DenyReasons.GetValueOrDefault(RequestId) ?? string.Empty;
        if (IsRefused || (_typed is not null && _typed != reason))
        {
            return;
        }

        _typed = null;
        if (reason == DenyReason)
        {
            return;
        }

        _syncing = true;
        DenyReason = reason;
        _syncing = false;
        if (reason.Length > 0 && !IsDenying)
        {
            IsOpenedByItself = true;
            IsDenying = true;
        }
    }

    /// <summary>The card as the chat panel gets it too (permission-card-shared).</summary>
    public PermissionView View { get; private set; }

    /// <summary>True once 顯示全部 was pressed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAllText), nameof(ShowAllFieldsText))]
    private bool _isContentExpanded;

    /// <summary>The answer came too late: the card stays, says so, and offers 關閉 only.</summary>
    internal void MarkRefused()
    {
        if (IsRefused)
        {
            return;
        }

        View = ConversationText.Permission(_ask, _localizer, isRefused: true);
        IsDenying = false;
        HintText = null;
        OnPropertyChanged(string.Empty);
    }

    public override string RequestId => View.RequestId;

    /// <summary>"有風險的指令，等你允許", "等你允許", or "請求已取消".</summary>
    public override string KindText => View.KindText;

    /// <summary>有風險的指令，等你允許, or what the agent waits for with the tool's name.</summary>
    public override string TitleText => IsWarning || IsRefused ? KindText : _localizer.Format("wsSummary.now.permission", _ask.ToolName);

    public override bool IsWarning => View.IsRisky;

    public bool IsUnchecked => View.IsUnchecked;

    public bool IsRefused => View.SendErrorText is not null;

    /// <summary>The kind, then the tool or the action and its file: what a screen reader reads for the card.</summary>
    public string NameText => _localizer.Format("inbox.permission.cardName", KindText, ActionLine ?? _ask.ToolName);

    /// <summary>Why to be careful, then the agent's description; what a screen reader reads after the name.</summary>
    public string HelpText => string.Join(
        "\n", new[] { CautionText, View.DescriptionText is { } text ? _localizer.Format("inbox.permission.descriptionLine", text) : null }.OfType<string>());

    /// <summary>guard's reasons, or the reminder of an unchecked card; null when neither applies.</summary>
    public string? CautionText => ReasonText ?? View.NoticeText;

    /// <summary>"agent 想執行 Bash："; null when the card names an action instead.</summary>
    public string? ToolText => View.Content?.ActionText is null ? View.ToolText : null;

    /// <summary>The name of the content: "agent 想執行 Bash：" or "編輯檔案 a.txt".</summary>
    public string ContentName => ActionLine ?? View.ToolText;

    private string? ActionLine => View.Content is { ActionText: { } action } content ? $"{action} {content.Path}" : null;

    /// <summary>The command of a Bash or PowerShell call; otherwise the tool's input.</summary>
    public string CommandText => View.CommandText;

    /// <summary>The command or the lines, all of them; null when the call is only fields.</summary>
    public string? ContentText => View.IsCommand ? CommandText
        : View.Content is { Kind: not PermissionContentKind.Fields } content ? string.Join('\n', content.Lines.Select(l => l.Text))
        : null;

    /// <summary>The lines of a change, which show what goes and what comes; null for any other content.</summary>
    public IReadOnlyList<PermissionLine>? ChangeLines => View.Content is { Kind: PermissionContentKind.Edit } content ? content.Lines : null;

    /// <summary>True also for an empty content: Write may empty a file.</summary>
    public bool HasContent => ContentText is not null;

    public bool IsPlainContent => HasContent && ChangeLines is null;

    public string? PlainText => IsPlainContent ? ContentText : null;

    /// <summary>The fields without a place of their own; null when there are none.</summary>
    public IReadOnlyList<PermissionField>? Fields => View.Content is { Fields.Count: > 0 } content ? content.Fields : null;

    /// <summary>還沒顯示完.</summary>
    public string NotAllShownText { get; }

    /// <summary>"顯示全部（4,962 字）", or 收合 once all of it shows.</summary>
    public string ShowAllText => IsContentExpanded ? _localizer.Get("chat.me.collapse")
        : _localizer.Format("inbox.permission.showAll", (ContentText ?? string.Empty).EnumerateRunes().Count().ToString("N0", CultureInfo.InvariantCulture));

    /// <summary>The same for the fields, which fold one by one.</summary>
    public string ShowAllFieldsText => _localizer.Get(IsContentExpanded ? "chat.me.collapse" : "chat.me.showAll");

    /// <summary>guard's reasons with its own sentences, a line each; null when guard gave none.</summary>
    public string? ReasonText => View.ReasonText;

    /// <summary>True when the reasons are a list with bullets.</summary>
    public bool HasManyReasons => View.Reasons is { Count: > 1 };

    public string UncheckedLabel { get; }

    public string DescriptionLabel { get; }

    public string AllowLabel => View.AllowLabel;

    /// <summary>
    /// "這段 session 都允許 &lt;rule&gt;" (allow-for-session): the full text for the tooltip and the accessible name; null
    /// when the prompt offers allow once only (Risky, PowerShell, or no rule).
    /// </summary>
    public string? AllowSessionLabel => View.AllowSessionLabel;

    /// <summary>The rule alone, as the button shows it in monospace; null with <see cref="AllowSessionLabel"/>.</summary>
    public string? SessionRuleText => View.SessionRuleText;

    /// <summary>The button's text before the rule (這段 session 都允許); null with <see cref="AllowSessionLabel"/>.</summary>
    public string? AllowSessionPrefix => AllowSessionLabel is { } label && SessionRuleText is { } rule && label.EndsWith(rule, StringComparison.Ordinal)
        ? label[..^rule.Length].TrimEnd()
        : AllowSessionLabel;

    public string DenyLabel { get; }

    public bool IsAllowDefault => !IsDenyDefault && !IsUnchecked;

    public bool IsDenyDefault => View.IsDenyDefault;

    public string DenyPlaceholder { get; }

    public string DenyCancelLabel { get; }

    public string DenyConfirmLabel { get; }

    public string CloseLabel { get; }

    /// <summary>True while the reason box of 拒絕… is open.</summary>
    [ObservableProperty]
    private bool _isDenying;

    /// <summary>True when the box is open for a reason of another screen and not for a press here: it takes no focus.</summary>
    internal bool IsOpenedByItself { get; private set; }

    [ObservableProperty]
    private string _denyReason = string.Empty;

    partial void OnDenyReasonChanged(string value)
    {
        if (_hub is not null && !_syncing)
        {
            _typed = value;
            _hub.Apply(new DenyReasonSet(RequestId, value, _time.GetUtcNow()));
        }
    }

    // The item leaves once the hub resolves the request, or stays as refused when it was already gone.
    [RelayCommand]
    private void Allow() => _answer(PermissionAnswer.AllowOnce);

    // allow-for-session: allows and adds the prompt's rule for the rest of the session.
    [RelayCommand]
    private void AllowForSession()
    {
        if (SessionRuleText is not null && _ask.SessionRule is { } rule)
        {
            _answer(PermissionAnswer.AllowForSession(rule));
        }
    }

    [RelayCommand]
    private void Deny()
    {
        HintText = null;
        IsOpenedByItself = false;
        IsDenying = true;
    }

    [RelayCommand]
    private void DenyConfirm()
    {
        IsDenying = false;
        _answer(PermissionAnswer.Deny(string.IsNullOrWhiteSpace(DenyReason) ? null : DenyReason.Trim()));
    }

    [RelayCommand]
    private void DenyCancel() => IsDenying = false;

    [RelayCommand]
    private void ToggleContent()
    {
        HintText = null;
        IsContentExpanded = !IsContentExpanded;
    }

    /// <summary>關閉 of a card whose answer was refused.</summary>
    [RelayCommand]
    private void Close() => _dismiss(RequestId);
}

/// <summary>
/// The decision cards of one workspace, the Open section of the 規格 tab: with an app session they are answered, and the
/// answers go with 送出 review (open-cards-in-review); without one they are read-only (answerable-rule, read-only-card).
/// </summary>
public sealed partial class DecisionGroupViewModel : ObservableObject
{
    private readonly ForgeHub _hub;
    private readonly IFolderOpener _folders;
    private readonly Localizer _localizer;
    private readonly TimeProvider _time;
    private readonly string _idPrefix;

    private string? _path;
    private SentAnswers? _sent;
    private IReadOnlyList<string> _notTaken = [];

    /// <param name="idPrefix">The start of the AutomationIds of the cards, for a page that shows the same entries twice.</param>
    public DecisionGroupViewModel(string workspaceId, ForgeHub hub, IFolderOpener folders, Localizer localizer, TimeProvider time, string idPrefix = "InboxCard")
    {
        _idPrefix = idPrefix;
        ArgumentNullException.ThrowIfNull(localizer);
        _hub = hub;
        _folders = folders;
        _localizer = localizer;
        _time = time;
        WorkspaceId = workspaceId;
        OpenFolderLabel = localizer.Get("inbox.terminal.openFolder");
    }

    public ObservableCollection<DecisionCardViewModel> Cards { get; } = [];

    /// <summary>True when the app has a session of its own in the workspace (answerable-rule).</summary>
    [ObservableProperty]
    private bool _isAnswerable;

    /// <summary>The read-only hint (answer in the terminal); null when the cards can be answered.</summary>
    [ObservableProperty]
    private string? _readOnlyText;

    /// <summary>開啟工作區資料夾.</summary>
    public string OpenFolderLabel { get; }

    public string WorkspaceId { get; }

    /// <summary>The repository of the workspace; null before the first <see cref="Update"/>.</summary>
    internal RepositoryHome? Home { get; private set; }

    /// <summary>
    /// Takes the workspace's cards, draft and app session from a new snapshot; a card whose entry is unchanged stays.
    /// An entry whose after: names another entry of <paramref name="open"/> is a locked card.
    /// </summary>
    internal void Update(HubState state, WorkspaceInfo workspace, IReadOnlyList<OpenView> open, WorkspaceAttention attention)
    {
        Home = new RepositoryHome(_hub, state.RepositoryPath);
        _path = workspace.Path;
        var draft = state.Drafts.GetValueOrDefault(workspace.Id);
        _sent = draft?.Sent;
        _notTaken = attention.NotTaken;
        var session = WorkspaceSessions.Find(state, workspace.Id);
        IsAnswerable = session is not null;

        // Before the conversation shows the message, nothing tells whether the agent got the answers.
        var isTold = session is not null && state.Transcripts.GetValueOrDefault(session.SessionId)?.Entries.Any(e => e is DeveloperMessage) == true;
        var sending = !isTold ? SentState.Sent : attention.AnswersInFlight > 0 ? SentState.InFlight : SentState.NotTaken;
        ReadOnlyText = IsAnswerable ? null : _localizer.Get("inbox.readOnly.text");
        var cards = open
            .Select(entry => Cards.FirstOrDefault(c => c.Shows(entry)) ?? new DecisionCardViewModel(workspace.Id, entry, _localizer, SetAnswer, _idPrefix))
            .ToList();
        Collections.Sync(Cards, cards);
        foreach (var (card, entry) in cards.Zip(open))
        {
            var waitsFor = WorkspaceAttention.WaitsFor(entry, open);
            card.IsLocked = waitsFor is not null;
            card.LockedText = waitsFor is null ? null : _localizer.Format("wsSpec.locked", waitsFor);
            card.IsReadOnly = !IsAnswerable || card.IsLocked;
            card.Sync(draft?.Answers.GetValueOrDefault(card.Slug), SentOf(card), sending);
        }
    }

    /// <summary>The sent answers that the agent did not take, by slug, without those whose option it has changed since.</summary>
    internal Dictionary<string, CardAnswer> NotTaken() =>
        Cards.Where(c => _notTaken.Contains(c.Slug, StringComparer.Ordinal) && SentOf(c) is not null)
            .ToDictionary(c => c.Slug, c => SentOf(c)!, StringComparer.Ordinal);

    /// <summary><paramref name="answers"/> in words, by slug.</summary>
    internal Dictionary<string, string> TextsOf(IReadOnlyDictionary<string, CardAnswer> answers) =>
        Cards.Where(c => answers.ContainsKey(c.Slug)).ToDictionary(c => c.Slug, c => c.TextOf(answers[c.Slug]) ?? string.Empty, StringComparer.Ordinal);

    // An option is kept by its place. When the agent has written another one there, the sent answer is not that one.
    private CardAnswer? SentOf(DecisionCardViewModel card) =>
        _sent?.Answers.GetValueOrDefault(card.Slug) is { } sent
        && card.TextOf(sent) is { } text
        && (!_sent.Texts.TryGetValue(card.Slug, out var was) || was == text)
            ? sent
            : null;

    /// <summary>The same as "slug：answer" lines, in card order.</summary>
    internal IReadOnlyList<string> NotTakenLines()
    {
        var answers = NotTaken();
        return [.. Cards.Where(c => answers.ContainsKey(c.Slug)).Select(c => _localizer.Format("wsSummary.now.answerLine", c.Slug, c.TextOf(answers[c.Slug])!))];
    }

    // The draft lives in the hub (draft-store): the card reads its answer back from there.
    private void SetAnswer(string slug, CardAnswer answer) =>
        _hub.Apply(new DraftAnswerSet(WorkspaceId, slug, answer, _time.GetUtcNow()) { Repository = Home?.Repository });

    [RelayCommand]
    private void OpenFolder()
    {
        if (_path is not null)
        {
            _folders.Open(_path);
        }
    }

    /// <summary>
    /// Says that a message reached the agent, with 看對話 (send-feedback); without it when the developer is in another
    /// repository by now, which does not have that conversation.
    /// </summary>
    internal static void ShowSent(INotificationService? notifications, Localizer localizer, string text, RepositoryHome home, Action showChat)
    {
        if (!home.IsCurrent)
        {
            notifications?.Show(text);
            return;
        }

        notifications?.Show(text, localizer.Get("inbox.sent.openChat"), () =>
        {
            if (home.IsCurrent)
            {
                showChat();
            }
        });
    }

    /// <summary>
    /// Why a send did not reach the agent: the last line of the stderr tail of an app session the send left failed;
    /// otherwise the agent just did not get it. The 規格 tab's review says it the same way. Without its full stop: the
    /// sentence it goes into has one.
    /// </summary>
    internal static string FailureReason(RepositoryHome home, string workspaceId, Localizer localizer) =>
        home.State is { } state
        && WorkspaceSessions.Find(state, workspaceId) is { State: AgentSessionState.Failed, StdErrTail: { } tail }
        && FailureOutputViewModel.LastLineOf(tail) is { } line
            ? line.TrimEnd('.', '。')
            : localizer.Get("inbox.send.noAnswer");

    /// <summary>One line per answered card in card order, as a send writes them (message-text).</summary>
    internal IReadOnlyList<string> AnswerLines() =>
        [.. Cards.Where(c => c.IsAnswered && !c.IsLocked).Select(c => Line(c, c.AnswerText))];

    /// <summary>The same lines for <paramref name="answers"/>.</summary>
    internal IReadOnlyList<string> LinesOf(IReadOnlyDictionary<string, CardAnswer> answers) =>
        [.. Cards.Where(c => answers.ContainsKey(c.Slug)).Select(c => Line(c, c.TextOf(answers[c.Slug])!))];

    private string Line(DecisionCardViewModel card, string answer) =>
        card.Question.Length > 0
            ? _localizer.Format("inbox.send.line", card.Slug, card.Question, answer)
            : _localizer.Format("inbox.send.lineNoQuestion", card.Slug, answer);

    /// <summary>The answers that count, by slug: what a send sends.</summary>
    internal Dictionary<string, CardAnswer> Answered() =>
        Cards.Where(c => c.IsAnswered && !c.IsLocked && c.Answer is not null).ToDictionary(c => c.Slug, c => c.Answer!, StringComparer.Ordinal);

    /// <summary>The answers that count and differ from the ones last sent: what 送出 review would send anew.</summary>
    internal int UnsentCount =>
        Cards.Count(c => c.IsAnswered && !c.IsLocked && c.Answer is not null && c.Answer != SentOf(c));
}

/// <summary>What became of the answers last sent, as far as the app knows (sent-not-waiting decision).</summary>
internal enum SentState
{
    Sent,
    InFlight,
    NotTaken,
}

/// <summary>One Open entry of a workspace: the question, its options (建議 on the recommended one), 其他, and 理由.</summary>
public sealed partial class DecisionCardViewModel : ObservableObject
{
    private readonly OpenView _entry;
    private readonly Action<string, CardAnswer> _answer;
    private readonly string _pickedLabel;
    private readonly string _waitingText;
    private readonly Localizer _localizer;

    // The last answer given here that the hub has not told yet: what it tells before that is older.
    private CardAnswer? _untold;

    // True while the card shows the hub's draft: those changes are not new picks.
    private bool _syncing;

    public DecisionCardViewModel(
        string workspaceId, OpenView entry, Localizer localizer, Action<string, CardAnswer> answer, string idPrefix = "InboxCard")
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(localizer);
        _entry = entry;
        _answer = answer;
        _pickedLabel = localizer.Get("inbox.card.picked");
        _waitingText = localizer.Get("inbox.card.waiting");
        _localizer = localizer;
        WorkspaceId = workspaceId;
        IdPrefix = idPrefix;
        Slug = entry.Name;
        Matter = WaitingMatters.CardKey(workspaceId, entry);
        Question = entry.Question ?? string.Empty;
        Content = DecisionFormat.Of(entry);
        Texts = new DecisionTexts(localizer);
        Options =
        [
            .. Content.Options.Select((option, index) => new CardOptionViewModel(
                index, option, Content.Recommended == index, Texts, idPrefix + "Option-", $"{Key}-{index}", Pick)),
        ];
        OtherLabel = localizer.Get("inbox.card.other");
        OtherPlaceholder = localizer.Get("inbox.card.otherPlaceholder");
        WhyText = string.IsNullOrWhiteSpace(entry.Why) ? null : localizer.Format("inbox.card.why", entry.Why);
        HintText = Content.Raw is not null ? localizer.Get("decision.raw")
            : Question.Length == 0 && Options.Count == 0 ? localizer.Get("inbox.card.unformatted")
            : Content.IsUnread ? localizer.Get("decision.unread")
            : null;
        RecommendNote = Content.RecommendText is null ? null : Texts.Unmatched;
        _stateText = _waitingText;
    }

    public string WorkspaceId { get; }

    public string Slug { get; }

    /// <summary>The key of what waits here (<see cref="WaitingMatter"/>): a click on its Windows notice finds the card by it.</summary>
    public string Matter { get; }

    /// <summary>The start of the card's AutomationIds: InboxCard on the 規格 tab, DetailOpenCard on the card of the page.</summary>
    public string IdPrefix { get; }

    /// <summary>"{workspace id}-{slug}": the suffix of the card's AutomationIds.</summary>
    public string Key => $"{WorkspaceId}-{Slug}";

    /// <summary>The radio group of the card's options and 其他.</summary>
    public string GroupName => $"{IdPrefix}|{WorkspaceId}|{Slug}";

    public string Question { get; }

    /// <summary>What the card shows, the same as a question card (shared-layout).</summary>
    public DecisionContent Content { get; }

    /// <summary>The titles of the parts.</summary>
    public DecisionTexts Texts { get; }

    /// <summary>What a screen reader reads for the card: the question, or the slug of an entry without one.</summary>
    public string AccessibleName => Question.Length > 0 ? Question : Slug;

    public IReadOnlyList<CardOptionViewModel> Options { get; }

    /// <summary>其他.</summary>
    public string OtherLabel { get; }

    public string OtherPlaceholder { get; }

    /// <summary>"理由：…", or null when the entry has no why.</summary>
    public string? WhyText { get; }

    /// <summary>
    /// The hint of an entry that came without question and options (unformatted-open-entry), whose original text is then in
    /// <see cref="DecisionContent.Raw"/>, or of one whose tradeoffs cannot be read; null otherwise.
    /// </summary>
    public string? HintText { get; }

    /// <summary>Why the recommendation is under the options and not marked on one; null when it is not there.</summary>
    public string? RecommendNote { get; }

    /// <summary>True when the card only shows the entry: no pick, no 其他 (read-only-card).</summary>
    [ObservableProperty]
    private bool _isReadOnly;

    /// <summary>True while the entry's after: names an entry still in Open; a locked card cannot be answered.</summary>
    [ObservableProperty]
    private bool _isLocked;

    /// <summary>"等「&lt;after&gt;」回答後才能決定" while <see cref="IsLocked"/>; null otherwise.</summary>
    [ObservableProperty]
    private string? _lockedText;

    /// <summary>"已選，待送出" once an answer that counts is picked; null otherwise.</summary>
    [ObservableProperty]
    private string? _pickedText;

    /// <summary>The chip on the card: "等你決定", "已選，待送出", or for the answer last sent "已送出", "已送出，等 agent 收下" or "agent 還沒收下你的答案：…".</summary>
    [ObservableProperty]
    private string _stateText;

    /// <summary>True when the card has an option, or 其他 with text.</summary>
    [ObservableProperty]
    private bool _isAnswered;

    /// <summary>True while the card's answer is the one last sent and the agent may still take it (the chip reads 已送出).</summary>
    [ObservableProperty]
    private bool _isSent;

    /// <summary>True once the agent's turn ended without taking the card's answer: it waits again and can be changed.</summary>
    [ObservableProperty]
    private bool _isNotTaken;

    /// <summary>
    /// For an entry with <c>comment: c&lt;n&gt;</c> (line-question): "來自留言 c&lt;n&gt; · &lt;line&gt;"; null for any other entry.
    /// </summary>
    [ObservableProperty]
    private string? _sourceText;

    /// <summary>The source link's AutomationId: OpenCardSource-&lt;slug&gt;.</summary>
    [ObservableProperty]
    private string? _sourceAutomationId;

    private Action? _openSource;

    /// <summary>The source link: the thread of the comment on the 規格 tab.</summary>
    [RelayCommand]
    private void OpenSource() => _openSource?.Invoke();

    /// <summary>The line comment the entry came from (<c>comment: c&lt;n&gt;</c>, line-question); null for any other entry.</summary>
    internal string? CommentId => _entry.Fields?.GetValueOrDefault("comment")?.Trim() is { Length: > 0 } comment ? comment : null;

    /// <summary>Sets the source line and what its link opens; null text for an entry without a comment.</summary>
    internal void SetSource(string? text, string? automationId, Action? open)
    {
        SourceText = text;
        SourceAutomationId = automationId;
        _openSource = open;
    }

    /// <summary>Picking 其他 shows its text box; picking it sets the card's draft answer.</summary>
    [ObservableProperty]
    private bool _isOtherSelected;

    [ObservableProperty]
    private string _otherText = string.Empty;

    /// <summary>The hub's draft answer of this card; null when nothing is picked.</summary>
    internal CardAnswer? Answer { get; private set; }

    /// <summary>The picked option's text, or the 其他 text.</summary>
    internal string AnswerText => Options.FirstOrDefault(o => o.IsSelected)?.Text ?? OtherText.Trim();

    /// <summary>The text of <paramref name="answer"/>; null for an option that the card does not have.</summary>
    internal string? TextOf(CardAnswer answer) =>
        answer.Option is { } option ? Options.FirstOrDefault(o => o.Index == option)?.Text : answer.Other?.Trim() is { Length: > 0 } other ? other : null;

    /// <summary>Whether this card shows the entry as it is now: any field that was edited makes a new card.</summary>
    internal bool Shows(OpenView entry) =>
        string.Equals(entry.Name, _entry.Name, StringComparison.Ordinal)
        && string.Equals(entry.Question, _entry.Question, StringComparison.Ordinal)
        && string.Equals(entry.Recommend, _entry.Recommend, StringComparison.Ordinal)
        && string.Equals(entry.Why, _entry.Why, StringComparison.Ordinal)
        && string.Equals(entry.Evidence, _entry.Evidence, StringComparison.Ordinal)
        && DecisionFormat.OptionsOf(entry).SequenceEqual(DecisionFormat.OptionsOf(_entry), StringComparer.Ordinal)
        && SameFields(entry.Fields, _entry.Fields);

    /// <summary>Shows the hub's draft answer of this card (null: nothing picked) and, while it is the one last sent, what became of it.</summary>
    internal void Sync(CardAnswer? answer, CardAnswer? sent, SentState state)
    {
        _untold = _untold == answer ? null : _untold;
        answer = _untold ?? answer;
        _syncing = true;
        try
        {
            Answer = answer;
            foreach (var option in Options)
            {
                option.IsSelected = answer?.Option == option.Index;
            }

            IsOtherSelected = answer is { Option: null };
            if (answer is { Option: null })
            {
                OtherText = answer.Other ?? string.Empty;
            }

            IsAnswered = answer is not null && (answer.Option is not null || !string.IsNullOrWhiteSpace(answer.Other));
            PickedText = IsAnswered ? _pickedLabel : null;
            var isLastSent = IsAnswered && answer == sent;
            IsSent = isLastSent && state != SentState.NotTaken;
            IsNotTaken = isLastSent && !IsSent;
            StateText = IsNotTaken ? _localizer.Format("inbox.card.notTaken", AnswerText)
                : IsSent ? _localizer.Get(state == SentState.InFlight ? "inbox.card.inFlight" : "inbox.card.sent")
                : PickedText ?? _waitingText;
        }
        finally
        {
            _syncing = false;
        }
    }

    partial void OnIsOtherSelectedChanged(bool value)
    {
        if (value && !_syncing && CanAnswer)
        {
            Give(new CardAnswer(null, OtherText));
        }
    }

    partial void OnOtherTextChanged(string value)
    {
        if (IsOtherSelected && !_syncing && CanAnswer)
        {
            Give(new CardAnswer(null, value));
        }
    }

    private void Pick(int index)
    {
        if (!_syncing && CanAnswer)
        {
            Give(new CardAnswer(index, null));
        }
    }

    private void Give(CardAnswer answer)
    {
        _untold = answer;
        _answer(Slug, answer);
    }

    private bool CanAnswer => !IsReadOnly && !IsLocked;

    private static bool SameFields(IReadOnlyDictionary<string, string>? one, IReadOnlyDictionary<string, string>? other) =>
        (one?.Count ?? 0) == (other?.Count ?? 0) && (one is null || one.All(f => other!.TryGetValue(f.Key, out var value) && value == f.Value));
}

/// <summary>One option of a decision card; checking it sets the card's draft answer.</summary>
/// <remarks>Its AutomationId is InboxCardOption-{workspace id}-{slug}-{index}, DetailOpenCardOption-… on the card of the page, or ThreadDecisionOption-{slug}-{index} in a thread.</remarks>
public sealed class CardOptionViewModel : DecisionOptionViewModel
{
    private readonly Action<int> _picked;

    internal CardOptionViewModel(int index, DecisionOption option, bool isRecommended, DecisionTexts texts, string idStart, string key, Action<int> picked)
        : base(option, idStart + key, key, isRecommended, texts)
    {
        Index = index;
        _picked = picked;
    }

    public int Index { get; }

    /// <summary>The option as the entry has it.</summary>
    public string Text => Option.Original;

    /// <summary>建議.</summary>
    public string RecommendText => Texts.Recommend;

    // A radio button that loses its check is not an answer: only a check picks.
    protected override void OnPicked(bool selected)
    {
        if (selected)
        {
            _picked(Index);
        }
    }
}
