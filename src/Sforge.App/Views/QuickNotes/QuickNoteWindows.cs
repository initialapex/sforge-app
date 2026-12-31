using System.ComponentModel;
using System.Windows;
using Sforge.App.Core.Notes;
using Sforge.App.ViewModels;
using Sforge.App.Views.Tray;

namespace Sforge.App.Views.QuickNotes;

/// <summary>
/// The windows of the quick notes outside the main window: the tray icon, the floating icon, the note box, and the
/// Ctrl+Alt+N hotkey. It places them, shows and hides them, and returns the focus after the box; the ViewModels
/// (<see cref="TrayViewModel"/>, <see cref="NoteBoxViewModel"/>) decide everything else.
/// </summary>
public sealed class QuickNoteWindows : IDisposable
{
    private const uint KeyN = 0x4E;

    private readonly TrayViewModel _tray;
    private readonly NoteBoxViewModel _box;
    private readonly Window _main;
    private readonly TrayIcon _trayIcon;
    private readonly FloatingNoteWindow _floating = new();
    private readonly NoteBoxWindow _noteBox = new();
    private readonly GlobalHotkey _hotkey = new();

    // The window that had the focus before the box opened; it gets it back when the box closes.
    private IntPtr _previous;

    public QuickNoteWindows(TrayViewModel tray, NoteBoxViewModel box, TrayIcon trayIcon, Window main)
    {
        _tray = tray;
        _box = box;
        _trayIcon = trayIcon;
        _main = main;
        _floating.DataContext = tray;
        _noteBox.DataContext = box;
        _trayIcon.DataContext = tray;
    }

    /// <summary>Shows the tray icon and the floating icon, and registers the hotkey (once, after the main window shows).</summary>
    public void Start()
    {
        _trayIcon.ForceCreate(enablesEfficiencyMode: false);

        _tray.OpenRequested += (_, _) => ShowMain();
        _tray.NewNoteRequested += (_, _) => OpenBox(nextToIcon: _floating.IsVisible);
        _tray.PropertyChanged += OnTrayChanged;
        _box.CloseRequested += (_, _) => CloseBox();
        _box.Saved += (_, _) => _floating.FlashSaved();
        _floating.Clicked += (_, _) => ToggleBox();
        _floating.Dropped += (_, place) => _tray.SaveFloatingPosition(place.X, place.Y);

        if (_tray.IsFloatingVisible)
        {
            ShowFloating();
        }

        _hotkey.Pressed += (_, _) => OpenBox(nextToIcon: IconOnMouseScreen());
        if (!_hotkey.Register(QuickNoteNative.MOD_CONTROL | QuickNoteNative.MOD_ALT, KeyN))
        {
            _tray.OnHotkeyTaken();
        }
    }

    /// <summary>Shows, restores, and activates the main window (tray click, 開啟 sforge, 結束 that asks).</summary>
    public static void ShowWindow(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        window.Show();
        if (window.WindowState == WindowState.Minimized)
        {
            SystemCommands.RestoreWindow(window);
        }

        QuickNoteNative.ForceForeground(window.Handle());
        window.Activate();
    }

    public void Dispose()
    {
        _hotkey.Dispose();

        // The count may still change while the app ends; the icon that is gone must not follow it.
        _trayIcon.DataContext = null;
        _trayIcon.Dispose();
    }

    private void ShowMain() => ShowWindow(_main);

    private void OnTrayChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(TrayViewModel.IsFloatingVisible))
        {
            return;
        }

        if (_tray.IsFloatingVisible)
        {
            ShowFloating();
        }
        else
        {
            _floating.Hide();
        }
    }

    // The icon at its remembered place if that is still on a screen, otherwise at the bottom right of the primary one.
    private void ShowFloating()
    {
        // Placed before it shows (the handle exists without showing), so it does not appear elsewhere first.
        var size = _floating.PhysicalSize;
        var remembered = _tray.FloatingPosition is { } at ? new ScreenRect(at.X, at.Y, size, size) : (ScreenRect?)null;
        var (all, primary) = QuickNoteNative.WorkAreas();
        var place = FloatingPlacement.Start(remembered, size, all, primary);
        _floating.MoveTo(place.X, place.Y);
        _floating.Show();
    }

    private void ToggleBox()
    {
        if (_noteBox.IsVisible)
        {
            _box.DismissCommand.Execute(null);
        }
        else
        {
            OpenBox(nextToIcon: true);
        }
    }

    // Opening while the box shows only focuses it.
    private void OpenBox(bool nextToIcon)
    {
        if (!_noteBox.IsVisible)
        {
            _previous = QuickNoteNative.ForegroundWindow();
            _noteBox.Show();
            Place(nextToIcon);
        }

        _noteBox.FocusText();
    }

    private void Place(bool nextToIcon)
    {
        var box = QuickNoteNative.WindowRect(_noteBox.Handle());
        if (nextToIcon && _floating.IsVisible)
        {
            var icon = _floating.Rect;
            var (x, y) = FloatingPlacement.NoteBox(icon, box.Width, box.Height, QuickNoteNative.WorkAreaOf(_floating.Handle));
            QuickNoteNative.MoveWindow(_noteBox.Handle(), x, y);
            return;
        }

        // Where the developer looks: centered on the mouse's screen, its top at a third of the work area's height.
        var (mouseX, mouseY) = QuickNoteNative.Cursor();
        var area = QuickNoteNative.WorkAreaAt(mouseX, mouseY);
        QuickNoteNative.MoveWindow(_noteBox.Handle(), area.X + ((area.Width - box.Width) / 2), area.Y + (area.Height / 3));
    }

    // The hotkey opens the box next to the icon only when the icon shows on the screen the mouse is on.
    private bool IconOnMouseScreen()
    {
        if (!_floating.IsVisible)
        {
            return false;
        }

        var (x, y) = QuickNoteNative.Cursor();
        return QuickNoteNative.WorkAreaAt(x, y) == QuickNoteNative.WorkAreaOf(_floating.Handle);
    }

    private void CloseBox()
    {
        if (!_noteBox.IsVisible)
        {
            return;
        }

        var hadFocus = _noteBox.IsActive;
        _noteBox.Hide();

        // A box closed by Enter or Esc gives the focus back; one closed by a click elsewhere leaves it there.
        if (hadFocus)
        {
            QuickNoteNative.RestoreForeground(_previous);
        }

        _previous = IntPtr.Zero;
    }
}

/// <summary>The window handle of a WPF window.</summary>
internal static class WindowHandles
{
    public static IntPtr Handle(this Window window) => new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
}
