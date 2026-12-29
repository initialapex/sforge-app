using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Sforge.App.Tests.Fakes;

/// <summary>
/// Gives the keyboard back to the element that had it when Windows took it from the test, as another process that comes to
/// the front does at any moment. Focus that the app itself moves, clears or hides is left as the app has it.
/// </summary>
internal static class FocusKeeper
{
    [ThreadStatic]
    private static UIElement? _lost;

    [ModuleInitializer]
    internal static void Watch() =>
        EventManager.RegisterClassHandler(typeof(UIElement), Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnLost), handledEventsToo: true);

    /// <summary>To call before a test reads the focus or presses a key: the loss may not have been worked off yet.</summary>
    public static void GiveBack()
    {
        var lost = _lost;
        _lost = null;
        if (lost is { IsVisible: true } && Keyboard.FocusedElement is null && GetFocus() == IntPtr.Zero && !lost.Focus() && Window.GetWindow(lost) is { } window)
        {
            // A popup takes the focus only while its window has it.
            SetFocus(new WindowInteropHelper(window).Handle);
            lost.Focus();
        }
    }

    private static void OnLost(object sender, KeyboardFocusChangedEventArgs e)
    {
        // A window of this thread still has the focus of Windows when it was the app that gave it up.
        if (e.NewFocus is null && e.OldFocus is UIElement element && !ReferenceEquals(_lost, element) && GetFocus() == IntPtr.Zero)
        {
            _lost = element;
            element.Dispatcher.BeginInvoke(DispatcherPriority.Send, GiveBack);
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetFocus();

    [DllImport("user32.dll")]
    private static extern IntPtr SetFocus(IntPtr window);
}
