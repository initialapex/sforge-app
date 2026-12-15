using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Sforge.App.Core.Notes;
using Sforge.App.ViewModels;

namespace Sforge.App.Views.QuickNotes;

/// <summary>
/// The floating icon. A press that moves less than the system drag distance and is released is a click
/// (<see cref="Clicked"/>); a larger move drags the window, which is pulled back inside its work area on release
/// (<see cref="Dropped"/>). It never takes the focus, so the note box keeps it while the icon is clicked.
/// </summary>
public partial class FloatingNoteWindow : Window
{
    private readonly DispatcherTimer _flash = new() { Interval = TimeSpan.FromSeconds(1.2) };

    // The press: where it started (physical pixels) and where the window was; whether it became a drag.
    private (double X, double Y)? _pressedAt;
    private ScreenRect _startRect;
    private bool _dragging;
    private bool _dragged;

    public FloatingNoteWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => QuickNoteNative.MakeNoActivateToolWindow(Handle);
        _flash.Tick += (_, _) => EndFlash();
    }

    /// <summary>The icon was clicked: the note box opens or closes.</summary>
    public event EventHandler? Clicked;

    /// <summary>The icon was dropped at a new place, already inside its work area: the place to remember.</summary>
    public event EventHandler<ScreenRect>? Dropped;

    public IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();

    /// <summary>The icon's place on the desktop, physical pixels.</summary>
    public ScreenRect Rect => QuickNoteNative.WindowRect(Handle);

    /// <summary>The icon's size in physical pixels on its monitor.</summary>
    public double PhysicalSize => Width * QuickNoteNative.DpiScale(Handle);

    public void MoveTo(double x, double y) => QuickNoteNative.MoveWindow(Handle, x, y);

    /// <summary>Shows the green check for 1.2 s: a note was saved.</summary>
    public void FlashSaved()
    {
        NoteIcon.Visibility = Visibility.Collapsed;
        SavedIcon.Visibility = Visibility.Visible;
        if (DataContext is TrayViewModel tray)
        {
            AutomationProperties.SetName(FloatingButton, tray.FloatingSavedText);
        }

        _flash.Stop();
        _flash.Start();
    }

    private void EndFlash()
    {
        _flash.Stop();
        SavedIcon.Visibility = Visibility.Collapsed;
        NoteIcon.Visibility = Visibility.Visible;
        if (DataContext is TrayViewModel tray)
        {
            AutomationProperties.SetName(FloatingButton, tray.FloatingName);
        }
    }

    private void OnClick(object sender, RoutedEventArgs e)
    {
        // The release of a drag also clicks the button: that one is not a click.
        if (_dragged)
        {
            _dragged = false;
            return;
        }

        Clicked?.Invoke(this, EventArgs.Empty);
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        _pressedAt = QuickNoteNative.Cursor();
        _startRect = Rect;
        _dragging = false;
        _dragged = false;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressedAt is not { } start || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var (x, y) = QuickNoteNative.Cursor();
        var scale = QuickNoteNative.DpiScale(Handle);
        if (!_dragging
            && Math.Abs(x - start.X) < SystemParameters.MinimumHorizontalDragDistance * scale
            && Math.Abs(y - start.Y) < SystemParameters.MinimumVerticalDragDistance * scale)
        {
            return;
        }

        _dragging = true;
        MoveTo(_startRect.X + x - start.X, _startRect.Y + y - start.Y);
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        _pressedAt = null;
        if (!_dragging)
        {
            return;
        }

        _dragging = false;
        _dragged = true;
        var rect = Rect;
        var placed = FloatingPlacement.Clamp(rect, QuickNoteNative.WorkAreaOf(Handle));
        MoveTo(placed.X, placed.Y);
        Dropped?.Invoke(this, placed);

        // The button clicks on release only when the release is over it; reset the flag if it does not.
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => _dragged = false);
    }
}
