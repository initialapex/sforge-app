using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Sforge.App.Views.Tray;

/// <summary>The user32 calls about the window in front and the size of the tray icon.</summary>
internal static class WindowNative
{
    private const int SM_CXSMICON = 49;

    /// <summary>The window handle of a WPF window.</summary>
    public static IntPtr Handle(this Window window) => new WindowInteropHelper(window).EnsureHandle();

    public static IntPtr ForegroundWindow() => GetForegroundWindow();

    /// <summary>
    /// Brings the window to the front even when Windows' foreground lock would refuse it (the click came through UI
    /// Automation, or the input went to another program first): the call is made while attached to the input of the
    /// window that has the focus now.
    /// </summary>
    public static void ForceForeground(IntPtr hwnd)
    {
        var foreground = GetForegroundWindow();
        if (foreground == hwnd)
        {
            return;
        }

        var foregroundThread = GetWindowThreadProcessId(foreground, out _);
        var thisThread = GetCurrentThreadId();
        var attached = foregroundThread != 0 && foregroundThread != thisThread && AttachThreadInput(thisThread, foregroundThread, true);
        try
        {
            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);
        }
        finally
        {
            if (attached)
            {
                AttachThreadInput(thisThread, foregroundThread, false);
            }
        }
    }

    /// <summary>The side of a small icon, such as a tray icon, in physical pixels: 16 at 100 %, 32 at 200 %.</summary>
    public static int SmallIconPixels => GetSystemMetrics(SM_CXSMICON);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BringWindowToTop(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachThreadInput(uint attach, uint attachTo, [MarshalAs(UnmanagedType.Bool)] bool doAttach);
}
