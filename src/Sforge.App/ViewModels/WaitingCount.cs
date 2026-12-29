using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Sforge.App.Core.Hub;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>How many rows wait for the developer, for the tray and the taskbar: the number of NavWorkspaces in a group (count-always-shown decision).</summary>
public sealed class WaitingCount : ObservableObject
{
    // The largest number that the small icons can show.
    private const int LargestDigit = 9;

    private readonly ForgeHub _hub;
    private readonly AppWindowViewModel _window;
    private readonly WaitingNotices _notices;
    private readonly Localizer _localizer;
    private int _count;

    public WaitingCount(ForgeHub hub, AppWindowViewModel window, WaitingNotices notices, Localizer localizer)
    {
        ArgumentNullException.ThrowIfNull(hub);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(notices);
        _hub = hub;
        _window = window;
        _notices = notices;
        _localizer = localizer;
        hub.Changed += (_, e) =>
        {
            if (!e.IsConversationOnly)
            {
                Update();
            }
        };
        window.PropertyChanged += (_, e) => OnChanged(e, nameof(AppWindowViewModel.IsWorkOpen), Update);
        notices.PropertyChanged += (_, e) => OnChanged(e, nameof(WaitingNotices.IsPaused), () => OnPropertyChanged(nameof(ToolTipText)));
        Update();
    }

    public int Count
    {
        get => _count;
        private set
        {
            if (SetProperty(ref _count, value))
            {
                OnPropertyChanged(nameof(Badge));
                OnPropertyChanged(nameof(ToolTipText));
            }
        }
    }

    /// <summary>What the icons show: 1 to 9, "9+", or null when nothing waits.</summary>
    public string? Badge => Count switch
    {
        0 => null,
        > LargestDigit => LargestDigit + "+",
        _ => Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    /// <summary>The tray icon's tooltip.</summary>
    public string ToolTipText
    {
        get
        {
            var text = Count == 0 ? _localizer.Get("tray.tooltip") : _localizer.Format("tray.waiting", Count);
            return _notices.IsPaused ? _localizer.Format("tray.paused", text) : text;
        }
    }

    private static void OnChanged(PropertyChangedEventArgs e, string property, Action update)
    {
        if (e.PropertyName is null || e.PropertyName == property)
        {
            update();
        }
    }

    private void Update() => Count = _window.IsWorkOpen ? WorkRows.CountWaiting(_hub.State, _window.Group?.Folders) : 0;
}
