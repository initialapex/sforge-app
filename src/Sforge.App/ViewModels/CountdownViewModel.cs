using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Permissions;

namespace Sforge.App.ViewModels;

/// <summary>The countdown of a picked answer (undo-on-leave), as the card, the banner and a row show it.</summary>
/// <remarks>
/// It follows the hub by itself, so its texts run while nothing else changes. Once the countdown is over it lets go of the
/// hub and keeps what it said last; <see cref="Countdowns"/> makes a new one for the next.
/// </remarks>
public sealed partial class CountdownViewModel : ObservableObject
{
    private readonly QuestionDesk _desk;
    private readonly ForgeHub _hub;
    private readonly TimeProvider _time;
    private readonly Localizer _localizer;
    private readonly string _place;

    /// <param name="place">Names where it is shown, for <see cref="QuestionDesk.Hold"/>.</param>
    public CountdownViewModel(QuestionDesk desk, ForgeHub hub, TimeProvider time, Localizer localizer, string requestId, string place)
    {
        ArgumentNullException.ThrowIfNull(desk);
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(localizer);
        _desk = desk;
        _hub = hub;
        _time = time;
        _localizer = localizer;
        _place = place;
        RequestId = requestId;
        UndoLabel = localizer.Get("ask.undo");
        SendNowLabel = localizer.Get("ask.sendNow");
        IsRunning = true;
        hub.Changed += OnHubChanged;
        desk.Ticked += OnTicked;
        Update(hub.State);
    }

    public string RequestId { get; }

    /// <summary>復原.</summary>
    public string UndoLabel { get; }

    /// <summary>立即送出.</summary>
    public string SendNowLabel { get; }

    /// <summary>The picked option alone.</summary>
    [ObservableProperty]
    private string _answerText = string.Empty;

    /// <summary>"N 秒後送出：&lt;option&gt;", for the banner; <see cref="RemainingText"/> in front, so a long option does not push it out.</summary>
    [ObservableProperty]
    private string _bannerText = string.Empty;

    /// <summary>The longest that <see cref="BannerText"/> gets: the banner keeps room for it, so a hold does not change its height.</summary>
    [ObservableProperty]
    private string _bannerRoomText = string.Empty;

    /// <summary>"將送出：&lt;option&gt;".</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>"N 秒後送出", or "已暫停，移開後繼續 · 還剩 N 秒" while it is held.</summary>
    [ObservableProperty]
    private string _remainingText = string.Empty;

    /// <summary>What is left of the 5 seconds, from 1 to 0.</summary>
    [ObservableProperty]
    private double _fraction;

    [ObservableProperty]
    private bool _isHeld;

    /// <summary>False once it was sent, undone or withdrawn.</summary>
    [ObservableProperty]
    private bool _isRunning;

    /// <summary>The pointer or the focus is in the area of the countdown.</summary>
    public void Hold(bool held) => _desk.Hold(RequestId, _place, held);

    [RelayCommand]
    private void Undo() => _desk.Undo(RequestId);

    [RelayCommand]
    private void SendNow() => _desk.Send(RequestId);

    private void OnHubChanged(object? sender, HubChangedEventArgs e)
    {
        if (e.Changes.Any(c => c is QuestionDraftChanged changed && changed.RequestId == RequestId))
        {
            Update(e.State);
        }
    }

    private void OnTicked(object? sender, string requestId)
    {
        if (requestId == RequestId)
        {
            Update(_hub.State);
        }
    }

    private void Update(HubState state)
    {
        var draft = state.QuestionDrafts.GetValueOrDefault(RequestId);
        if (draft?.Countdown is not { } countdown || state.Permissions.FirstOrDefault(p => p.Ask.RequestId == RequestId)?.Ask.Questions is not { } questions)
        {
            IsRunning = false;
            _hub.Changed -= OnHubChanged;
            _desk.Ticked -= OnTicked;
            return;
        }

        var left = countdown.Remaining(_time.GetUtcNow());
        AnswerText = DecisionTexts.PickText(DecisionFormat.Of(questions[0]), draft.Picks[0], _localizer) ?? string.Empty;
        Text = _localizer.Format("ask.willSend", AnswerText);
        RemainingText = _localizer.Format(countdown.IsHeld ? "ask.held" : "ask.sendsIn", (int)Math.Ceiling(left.TotalSeconds));
        BannerText = _localizer.Format("ask.bannerCountdown", RemainingText, AnswerText);
        BannerRoomText = _localizer.Format(
            "ask.bannerCountdown", _localizer.Format("ask.held", (int)QuestionDesk.Delay.TotalSeconds), AnswerText);
        Fraction = left / QuestionDesk.Delay;
        IsHeld = countdown.IsHeld;
    }
}

/// <summary>
/// The countdowns that one screen shows, one per prompt: the same object stays while its countdown runs, also when the
/// screen derives its rows again.
/// </summary>
internal sealed class Countdowns(QuestionDesk desk, ForgeHub hub, TimeProvider time, Localizer localizer)
{
    private readonly Dictionary<string, CountdownViewModel> _shown = new(StringComparer.Ordinal);

    /// <summary>The countdown of the prompt at <paramref name="place"/>; null when none runs.</summary>
    public CountdownViewModel? Of(HubState state, string requestId, string place)
    {
        if (state.QuestionDrafts.GetValueOrDefault(requestId)?.Countdown is null)
        {
            _shown.Remove(requestId);
            return null;
        }

        if (!_shown.TryGetValue(requestId, out var shown) || !shown.IsRunning)
        {
            _shown[requestId] = shown = new CountdownViewModel(desk, hub, time, localizer, requestId, place);
        }

        return shown;
    }

    /// <summary>
    /// The screen goes out of sight: the pointer is on none of its countdowns any more. Each one let go changes the hub, so
    /// this is not for a handler of its changes.
    /// </summary>
    public void Release()
    {
        foreach (var shown in _shown.Values.ToList())
        {
            shown.Hold(false);
        }
    }
}
