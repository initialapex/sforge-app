using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Bridge;
using Sforge.App.Core.Chat;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>What a figure on the stage does and how it looks (figure-states decision); the accepted mockup draws each.</summary>
[Flags]
public enum FigureLook
{
    None = 0,

    /// <summary>It does its work.</summary>
    Work = 1,

    /// <summary>It sits beside a terminal until its background command ends.</summary>
    Wait = 1 << 1,

    /// <summary>Nothing new for long: faded, and it does not move at all.</summary>
    Stale = 1 << 2,

    /// <summary>It waves at the developer.</summary>
    Need = 1 << 3,

    Idle = 1 << 4,

    /// <summary>The lead ended its turn by itself.</summary>
    Stopped = 1 << 5,

    /// <summary>The lead ended with an error: only its place is left.</summary>
    Gone = 1 << 6,

    /// <summary>A background command: a terminal without a figure.</summary>
    Command = 1 << 7,

    Sit = 1 << 8,
    Sleep = 1 << 9,

    /// <summary>With a cup of tea.</summary>
    Tea = 1 << 10,

    /// <summary>The eyes are shut.</summary>
    Shut = 1 << 11,
}

/// <summary>
/// One figure of the stage: <see cref="Id"/> is its agent's, <see cref="SpokenName"/> what a screen reader says, with what a
/// press does. <see cref="Chip"/> is the label of its state; <see cref="Sub"/> stands there without one.
/// </summary>
public sealed record StageFigureViewModel(string Id, string Name, FigureLook Look, string SpokenName)
{
    /// <summary>The name below the figure, where the longest role has no room for its whole <see cref="Name"/>.</summary>
    public string ShownName => Name == "software-architect-designer" ? "architect" : Name;

    /// <summary>How many seconds the bubble takes to type one letter of what the agent said.</summary>
    public const double LetterTime = .045;

    /// <summary>會議室 or 終端機; null for the app's own.</summary>
    public string? Source { get; init; }

    public string? Chip { get; init; }

    public string? Sub { get; init; }

    /// <summary>The last thing it said, or what it does now, in the bubble above it; null for none.</summary>
    public string? Speech { get; init; }

    /// <summary>True when <see cref="Speech"/> is what it does now.</summary>
    public bool IsAction { get; init; }

    /// <summary>The last thing it said, also while <see cref="Speech"/> is something else; null for nothing.</summary>
    public string? Said { get; init; }

    /// <summary>目前顯示 for the one whose conversation is open, the lead's without another; null otherwise.</summary>
    public string? CurrentText { get; init; }

    public bool IsCurrent => CurrentText is not null;

    /// <summary>True for the lead of a new task without a workspace: it stands beside the house that it builds.</summary>
    public bool IsBuilding { get; init; }
}

/// <summary>How much of the stage the height of the right side leaves room for (stage.low-window).</summary>
public enum StageRoom
{
    Full,

    /// <summary>A lower stage without bubbles.</summary>
    Low,
    None,
}

/// <summary>A row of the list of agents; it stays the same one while its agent is there, so the focus stays on it.</summary>
public sealed partial class StageRowViewModel(string id, StageRow row) : ObservableObject
{
    public string Id { get; } = id;

    [ObservableProperty]
    private StageRow _row = row;
}

/// <summary>
/// The block above 內容 and 對話 (shared-stage decision): the status sentence, the phases, what else runs, the stage with
/// the figures, the result of the last verification and the list of agents, of the workspace on the right.
/// </summary>
public sealed partial class StageViewModel : ObservableObject
{
    private readonly ForgeHub _hub;
    private readonly RightSide _right;
    private readonly WorkspaceDetailViewModel _detail;
    private readonly IChatPanel _chat;
    private readonly WaitDesk _waits;
    private readonly AppSettings _settings;
    private readonly Localizer _localizer;
    private readonly INotificationService _notifications;
    private readonly TimeProvider _time;
    private readonly TimeSpan _quietAfter;
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private readonly ITimer _timer;

    // The results that the developer looked at, in every workspace: an agent has an id of its own.
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StageRowViewModel> _rows = new(StringComparer.Ordinal);
    private readonly ActionHold _hold;
    private WaitAddress? _address;
    private string? _addressSubject;
    private StageSnapshot? _shown;

