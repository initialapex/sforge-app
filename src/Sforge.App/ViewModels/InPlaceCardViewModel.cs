using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;
using Sforge.App.Core.Review;

namespace Sforge.App.ViewModels;

/// <summary>
/// What an expanded row shows below itself: the card of what waits there, one matter at a time (row-with-several decision),
/// what the failed agent left, or the agent that stopped. What the developer handles here makes way for the next matter;
/// what was handled elsewhere stays until 到下一件 (handled-elsewhere decision).
/// </summary>
public sealed partial class InPlaceCardViewModel : ObservableObject
{
    private readonly WaitDesk _desk;
    private readonly Localizer _localizer;
    private readonly Action _changed;

    private InPlaceSource _source;
    private ManualChecksItem? _manual;
    private ManualChecksItem? _entered;
    private int? _comments;

    // The matter that shows, or that showed last: an item of the card, the failure, or the reply box.
    private object? _shown;

    // The developer did something here that ends the matter.
    private bool _hasActed;

    // The countdown of the question that shows ran at the last look: when it goes, the answer was sent.
    private bool _wasCounting;

    internal InPlaceCardViewModel(WaitDesk desk, InPlaceSource source, Action changed)
    {
        _desk = desk;
        _localizer = desk.Localizer;
        _source = source;
        _changed = changed;
        HandledNextLabel = _localizer.Get("inPlace.next");
        KeptLabel = _localizer.Get("inPlace.kept");
        Place = new WaitPlace(desk, changed, _ => { }) { Choose = Choose, Acted = isDone => _hasActed = isDone };
        Place.Open(new RepositoryHome(desk.Hub, source.Repository), source.Address.WorkspaceId, source.Address.SessionId);
        Update(source);
    }

    /// <summary>The card, the failure and the reply box, as on the detail page.</summary>
    public WaitPlace Place { get; }

    /// <summary>How the matter that showed ended without the developer here; null while it did not.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHandled))]
    private string? _handledText;

    /// <summary>What was typed for it and has no card of its own any more; null without any.</summary>
    [ObservableProperty]
    private string? _keptText;

    public bool IsHandled => HandledText is not null;

    /// <summary>到下一件.</summary>
    public string HandledNextLabel { get; }

    public string KeptLabel { get; }

    internal string Key => _source.Key;

    internal WaitAddress Address => _source.Address;

    internal InPlaceSource Source => _source;

    /// <summary>True when nothing of the row is left to handle here.</summary>
    internal bool IsDone => !IsHandled && _shown is null;

    /// <summary>What was sent last, for the row; null when what ended the matter sent nothing.</summary>
    internal string? SentText { get; private set; }

    /// <summary>到下一件: the next matter of the row comes, or the row collapses and the focus goes to the next one.</summary>
    [RelayCommand]
    private void HandledNext()
    {
        (HandledText, KeptText, SentText, _shown) = (null, null, null, null);
        _changed();
    }

    /// <summary>重新啟動 agent or 不用處理 of the row was pressed.</summary>
    internal void Act() => _hasActed = true;

    internal void Update(InPlaceSource source)
    {
        _source = source;
        var (row, state) = (source.Row, source.State);
        Place.Update(state, row, ManualOf(row), () => _comments ??= Comments(row, state));
        if (!IsHandled)
        {
            _shown = Shown;
            _wasCounting = Place.WaitCard.Countdown is not null;
        }
    }

    /// <summary>Takes back a 通過 that is not written yet; false without one.</summary>
    internal bool UndoPass()
    {
        if ((Place.WaitCard.Item as ManualChecksItem)?.Checks.Cards.FirstOrDefault(c => c.IsUndoShown) is not { } card)
        {
            return false;
        }

        card.UndoCommand.Execute(null);
        return true;
    }

    /// <summary>A text that was still written when the agent asked.</summary>
    internal void UpdateBackgrounds(HubState state) => Place.UpdateBackgrounds(state);

    /// <summary>
    /// Once the rows show: the manual cases stay on their version while they are in sight, and a pending 通過 is written when
    /// they go (manual-check-card). Both may change the hub.
    /// </summary>
    internal void Settle()
    {
        var item = Place.WaitCard.Item as ManualChecksItem;
        if (ReferenceEquals(item, _entered))
        {
            return;
        }

        var before = _entered;
        _entered = item;
        _ = before?.Checks.LeaveAsync();
        item?.Checks.Enter();
    }

    /// <summary>The row collapses, or its page goes.</summary>
    internal void Close()
    {
        Place.Release();
        var entered = _entered;
        _entered = null;
        Place.Close();
        _ = entered?.Checks.LeaveAsync();
    }

    private object? Shown => Place.WaitCard.Item ?? (object?)Place.Failure ?? Place.Paused;

