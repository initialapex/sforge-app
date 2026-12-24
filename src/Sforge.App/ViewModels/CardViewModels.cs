using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Cli;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>Updates an observable list in place to a new order of the same or new items, so shown items keep their controls.</summary>
internal static class Collections
{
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
public abstract partial class AgentCardViewModel : ObservableObject
{
    public abstract string RequestId { get; }

    /// <summary>The card's kind line, such as 等你允許; also what a screen reader reads for the card.</summary>
    public abstract string KindText { get; }

    /// <summary>How long ago the agent asked.</summary>
    [ObservableProperty]
    private string? _timeText;
}

/// <summary>
/// A permission prompt of an app session. Risky: warning style, 仍要允許一次 then 拒絕… with deny the default; Normal:
/// 拒絕… then (這段 session 都允許 &lt;rule&gt; when the prompt offers a rule) 允許一次, with allow once the default (the
/// default button is the last one).
/// </summary>
public sealed partial class PermissionItemViewModel : AgentCardViewModel, IArriving
{
    /// <summary>The card as the chat panel gets it too (permission-card-shared).</summary>
    public PermissionView View { get; }

    public ArrivalClock Arrival { get; }

    /// <summary>這張卡剛出現… after a press that did not count; null otherwise.</summary>
    [ObservableProperty]
    private string? _hintText;

    /// <summary>True once 顯示全部 was pressed.</summary>
    [ObservableProperty]
    private bool _isContentExpanded;

    public void OnEarlyPress() => HintText = _localizer.Get("inbox.permission.early");

    /// <summary>關閉 of a card whose answer was refused.</summary>
    [RelayCommand]
    private void Close() => throw new NotImplementedException(RequestId);

    private readonly IAgentSessions _sessions;
    private readonly Localizer _localizer;

    // The rule 這段 session 都允許 adds; null when the prompt offers allow once only.
    private readonly SessionRule? _sessionRule;

    public PermissionItemViewModel(PermissionItem item, IAgentSessions sessions, Localizer localizer, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(localizer);
        _sessions = sessions;
        _localizer = localizer;
        Arrival = new ArrivalClock(time);
        var ask = item.Permission.Ask;
        var card = ConversationText.Permission(ask, localizer);
        View = card;
        RequestId = card.RequestId;
        KindText = card.KindText;
        IsWarning = card.IsRisky;
        ToolText = card.ToolText;
        CommandText = card.CommandText;
        ReasonText = card.ReasonText;
        AllowLabel = card.AllowLabel;
        AllowSessionLabel = card.AllowSessionLabel;
        SessionRuleText = card.SessionRuleText;
        AllowSessionPrefix = AllowSessionLabel is { } label && SessionRuleText is { } rule && label.EndsWith(rule, StringComparison.Ordinal)
            ? label[..^rule.Length].TrimEnd()
            : AllowSessionLabel;
        _sessionRule = card.SessionRuleText is null ? null : ask.SessionRule;
        DenyLabel = localizer.Get("inbox.permission.deny");
        IsAllowDefault = !card.IsDenyDefault && !card.IsUnchecked;
        IsDenyDefault = card.IsDenyDefault;
        DenyPlaceholder = localizer.Get("inbox.permission.denyPlaceholder");
        DenyCancelLabel = localizer.Get("inbox.permission.denyCancel");
        DenyConfirmLabel = localizer.Get("inbox.permission.denyConfirm");
    }

    public override string RequestId { get; }

    /// <summary>"有風險的指令，等你允許" or "等你允許".</summary>
    public override string KindText { get; }

    public bool IsWarning { get; }

    /// <summary>"agent 想執行 Bash：".</summary>
    public string ToolText { get; }

    /// <summary>The command of a Bash or PowerShell call; otherwise the tool's input.</summary>
    public string CommandText { get; }

    /// <summary>guard's reasons with its own sentences, a line each; null when guard gave none.</summary>
    public string? ReasonText { get; }

    public string AllowLabel { get; }

    /// <summary>
    /// "這段 session 都允許 &lt;rule&gt;" (allow-for-session): the full text for the tooltip and the accessible name; null
    /// when the prompt offers allow once only (Risky, PowerShell, or no rule).
    /// </summary>
    public string? AllowSessionLabel { get; }

    /// <summary>The rule alone, as the button shows it in monospace; null with <see cref="AllowSessionLabel"/>.</summary>
    public string? SessionRuleText { get; }

    /// <summary>The button's text before the rule (這段 session 都允許); null with <see cref="AllowSessionLabel"/>.</summary>
    public string? AllowSessionPrefix { get; }

    public string DenyLabel { get; }

    public bool IsAllowDefault { get; }

    public bool IsDenyDefault { get; }

    public string DenyPlaceholder { get; }

    public string DenyCancelLabel { get; }

    public string DenyConfirmLabel { get; }

    /// <summary>True while the reason box of 拒絕… is open.</summary>
    [ObservableProperty]
    private bool _isDenying;

