using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Sforge.App.Core.Localization;
using Sforge.App.Core.Notes;
using Sforge.App.Services;

namespace Sforge.App.ViewModels;

/// <summary>
/// The entries outside the main window: the tray icon with its count and menu, and the floating icon with its menu. Whether
/// the floating icon shows and where it is are kept in <see cref="QuickNoteSettingsFile"/>; the windows themselves
/// belong to the View, which acts on <see cref="OpenRequested"/> and <see cref="NewNoteRequested"/>.
/// </summary>
public sealed partial class TrayViewModel : ObservableObject
{
    /// <summary>The fixed hotkey of the note box (hotkey), as the menus show it.</summary>
    public const string HotkeyText = "Ctrl+Alt+N";

    private readonly AppWindowViewModel _window;
    private readonly QuickNoteSettingsFile _settings;
    private readonly ITrayNotices _notices;
    private readonly Localizer _localizer;
    private readonly WaitingCount? _count;

    /// <param name="waiting">The Windows notices, which two items of the menu change.</param>
    /// <param name="count">What waits, for the icon and its tooltip; null shows none.</param>
    public TrayViewModel(
        AppWindowViewModel window, QuickNoteSettingsFile settings, ITrayNotices notices, Localizer localizer, WaitingNotices? waiting = null, WaitingCount? count = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(localizer);
        _window = window;
        _settings = settings;
        _notices = notices;
        _localizer = localizer;
        Notices = waiting;
        _count = count;
        if (count is not null)
        {
            count.PropertyChanged += (_, e) => OnPropertyChanged(e.PropertyName);
        }

        var saved = settings.Load();
        _isFloatingVisible = saved.FloatingVisible;
        FloatingPosition = saved.FloatingX is { } x && saved.FloatingY is { } y ? (x, y) : null;
    }

    /// <summary>開啟 sforge: the main window shows.</summary>
    public event EventHandler? OpenRequested;

    /// <summary>快速筆記: the note box opens.</summary>
    public event EventHandler? NewNoteRequested;

    /// <summary>暫停通知 and 通知只顯示工作區名稱 of the menu; null when not given.</summary>
    public WaitingNotices? Notices { get; }

    /// <summary>The number on the tray icon; null when nothing waits.</summary>
    public string? Badge => _count?.Badge;

    public string ToolTipText => _count?.ToolTipText ?? _localizer.Get("tray.tooltip");

    public string PauseNoticesText => _localizer.Get("tray.pauseNotices");

    public string NamesOnlyText => _localizer.Get("tray.namesOnly");

    public string OpenText => _localizer.Get("tray.open");

    public string NewNoteText => _localizer.Get("tray.newNote");

    public string FloatingIconText => _localizer.Get("tray.floatingIcon");

    public string ExitText => _localizer.Get("tray.exit");

    public string FloatingName => _localizer.Get("floating.name");

    public string FloatingToolTip => _localizer.Get("floating.tooltip");

    public string FloatingSavedText => _localizer.Get("floating.saved");

    public string FloatingMenuNewNoteText => _localizer.Get("floating.menu.newNote");

    public string FloatingMenuOpenText => _localizer.Get("floating.menu.open");

    public string FloatingMenuHideText => _localizer.Get("floating.menu.hide");

    /// <summary>The floating icon's remembered top-left corner (physical pixels); null before it was ever moved.</summary>
    public (double X, double Y)? FloatingPosition { get; private set; }

    /// <summary>Whether the floating icon shows; the tray menu's check and the floating menu's 隱藏 change it.</summary>
    [ObservableProperty]
    private bool _isFloatingVisible;

    /// <summary>Remembers where the floating icon was dropped.</summary>
    public void SaveFloatingPosition(double x, double y)
    {
        FloatingPosition = (x, y);
        _settings.Save(_settings.Load() with { FloatingX = x, FloatingY = y });
    }

    /// <summary>Windows refused Ctrl+Alt+N: the tray says so (once per start).</summary>
    public void OnHotkeyTaken() => _notices.Show(_localizer.Get("tray.hotkeyTaken"));

    [RelayCommand]
    private void Open() => OpenRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void NewNote() => NewNoteRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void HideFloating() => IsFloatingVisible = false;

    /// <summary>結束: ends the app, or asks first while agents work (tray.exit).</summary>
    [RelayCommand]
    private void Exit() => _window.ExitCommand.Execute(null);

    // The first hide ever tells how to bring the icon back.
    partial void OnIsFloatingVisibleChanged(bool value)
    {
        var saved = _settings.Load();
        var first = !value && !saved.FloatingHiddenShown;
        _settings.Save(saved with { FloatingVisible = value, FloatingHiddenShown = saved.FloatingHiddenShown || first });
        if (first)
        {
            _notices.Show(_localizer.Get("tray.iconHidden"));
        }
    }
}
