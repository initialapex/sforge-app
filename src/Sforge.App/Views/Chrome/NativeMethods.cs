using System.Runtime.InteropServices;

namespace Sforge.App.Views.Chrome;

/// <summary>The few user32 calls the custom title bar needs.</summary>
internal static class NativeMethods
{
    public const int WM_WINDOWPOSCHANGED = 0x0047;
    public const int WM_NCHITTEST = 0x0084;
    public const int WM_NCMOUSEMOVE = 0x00A0;
    public const int WM_NCLBUTTONDOWN = 0x00A1;
    public const int WM_NCLBUTTONUP = 0x00A2;
    public const int WM_NCLBUTTONDBLCLK = 0x00A3;
    public const int WM_NCMOUSELEAVE = 0x02A2;

    public const int HTMAXBUTTON = 9;

    private const uint TME_LEAVE = 0x00000002;
    private const uint TME_NONCLIENT = 0x00000010;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int Size;
        public RECT Monitor;
        public RECT Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TRACKMOUSEEVENT
    {
        public int Size;
        public uint Flags;
        public IntPtr Track;
        public uint HoverTime;
    }

    /// <summary>The window's rect and the work area of the monitor it is on, in physical pixels.</summary>
    public static (ScreenRect Window, ScreenRect WorkArea) GetWindowAndWorkArea(IntPtr hwnd)
    {
        GetWindowRect(hwnd, out var window);
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        GetMonitorInfo(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST), ref info);
        return (ToScreenRect(window), ToScreenRect(info.Work));
    }

    public static double GetDpiScale(IntPtr hwnd) => GetDpiForWindow(hwnd) / 96.0;

    public static bool IsMaximized(IntPtr hwnd) => IsZoomed(hwnd);

    /// <summary>Asks Windows for WM_NCMOUSELEAVE when the mouse leaves the non-client area.</summary>
    public static void TrackNonClientLeave(IntPtr hwnd)
    {
        var track = new TRACKMOUSEEVENT { Size = Marshal.SizeOf<TRACKMOUSEEVENT>(), Flags = TME_LEAVE | TME_NONCLIENT, Track = hwnd };
        TrackMouseEvent(ref track);
    }

    private static ScreenRect ToScreenRect(RECT r) => new(r.Left, r.Top, r.Right, r.Bottom);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT track);
}
