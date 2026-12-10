using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Shell;

namespace Sforge.App.Views.Chrome;

/// <summary>
/// The window side of the custom title bar: the maximize button reports itself to Windows as HTMAXBUTTON so
/// Windows 11 shows Snap Layouts on it, its hover and pressed looks follow the non-client mouse messages, and a
/// maximized window gets the inset that keeps its content on the screen.
/// </summary>
public sealed class TitleBarChrome
{
    /// <summary>The mouse is over the maximize button (it gets no WPF mouse input once Windows owns it).</summary>
    public static readonly DependencyProperty IsHoveredProperty =
        DependencyProperty.RegisterAttached("IsHovered", typeof(bool), typeof(TitleBarChrome), new PropertyMetadata(false));

    /// <summary>The left button went down on the maximize button and has not been released or moved off it.</summary>
    public static readonly DependencyProperty IsPressedProperty =
        DependencyProperty.RegisterAttached("IsPressed", typeof(bool), typeof(TitleBarChrome), new PropertyMetadata(false));

    private readonly Window _window;
    private readonly FrameworkElement _bar;
    private readonly Button _maximize;
    private readonly FrameworkElement _content;
    private IntPtr _hwnd;
    private bool _trackingLeave;

    private TitleBarChrome(Window window, FrameworkElement bar, Button maximize, FrameworkElement content)
    {
        _window = window;
        _bar = bar;
        _maximize = maximize;
        _content = content;
    }

    public static bool GetIsHovered(DependencyObject element) => (bool)element.GetValue(IsHoveredProperty);

    public static void SetIsHovered(DependencyObject element, bool value) => element.SetValue(IsHoveredProperty, value);

    public static bool GetIsPressed(DependencyObject element) => (bool)element.GetValue(IsPressedProperty);

    public static void SetIsPressed(DependencyObject element, bool value) => element.SetValue(IsPressedProperty, value);

    /// <summary>
    /// Hooks the window once its handle exists. <paramref name="bar"/> is the title bar (its Height is the caption
    /// height), <paramref name="content"/> the root element that gets the maximized inset. Call it after
    /// InitializeComponent, so the hook runs before the one WindowChrome adds and can answer WM_NCHITTEST first.
    /// </summary>
    public static void Attach(Window window, FrameworkElement bar, Button maximize, FrameworkElement content)
    {
        var chrome = new TitleBarChrome(window, bar, maximize, content);
        window.SourceInitialized += (_, _) =>
        {
            chrome._hwnd = new WindowInteropHelper(window).Handle;
            HwndSource.FromHwnd(chrome._hwnd).AddHook(chrome.Hook);
            chrome.UpdateInset();
        };
    }

    public static void ToggleMaximize(Window window)
    {
        if (window.WindowState == WindowState.Maximized)
        {
            SystemCommands.RestoreWindow(window);
        }
        else
        {
            SystemCommands.MaximizeWindow(window);
        }
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case NativeMethods.WM_NCHITTEST when IsOverMaximize(lParam):
                handled = true;
                return NativeMethods.HTMAXBUTTON;

            case NativeMethods.WM_NCMOUSEMOVE:
                SetHovered((int)wParam == NativeMethods.HTMAXBUTTON);
                break;

            case NativeMethods.WM_NCMOUSELEAVE:
                _trackingLeave = false;
                SetHovered(false);
                break;

            case NativeMethods.WM_NCLBUTTONDOWN when (int)wParam == NativeMethods.HTMAXBUTTON:
                // Handled, so Windows neither draws its own button nor maximizes on the press.
                SetIsPressed(_maximize, true);
                handled = true;
                return IntPtr.Zero;

            case NativeMethods.WM_NCLBUTTONDBLCLK when (int)wParam == NativeMethods.HTMAXBUTTON:
                handled = true;
                return IntPtr.Zero;

            case NativeMethods.WM_NCLBUTTONUP when (int)wParam == NativeMethods.HTMAXBUTTON:
                if (GetIsPressed(_maximize))
                {
                    SetIsPressed(_maximize, false);
                    ToggleMaximize(_window);
                }

                handled = true;
                return IntPtr.Zero;

            case NativeMethods.WM_WINDOWPOSCHANGED:
                // Covers maximize, restore, moves between monitors, and DPI changes.
                UpdateInset();
                break;
        }

        return IntPtr.Zero;
    }

    private bool IsOverMaximize(IntPtr lParam)
    {
        if (!_maximize.IsVisible)
        {
            return false;
        }

        // Physical screen pixels as two signed 16-bit values.
        long value = lParam.ToInt64();
        var screen = new Point(unchecked((short)value), unchecked((short)(value >> 16)));
        var point = _maximize.PointFromScreen(screen);
        return point.X >= 0 && point.Y >= 0 && point.X < _maximize.ActualWidth && point.Y < _maximize.ActualHeight;
    }

    private void SetHovered(bool hovered)
    {
        if (hovered && !_trackingLeave)
        {
            NativeMethods.TrackNonClientLeave(_hwnd);
            _trackingLeave = true;
        }

        SetIsHovered(_maximize, hovered);
        if (!hovered)
        {
            // Released somewhere else: no click.
            SetIsPressed(_maximize, false);
        }
    }

    private void UpdateInset()
    {
        if (WindowChrome.GetWindowChrome(_window) is not { } chrome)
        {
            return;
        }

        bool maximized = NativeMethods.IsMaximized(_hwnd);
        var inset = new Thickness(0);
        if (maximized)
        {
            var (window, workArea) = NativeMethods.GetWindowAndWorkArea(_hwnd);
            inset = TitleBarMath.MaximizedInset(window, workArea, NativeMethods.GetDpiScale(_hwnd));
        }

        _content.Margin = inset;

        // WindowChrome's caption starts below the top resize border; a maximized window cannot be resized, so the
        // border goes and the caption covers the spill above the screen plus the bar.
        var resize = maximized ? new Thickness(0) : SystemParameters.WindowResizeBorderThickness;
        chrome.ResizeBorderThickness = resize;
        chrome.CaptionHeight = Math.Max(0, inset.Top + _bar.Height - resize.Top);
    }
}