    private ManualChecksItem? ManualOf(WorkRow row)
    {
        var waiting = row.Attention?.ManualCases ?? 0;
        if (_desk.Checks is not { } checks || row.WorkspaceId is not { } id || row.Attention is not { } attention
            || attention.Rule == AttentionRule.Failed || (waiting == 0 && !attention.HasUndeliveredChecks))
        {
            return _manual = null;
        }

        _manual ??= new ManualChecksItem(checks.For(_source.Repository, id), _localizer, _desk.Time);
        _manual.Update(waiting);
        return _manual;
    }

    // The line comments of the 規格 tab; nobody writes one while the list shows.
    private int Comments(WorkRow row, HubState state) =>
        _desk.Reviews is { } reviews && state.Workspaces.FirstOrDefault(w => w.Id == row.WorkspaceId) is { } workspace
            ? reviews.Load(workspace.Path).Comments.Count(c => c.State == CommentState.Draft)
            : 0;

    // The card asks for what it may show whenever it takes a snapshot. A matter that ended elsewhere leaves it empty.
    private IReadOnlyList<IWaitItem> Choose(IReadOnlyList<IWaitItem> waiting)
    {
        if (IsHandled)
        {
            return [];
        }

        // An answer that was picked here is on its way: 復原 is on the row (undo-and-focus decision).
        var state = _source.State;
        List<IWaitItem> left = [.. waiting.Where(i => i is not QuestionItemViewModel { IsAnsweredHere: true, Countdown: not null })];
        var isGone = _shown switch
        {
            null => false,
            IWaitItem item => !left.Contains(item),
            FailureOutputViewModel => Place.Failure is null,
            _ => Place.Paused is null,
        };
        if (!isGone)
        {
            return left;
        }

        if (IsOwnDoing(state))
        {
            SentText = SentTextOf(_shown!);
            _hasActed = false;
            return left;
        }

        HandledText = HandledTextOf(_shown!, state);
        KeptText = KeptTextOf(_shown!);
        return [];
    }

    private bool IsOwnDoing(HubState state) => _shown switch
    {
        // The answer came too late: the card stays above and says so.
        PermissionItemViewModel prompt => _hasActed && !prompt.IsRefused,
        QuestionItemViewModel question => (question.IsAnsweredHere || _wasCounting)
            && !Place.CancelledCards.Any(c => c.RequestId == question.RequestId) && Place.Receipt is not { ByApp: true },
        ManualChecksItem manual => manual.IsJudgedHere,
        _ => _hasActed,
    };

    private string HandledTextOf(object shown, HubState state)
    {
        if (shown is AgentCardViewModel prompt)
        {
            if (Place.CancelledCards.FirstOrDefault(c => c.RequestId == prompt.RequestId) is { } cancelled)
            {
                return cancelled.TitleText;
            }

            if (prompt is PermissionItemViewModel { IsRefused: true })
            {
                return prompt.KindText;
            }

            if (Place.Receipt is { } receipt && receipt.RequestId == prompt.RequestId)
            {
                return receipt.ByApp ? string.Join(" ", new[] { receipt.TitleText + _localizer.Get("inPlace.stop"), receipt.MergeText }.OfType<string>())
                    : _localizer.Format("inPlace.handledWith", string.Join(_localizer.Get("ask.headerSep"), receipt.Lines));
            }
        }

        return _localizer.Get("inPlace.handled");
    }

    // The cancelled questions keep theirs on a card of their own.
    private static string? KeptTextOf(object shown)
    {
        IEnumerable<string> texts = shown switch
        {
            PermissionItemViewModel prompt => [prompt.DenyReason],
            OpenAnswersViewModel open => open.Group.Cards.Select(c => c.OtherText),
            ManualChecksItem manual => manual.Checks.Cards.Where(c => !c.IsDecided).Select(c => c.Seen),
            PausedAgentViewModel paused => [paused.ReplyText],
            _ => [],
        };
        return string.Join(Environment.NewLine, texts.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim())) is { Length: > 0 } text ? text : null;
    }

    private string? SentTextOf(object shown)
    {
        var text = shown switch
        {
            PermissionItemViewModel prompt => prompt.AnsweredText,
            QuestionItemViewModel question => string.Join(_localizer.Get("ask.headerSep"), question.Cards.Select(c => c.AnswerText).OfType<string>()),
            OpenAnswersViewModel => string.Join(_localizer.Get("ask.headerSep"), Place.Receipt?.Lines ?? []),
            ManualChecksItem => string.Empty,
            PausedAgentViewModel paused => paused.SentText,
            _ => null,
        };
        return text is null ? null
            : text.Length == 0 ? _localizer.Get("inPlace.sent")
            : _localizer.Format("inPlace.sentText", text.ReplaceLineEndings(" "));
    }
}