    [ObservableProperty]
    private string _denyReason = string.Empty;

    // The item leaves once the hub resolves the request (AnswerPermission resolves it, answered or already gone).
    [RelayCommand]
    private void Allow() => _sessions.AnswerPermission(RequestId, PermissionAnswer.AllowOnce);

    // allow-for-session: allows and adds the prompt's rule for the rest of the session.
    [RelayCommand]
    private void AllowForSession()
    {
        if (_sessionRule is { } rule)
        {
            _sessions.AnswerPermission(RequestId, PermissionAnswer.AllowForSession(rule));
        }
    }

    [RelayCommand]
    private void Deny()
    {
        HintText = null;
        IsDenying = true;
    }

    [RelayCommand]
    private void DenyConfirm()
    {
        IsDenying = false;
        _sessions.AnswerPermission(RequestId, PermissionAnswer.Deny(string.IsNullOrWhiteSpace(DenyReason) ? null : DenyReason.Trim()));
    }

    [RelayCommand]
    private void DenyCancel() => IsDenying = false;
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

    private string? _path;
    private SentAnswers? _sent;

    public DecisionGroupViewModel(string workspaceId, ForgeHub hub, IFolderOpener folders, Localizer localizer, TimeProvider time)
    {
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
    internal void Update(HubState state, WorkspaceInfo workspace, IReadOnlyList<OpenView> open)
    {
        Home = new RepositoryHome(_hub, state.RepositoryPath);
        _path = workspace.Path;
        var draft = state.Drafts.GetValueOrDefault(workspace.Id);
        _sent = draft?.Sent;
        IsAnswerable = WorkspaceSessions.Find(state, workspace.Id) is not null;
        ReadOnlyText = IsAnswerable ? null : _localizer.Get("inbox.readOnly.text");
        var cards = open
            .Select(entry => Cards.FirstOrDefault(c => c.Shows(entry)) ?? new DecisionCardViewModel(workspace.Id, entry, _localizer, SetAnswer))
            .ToList();
        Collections.Sync(Cards, cards);
        foreach (var (card, entry) in cards.Zip(open))
        {
            var waitsFor = WorkspaceAttention.WaitsFor(entry, open);
            card.IsLocked = waitsFor is not null;
            card.LockedText = waitsFor is null ? null : _localizer.Format("wsSpec.locked", waitsFor);
            card.IsReadOnly = !IsAnswerable || card.IsLocked;
            card.Sync(draft?.Answers.GetValueOrDefault(card.Slug), _sent?.Answers.GetValueOrDefault(card.Slug));
        }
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
    /// otherwise the agent just did not get it. The 規格 tab's review says it the same way.
    /// </summary>
    internal static string FailureReason(RepositoryHome home, string workspaceId, Localizer localizer) =>
        home.State is { } state
        && WorkspaceSessions.Find(state, workspaceId) is { State: AgentSessionState.Failed, StdErrTail: { } tail }
        && tail.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) is { } line
            ? line
            : localizer.Get("inbox.send.noAnswer");

    /// <summary>One line per answered card in card order, as a send writes them (message-text).</summary>
    internal IReadOnlyList<string> AnswerLines() =>
    [
        .. Cards.Where(c => c.IsAnswered && !c.IsLocked).Select(c => c.Question.Length > 0
            ? _localizer.Format("inbox.send.line", c.Slug, c.Question, c.AnswerText)
            : _localizer.Format("inbox.send.lineNoQuestion", c.Slug, c.AnswerText)),
    ];

    /// <summary>The answers that count, by slug: what a send sends.</summary>
    internal Dictionary<string, CardAnswer> Answered() =>
        Cards.Where(c => c.IsAnswered && !c.IsLocked && c.Answer is not null).ToDictionary(c => c.Slug, c => c.Answer!, StringComparer.Ordinal);

    /// <summary>The answers that count and differ from the ones last sent: what 送出 review would send anew.</summary>
    internal int UnsentCount =>
        Answered().Count(a => _sent is null || !_sent.Answers.TryGetValue(a.Key, out var was) || was != a.Value);
}

/// <summary>One Open entry of a workspace: the question, its options (建議 on the recommended one), 其他, and 理由.</summary>
public sealed partial class DecisionCardViewModel : ObservableObject
{
    private readonly OpenView _entry;
    private readonly Action<string, CardAnswer> _answer;
    private readonly string _pickedLabel;
    private readonly string _waitingText;
    private readonly string _sentLabel;

    // True while the card shows the hub's draft: those changes are not new picks.
    private bool _syncing;

