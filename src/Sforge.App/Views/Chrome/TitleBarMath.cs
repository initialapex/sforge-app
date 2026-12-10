using System.Windows;

namespace Sforge.App.Views.Chrome;

/// <summary>A rectangle on the screen in physical pixels, with Win32 RECT edges (right and bottom exclusive).</summary>
public readonly record struct ScreenRect(int Left, int Top, int Right, int Bottom);

/// <summary>The geometry of the custom title bar, kept free of window handles so it can be tested.</summary>
public static class TitleBarMath
{
    /// <summary>
    /// The margin, in DIPs, that keeps the content of a maximized window on the screen: how far the window spills
    /// past the monitor's work area on each side, divided by the DPI scale; never negative.
    /// </summary>
    public static Thickness MaximizedInset(ScreenRect window, ScreenRect workArea, double dpiScale) =>
        new(
            Spill(workArea.Left - window.Left, dpiScale),
            Spill(workArea.Top - window.Top, dpiScale),
            Spill(window.Right - workArea.Right, dpiScale),
            Spill(window.Bottom - workArea.Bottom, dpiScale));

    private static double Spill(int pixels, double dpiScale) => Math.Max(0, pixels) / dpiScale;
}
