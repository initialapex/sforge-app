using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Localization;

namespace Sforge.App.ViewModels;

/// <summary>
/// The entry outside the main window: the tray icon with its count and menu. The window itself belongs to the View, which
/// acts on <see cref="OpenRequested"/>.
/// </summary>
public sealed partial class TrayViewModel : ObservableObject
{
    private readonly AppWindowViewModel _window;
    private readonly Localizer _localizer;
    private readonly WaitingCount? _count;

    /// <param name="waiting">The Windows notices, which two items of the menu change.</param>
    /// <param name="count">What waits, for the icon and its tooltip; null shows none.</param>
    public TrayViewModel(AppWindowViewModel window, Localizer localizer, WaitingNotices? waiting = null, WaitingCount? count = null)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _window = window;
        _localizer = localizer;
        Notices = waiting;
        _count = count;
        if (count is not null)
        {
            count.PropertyChanged += (_, e) => OnPropertyChanged(e.PropertyName);
        }
    }

    /// <summary>開啟 sforge: the main window shows.</summary>
    public event EventHandler? OpenRequested;

    /// <summary>暫停通知 and 通知只顯示工作區名稱 of the menu; null when not given.</summary>
    public WaitingNotices? Notices { get; }

    /// <summary>The number on the tray icon; null when nothing waits.</summary>
    public string? Badge => _count?.Badge;

    public string ToolTipText => _count?.ToolTipText ?? _localizer.Get("tray.tooltip");

    public string PauseNoticesText => _localizer.Get("tray.pauseNotices");

    public string NamesOnlyText => _localizer.Get("tray.namesOnly");

    public string OpenText => _localizer.Get("tray.open");

    public string ExitText => _localizer.Get("tray.exit");

    [RelayCommand]
    private void Open() => OpenRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>結束: ends the app, or asks first while agents work (tray.exit).</summary>
    [RelayCommand]
    private void Exit() => _window.ExitCommand.Execute(null);
}