    internal StageViewModel(
        ForgeHub hub,
        RightSide right,
        WorkspaceDetailViewModel detail,
        IChatPanel chat,
        WaitDesk waits,
        AppSettings settings,
        Localizer localizer,
        INotificationService notifications,
        TimeProvider time,
        TimeSpan quietAfter,
        AgentActions actions)
    {
        (_hub, _right, _detail, _chat, _waits, _settings) = (hub, right, detail, chat, waits, settings);
        (_localizer, _notifications, _time, _quietAfter) = (localizer, notifications, time, quietAfter);
        _hold = new ActionHold(time);
        _isFolded = settings.LoadStageFolded();
        _timer = time.CreateTimer(_ => Post(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        PhasesLabel = localizer.Get("stage.phases");
        StageLabel = localizer.Get("stage.name");
        RunningText = localizer.Get("stage.state.run");
        ShowChatText = localizer.Get("stage.act.chat");
        MoreListText = localizer.Get("stage.more.list");
        Quiet = new QuietPanelViewModel(actions, localizer, notifications, ShowConversationOf, () =>
        {
            // The answer of the lead comes in its own conversation.
            if (_chat.AgentId is not null)
            {
                ShowConversationOf(AgentStage.LeadId);
            }
        });
        hub.Changed += (_, e) =>
        {
            // The words that a text grows by change nothing here: it is said when it is whole. They end a quiet time.
            if (e.Input is not ChatEventReceived { Event: TextDelta } || _shown is { HasQuiet: true })
            {
                Refresh();
            }
        };
        right.Changed += (_, _) => Refresh();
        chat.AgentChanged += (_, _) => Refresh();
        detail.PropertyChanged += OnDetailChanged;
    }

    /// <summary>True while the workspaces page is the page of the window; it sets it.</summary>
    public bool IsShown
    {
        get;
        set
        {
            field = value;
            Refresh();
        }
    }

    /// <summary>False while nothing, or a finished workshop, stands beside the list.</summary>
    [ObservableProperty]
    private bool _hasStatus;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLow))]
    private StageKind _kind;

    [ObservableProperty]
    private string _stateText = string.Empty;

    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>How long, or how many are quiet; null for nothing.</summary>
    [ObservableProperty]
    private string? _subText;

    /// <summary>The state, the sentence and its time as a screen reader says them.</summary>
    [ObservableProperty]
    private string _spokenText = string.Empty;

    /// <summary>The button that leads to what waits; null without one.</summary>
    [ObservableProperty]
    private string? _goText;

    /// <summary>Empty for a chat that gets no workspace.</summary>
    [ObservableProperty]
    private IReadOnlyList<StagePhase> _phases = [];

    /// <summary>What works behind a question; null when nothing does.</summary>
    [ObservableProperty]
    private StageAlso? _also;

    [ObservableProperty]
    private StageResult? _result;

    /// <summary>
    /// Whose agents these are. The figures of another workspace stand there at once; they do not walk in. A chat stays the same
    /// one when it gets its workspace (keep-lead-on-link decision).
    /// </summary>
    [ObservableProperty]
    private string? _subject;

    /// <summary>
    /// Every figure of the shown workspace, the lead first and then the agents in the order they started; the view leaves out
    /// those that have no room.
    /// </summary>
    [ObservableProperty]
    private IReadOnlyList<StageFigureViewModel> _figures = [];

    [ObservableProperty]
    private bool _isStageShown;

    /// <summary>收起小人 or 顯示小人; null while there is no stage to fold.</summary>
    [ObservableProperty]
    private string? _figuresText;

    /// <summary>"13 個 agent", or 收起清單 while the list is open; null for one agent or none.</summary>
    [ObservableProperty]
    private string? _agentsText;

    /// <summary><see cref="AgentsText"/> in full, with the 看 that a narrow window leaves out.</summary>
    [ObservableProperty]
    private string? _agentsName;

    /// <summary>True while the rows show: the developer opened the list, or several work and the stage is folded.</summary>
    [ObservableProperty]
    private bool _isListShown;

    public ObservableCollection<StageRowViewModel> RunningRows { get; } = [];

    public ObservableCollection<StageRowViewModel> EndedRows { get; } = [];

    /// <summary>"沒有在執行 11 個"; null without any.</summary>
    [ObservableProperty]
    private string? _endedTitle;

    /// <summary>What the height of the right side leaves room for; the view sets it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLow))]
    private StageRoom _room;

    /// <summary>True on the tabs that need the room, 規格 and 草圖 (dense-tabs decision).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLow))]
    private bool _isDense;

    /// <summary>True for the lower stage: in a low window, on a dense tab, and where only the lead shows that nothing goes on.</summary>
    public bool IsLow => Room == StageRoom.Low || IsDense || Kind is StageKind.Stopped or StageKind.Limit or StageKind.Crashed or StageKind.Closed;

    public string PhasesLabel { get; }

    public string StageLabel { get; }

    /// <summary>進行中 before what works behind a question.</summary>
    public string RunningText { get; }

    public string ShowChatText { get; }

    /// <summary>看清單 of the last place (status-more).</summary>
    public string MoreListText { get; }

    /// <summary>What the developer can do about a quiet agent (agent-actions).</summary>
    public QuietPanelViewModel Quiet { get; }

    private bool _isListOpen;
    private bool _isFolded;

    /// <summary>"還有 4 個" of the last place.</summary>
    public string MoreText(int count) => _localizer.Format("stage.more.count", count);

    // ---------- actions ----------

    /// <summary>status-figures: folds the stage, in every workspace and after a restart (fold-setting decision).</summary>
    [RelayCommand]
    private void ToggleFigures()
    {
        _isFolded = !_isFolded;
        _isListOpen = false;
        Arrange();
        try
        {
            _settings.SaveStageFolded(_isFolded);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It holds until the app ends.
            _notifications.Show(ex.Message);
        }
    }

    /// <summary>status-agents.</summary>
    [RelayCommand]
    private void ToggleList()
    {
        _isListOpen = !_isListOpen;
        Arrange();
    }

    /// <summary>status-more: the figures without a place are in the list.</summary>
    [RelayCommand]
    private void OpenList()
    {
        _isListOpen = true;
        Arrange();
    }

    /// <summary>A figure or a row of the list, by the id of its agent: what can be done when it is quiet, else its conversation.</summary>
    [RelayCommand]
    private void PressAgent(string id)
    {
        if (_chat.AgentId != id && _shown?.Agents.FirstOrDefault(a => a.Id == id) is { State: StageAgentState.Quiet } agent
            && StageSubject.Of(_hub.State, _address?.WorkspaceId, _address?.SessionId) is { } subject)
        {
            Quiet.Open(agent, subject, _time.GetUtcNow());
        }
        else
        {
            ShowConversationOf(id);
        }
    }

    /// <summary>The links that name an agent: its conversation, also of a quiet one.</summary>
    [RelayCommand]
    private void ShowAgent(string id) => ShowConversationOf(id);

    private void ShowConversationOf(string id)
    {
        if (Result?.AgentId == id)
        {
            _seen.Add(id);
        }

        _chat.ShowAgent(_address?.WorkspaceId, _address?.SessionId, id == AgentStage.LeadId ? null : id);
        Refresh();
    }

    /// <summary>The sentence of a lead that stopped: the end of its conversation, where it said why.</summary>
    [RelayCommand]
    private void ShowSaid() => ShowConversation(ChatFocus.End);

    /// <summary>status-go: to the card, the review, the check or the place in the conversation that waits.</summary>
    [RelayCommand]
    private async Task GoAsync()
    {
        if (_shown is not { } shown)
        {
            return;
        }

        switch (shown.Rule)
        {
            case AttentionRule.Prompt when IsDetailShown:
                _detail.WaitCard.RequestFocus();
                break;
            case AttentionRule.Prompt:
                ShowConversation(ChatFocus.Permission);
                break;
            case AttentionRule.Failed:
                ShowConversation(ChatFocus.End);
                break;
            case AttentionRule.Paused:
                await ContinueAsync().ConfigureAwait(true);
                break;
            case AttentionRule.VisitorWait:
                if (_address?.WorkspaceId is { } visited && shown.VisitorId is { } visitor)
                {
                    _chat.ShowVisitor(visited, visitor);
                }

                break;
            default:
                if (!IsDetailShown && _address?.WorkspaceId is { } id)
                {
                    _detail.Open(id);
                }

                _detail.GoTo(shown.Rule);
                break;
        }
    }

    private bool IsDetailShown => _right.Kind == RightSideKind.Content;

    // The usage limit reset: the lead goes on with what it was at.
    private async Task ContinueAsync()
    {
        if (_address?.WorkspaceId is not { } id)
        {
            return;
        }

        var home = RepositoryHome.Of(_hub);
        if (_waits.OtherAgentQuestion(home, id) is not null)
        {
            // The message box of the conversation asks before it sends beside another agent.
            ShowConversation(ChatFocus.End);
        }
        else if (await _waits.SendAsync(home, id, _localizer.Get("stage.continue")).ConfigureAwait(true) is { } error)
        {
            _notifications.Show(error);
        }
    }

    private void ShowConversation(ChatFocus focus)
    {
        if (_address is { WorkspaceId: { } id })
        {
            _chat.Show(id, focus);
        }
        else if (_address is { SessionId: { } session })
        {
            _chat.ShowSession(session, focus);
        }
    }

    // ---------- what shows ----------

    private void OnDetailChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WorkspaceDetailViewModel.SelectedTab))
        {
            Arrange();
        }
    }

    private void Post()
    {
        if (_context is null)
        {
            Refresh();
        }
        else
        {
            _context.Post(_ => Refresh(), null);
        }
    }

    private void Refresh()
    {
        if (!Equals(_address, _right.Address))
        {
            if (!IsLinked(_address, _right.Address))
            {
                _addressSubject = _right.Address?.WorkspaceId ?? _right.Address?.SessionId?.ToString();
                _hold.Keep([]);
            }

            _address = _right.Address;
            _isListOpen = false;
            Quiet.Close();
        }

        if (!IsShown)
        {
            Quiet.Close();
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return;
        }

        _shown = Read();
        _timer.Change(_shown?.NextChange is { } next ? LongWait.Step(next) : Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        if (_shown is { } shown)
        {
            (Kind, StateText, Text, SubText, GoText) = (shown.Kind, shown.StateText, shown.Text, shown.SubText, shown.GoText);
            SpokenText = string.Join(' ', new[] { shown.StateText, shown.Text, shown.SubText }.Where(t => !string.IsNullOrEmpty(t)));
            Phases = Same(Phases, shown.Phases);
            Also = shown.Also;
            Result = shown.Result;
            var isSame = _addressSubject == Subject;
            Subject = _addressSubject;

            // Those of another workspace are other figures, also when they look the same.
            Figures = isSame ? Same(Figures, shown.Figures) : shown.Figures;
        }

        // It did something, or it ended: there is nothing to decide any more.
        if (Quiet.IsOpen && _shown?.Agents.FirstOrDefault(a => a.Id == Quiet.AgentId) is not { State: StageAgentState.Quiet })
        {
            Quiet.Close();
        }

        Arrange();
        HasStatus = _shown is not null;
    }

    // The chat that showed has its workspace now.
    private bool IsLinked(WaitAddress? before, WaitAddress? now) =>
        before is { WorkspaceId: null, SessionId: { } chat } && now is { WorkspaceId: { } linked }
        && StateOf(now) is { } state && WorkspaceSessions.Find(state, linked)?.SessionId == chat;

    private HubState? StateOf(WaitAddress address) => address.Repository.Length == 0 ? _hub.State : _hub.State.In(address.Repository);

    // An unchanged list stays the same one, so nothing is built or drawn again.
    private static IReadOnlyList<T> Same<T>(IReadOnlyList<T> shown, IReadOnlyList<T> read) => shown.SequenceEqual(read) ? shown : read;

    private StageSnapshot? Read()
    {
        if (_right.IsFinished || _address is not { } address || StateOf(address) is not { } state)
        {
            return null;
        }

        return StageSubject.Of(state, address.WorkspaceId, address.SessionId) is { } subject
            ? new StageBuilder(_localizer, _time, subject.State, subject.Workspace, subject.HasWorkspace || subject.IsBuilding, _quietAfter, _seen, _chat.AgentId, _hold, subject.IsBuilding).Build()
            : null;
    }

    // Which parts show: the stage with the lead or once there was an agent (stage-from-start), lower on the tabs that need the
    // room (dense-tabs), not folded, and the list in its place while that is open.
    private void Arrange()
    {
        var agents = _shown?.Rows.Count ?? 0;
        IsDense = IsDetailShown && _detail.SelectedTab is DetailTab.Spec or DetailTab.Sketch;
        var hasStage = (agents > 0 || _shown is { Figures.Count: > 0 }) && Room != StageRoom.None;
        var isListOpen = _isListOpen && agents > 0;
        FiguresText = hasStage ? _localizer.Get(_isFolded ? "stage.figures.show" : "stage.figures.hide") : null;
        AgentsText = agents < 2 && !isListOpen ? null
            : isListOpen ? _localizer.Get("stage.list.hide")
            : _localizer.Format(_shown!.HasCommand ? "stage.list.items" : "stage.list.agents", agents);
        AgentsName = isListOpen || AgentsText is null ? AgentsText : _localizer.Get("stage.list.see") + AgentsText;
        IsStageShown = hasStage && !_isFolded && !isListOpen;
        var showsRunning = isListOpen || (hasStage && _isFolded && _shown is { Running: > 1, Kind: not StageKind.Need });
        ShowRows(showsRunning ? _shown!.Rows : [], isListOpen);
        IsListShown = showsRunning;
    }

    private void ShowRows(IReadOnlyList<(string Id, StageRow Row)> rows, bool showsEnded)
    {
        List<StageRowViewModel> running = [], ended = [];
        foreach (var (id, row) in rows)
        {
            if (!_rows.TryGetValue(id, out var shown))
            {
                _rows[id] = shown = new(id, row);
            }

            shown.Row = row;
            (row.IsRunning ? running : ended).Add(shown);
        }

        if (rows.Count == 0)
        {
            _rows.Clear();
        }

        Collections.Sync(RunningRows, running);
        Collections.Sync(EndedRows, showsEnded ? ended : []);
        EndedTitle = showsEnded && ended.Count > 0 ? _localizer.Format("stage.list.ended", ended.Count) : null;
    }

    partial void OnRoomChanged(StageRoom value) => Arrange();
}
