using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>
/// The one place for what waits for an answer (one-place-card): a card in the place of the status banner on 概要, one line
/// on the other tabs, which opens in place (card-other-tabs, line-expand). The item that it shows is never replaced while it
/// waits (card-never-replaced).
/// </summary>
public sealed partial class WaitCardViewModel : ObservableObject
{
    private readonly Localizer _localizer;

    public WaitCardViewModel(Localizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _localizer = localizer;
        WaitingText = localizer.Get("workspaces.state.waiting");
        MoreRoomText = localizer.Format("waitCard.more", 9);
        ExpandText = localizer.Get("waitCard.expand");
        CollapseText = localizer.Get("waitCard.collapse");
    }

    /// <summary>The developer asked for the card, with its line or from the chat: the focus goes where an answer starts (focus-map).</summary>
    public event EventHandler? FocusRequested;

    /// <summary>等你.</summary>
    public string WaitingText { get; }

    /// <summary>展開.</summary>
    public string ExpandText { get; }

    /// <summary>收起 (DetailWaitCardCollapseButton).</summary>
    public string CollapseText { get; }

    /// <summary>What <see cref="MoreText"/> takes at most, as a rule: its room stays free.</summary>
    public string MoreRoomText { get; }

    /// <summary><see cref="Item"/> as a list, so that each item gets controls of its own.</summary>
    public ObservableCollection<IWaitItem> Items { get; } = [];

    /// <summary>What the card shows; null when nothing waits for an answer here.</summary>
    public IWaitItem? Item => Items.FirstOrDefault();

    /// <summary>What was cancelled or came too late, until 關閉: above the card, and never counted as waiting (cancelled-card-place).</summary>
    public ObservableCollection<EndedCardViewModel> Ended { get; } = [];

    /// <summary>另有 N 件 (DetailWaitCardMoreText); null when nothing else waits.</summary>
    [ObservableProperty]
    private string? _moreText;

    /// <summary>What was sent last, on the card that came after it; null otherwise.</summary>
    [ObservableProperty]
    private SentLine? _sent;

    /// <summary>The countdown of the picked answer, for the line; null when none runs.</summary>
    [ObservableProperty]
    private CountdownViewModel? _countdown;

    /// <summary>True on 概要, where the card is always open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCardShown), nameof(IsLineShown))]
    private bool _isOnSummary = true;

    /// <summary>True while the developer has the card open on another tab.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCardShown), nameof(IsLineShown))]
    private bool _isOpened;

    /// <summary>False when there is neither something that waits nor something that ended.</summary>
    public bool HasContent => Item is not null || Ended.Count > 0;

    public bool IsCardShown => Item is not null && (IsOnSummary || IsOpened);

    public bool IsLineShown => Item is not null && !IsCardShown;

    partial void OnIsOnSummaryChanged(bool value)
    {
        IsOpened = false;
        FoldEnded();
    }

    /// <summary>DetailWaitLineButton: opens the card in place.</summary>
    [RelayCommand]
    private void Open() => RequestFocus();

    /// <summary>DetailWaitCardCollapseButton and Esc: back to the line; what was picked stays in the hub.</summary>
    [RelayCommand]
    private void Collapse() => IsOpened = false;

    internal void RequestFocus()
    {
        if (Item is not null)
        {
            IsOpened = !IsOnSummary;
            FocusRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Takes what waits from a new snapshot.</summary>
    /// <param name="waiting">What can be the card, most urgent first.</param>
    /// <param name="ended">The cancelled questions and refused permissions.</param>
    /// <param name="elsewhere">How many other things wait in the workspace, which another tab handles.</param>
    /// <param name="changed">The cards whose content moved by itself.</param>
    /// <param name="isOpening">The developer opened the page, so nothing arrives by itself.</param>
    internal void Update(
        IReadOnlyList<IWaitItem> waiting, IReadOnlyList<AgentPromptEnd> ended, int elsewhere, IReadOnlyCollection<object> changed, bool isOpening)
    {
        var item = Item is { } shown && waiting.Contains(shown) ? shown : waiting.FirstOrDefault();
        var ends = ended.Select(e => Ended.FirstOrDefault(c => ReferenceEquals(c.Card, e.Card)) ?? new EndedCardViewModel(e, _localizer)).ToList();
        if (!isOpening)
        {
            ArrivalClock.Mark(Cards(Ended, Item), Cards(ends, item), changed);
        }

        var others = waiting.Count - 1 + elsewhere;
        MoreText = item is not null && others > 0 ? _localizer.Format("waitCard.more", others) : null;
        Collections.Sync(Ended, ends);
        if (!ReferenceEquals(item, Item))
        {
            // The next one comes as a line on another tab (focus-map).
            IsOpened = false;
            Collections.Sync(Items, item is null ? [] : [item]);
            OnPropertyChanged(nameof(Item));
            OnPropertyChanged(nameof(IsCardShown));
            OnPropertyChanged(nameof(IsLineShown));
        }

        OnPropertyChanged(nameof(HasContent));
        FoldEnded();
    }

    internal void Clear()
    {
        Update([], [], 0, [], isOpening: true);
        Sent = null;
        Countdown = null;
    }

    private static List<object> Cards(IEnumerable<EndedCardViewModel> ended, IWaitItem? item) =>
        [.. ended.Select(e => e.Card), .. item is null ? Array.Empty<object>() : [item]];

    private void FoldEnded()
    {
        foreach (var card in Ended)
        {
            card.CanFold = Item is not null || !IsOnSummary;
        }
    }
}

/// <summary>"上一題已送出：…", or that the app answered, as parts one after the other; <paramref name="RequestId"/> ends its AutomationId.</summary>
public sealed record SentLine(string RequestId, IReadOnlyList<AnswerLine> Parts);

/// <summary>What the card can show: a prompt of the agent, or the Open entries of the spec.</summary>
public interface IWaitItem : IArriving
{
    /// <summary>What waits, in the card's title row and its line.</summary>
    string TitleText { get; }

    /// <summary>The key of what waits (<see cref="Core.Hub.WaitingMatter"/>): a click on its Windows notice finds the title by it.</summary>
    string Matter { get; }

    /// <summary>How long ago the agent asked; null when nobody knows.</summary>
    string? TimeText { get; }

    /// <summary>True for a risky command.</summary>
    bool IsWarning { get; }
}

/// <summary>A prompt that ended without the developer: its card and what its line says.</summary>
internal sealed record AgentPromptEnd(string RequestId, object Card, string Text);

/// <summary>
/// A cancelled question or a refused permission: the whole card on 概要 while nothing waits, else one line that unfolds
/// (cancelled-card-place, refused-card).
/// </summary>
public sealed partial class EndedCardViewModel : ObservableObject
{
    internal EndedCardViewModel(AgentPromptEnd ended, Localizer localizer)
    {
        RequestId = ended.RequestId;
        Card = ended.Card;
        Text = ended.Text;
        ShowText = localizer.Get("waitCard.expand");
        HideText = localizer.Get("waitCard.collapse");
    }

    public string RequestId { get; }

    public object Card { get; }

    public string Text { get; }

    public string ShowText { get; }

    public string HideText { get; }

    /// <summary>True while it is a line with a toggle (DetailCancelledToggle-&lt;r&gt;).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    private bool _canFold;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    private bool _isExpanded;

    public bool IsShown => IsExpanded || !CanFold;
}