    public DecisionCardViewModel(string workspaceId, OpenView entry, Localizer localizer, Action<string, CardAnswer> answer)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(localizer);
        _entry = entry;
        _answer = answer;
        _pickedLabel = localizer.Get("inbox.card.picked");
        _waitingText = localizer.Get("inbox.card.waiting");
        _sentLabel = localizer.Get("inbox.card.sent");
        WorkspaceId = workspaceId;
        Slug = entry.Name;
        Question = entry.Question ?? string.Empty;
        var recommend = entry.Recommend?.Trim();
        var recommendText = localizer.Get("inbox.card.recommend");
        Options =
        [
            .. OptionTexts(entry).Select((text, index) => new CardOptionViewModel(
                index, text, string.Equals(text, recommend, StringComparison.Ordinal), recommendText,
                $"InboxCardOption-{workspaceId}-{entry.Name}-{index}", Pick)),
        ];
        OtherLabel = localizer.Get("inbox.card.other");
        OtherPlaceholder = localizer.Get("inbox.card.otherPlaceholder");
        WhyText = string.IsNullOrWhiteSpace(entry.Why) ? null : localizer.Format("inbox.card.why", entry.Why);
        HintText = Question.Length == 0 && Options.Count == 0 ? localizer.Get("inbox.card.unformatted") : null;
        _stateText = _waitingText;
    }

    public string WorkspaceId { get; }

    public string Slug { get; }

    /// <summary>"{workspace id}-{slug}": the suffix of the card's AutomationIds.</summary>
    public string Key => $"{WorkspaceId}-{Slug}";

    /// <summary>The radio group of the card's options and 其他.</summary>
    public string GroupName => $"InboxCard|{WorkspaceId}|{Slug}";

    public string Question { get; }

    /// <summary>What a screen reader reads for the card: the question, or the slug of an entry without one.</summary>
    public string AccessibleName => Question.Length > 0 ? Question : Slug;

    public IReadOnlyList<CardOptionViewModel> Options { get; }

    /// <summary>其他.</summary>
    public string OtherLabel { get; }

    public string OtherPlaceholder { get; }

    /// <summary>"理由：…", or null when the entry has no why.</summary>
    public string? WhyText { get; }

    /// <summary>
    /// The hint of an entry that came without question and options (unformatted-open-entry); null otherwise.
    /// </summary>
    public string? HintText { get; }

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

    /// <summary>The chip on the card: "等你決定", "已選，待送出", or "已送出" while its answer is the one last sent.</summary>
    [ObservableProperty]
    private string _stateText;

    /// <summary>True when the card has an option, or 其他 with text.</summary>
    [ObservableProperty]
    private bool _isAnswered;

    /// <summary>True while the card's answer is the one last sent (the chip reads 已送出).</summary>
    [ObservableProperty]
    private bool _isSent;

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

    /// <summary>Whether this card shows the entry as it is now (an edited question or option makes a new card).</summary>
    internal bool Shows(OpenView entry) =>
        string.Equals(entry.Name, _entry.Name, StringComparison.Ordinal)
        && string.Equals(entry.Question, _entry.Question, StringComparison.Ordinal)
        && string.Equals(entry.Recommend, _entry.Recommend, StringComparison.Ordinal)
        && string.Equals(entry.Why, _entry.Why, StringComparison.Ordinal)
        && OptionTexts(entry).SequenceEqual(OptionTexts(_entry), StringComparer.Ordinal);

    /// <summary>Shows the hub's draft answer of this card (null: nothing picked) and whether it is the one last sent.</summary>
    internal void Sync(CardAnswer? answer, CardAnswer? sent)
    {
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
            IsSent = IsAnswered && answer == sent;
            StateText = IsSent ? _sentLabel : PickedText ?? _waitingText;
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
            _answer(Slug, new CardAnswer(null, OtherText));
        }
    }

    partial void OnOtherTextChanged(string value)
    {
        if (IsOtherSelected && !_syncing && CanAnswer)
        {
            _answer(Slug, new CardAnswer(null, value));
        }
    }

    private void Pick(int index)
    {
        if (!_syncing && CanAnswer)
        {
            _answer(Slug, new CardAnswer(index, null));
        }
    }

    private bool CanAnswer => !IsReadOnly && !IsLocked;

    // open-card-rule: the options split at "|", in order.
    private static IEnumerable<string> OptionTexts(OpenView entry) =>
        entry.Options.SelectMany(o => o.Split('|')).Select(o => o.Trim()).Where(o => o.Length > 0);
}

/// <summary>One option of a decision card; checking it sets the card's draft answer.</summary>
public sealed partial class CardOptionViewModel(int index, string text, bool isRecommended, string recommendText, string automationId, Action<int> picked)
    : ObservableObject
{
    public int Index { get; } = index;

    public string Text { get; } = text;

    public bool IsRecommended { get; } = isRecommended;

    /// <summary>建議.</summary>
    public string RecommendText { get; } = recommendText;

    /// <summary>InboxCardOption-{workspace id}-{slug}-{index}.</summary>
    public string AutomationId { get; } = automationId;

    [ObservableProperty]
    private bool _isSelected;

    // A radio button that loses its check is not an answer: only a check picks.
    partial void OnIsSelectedChanged(bool value)
    {
        if (value)
        {
            picked(Index);
        }
    }
}
