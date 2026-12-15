using System.Windows.Interop;

namespace Sforge.App.Views.QuickNotes;

/// <summary>
/// One system-wide hotkey (RegisterHotKey) on a hidden message window. <see cref="Pressed"/> is raised on the UI
/// thread; Windows gives the process that receives the hotkey the right to bring its own window to the front.
/// </summary>
internal sealed class GlobalHotkey : IDisposable
{
    private const int Id = 0x5346; // "SF"

    private readonly HwndSource _window;
    private bool _registered;

    public GlobalHotkey()
    {
        // A message-only window (parent HWND_MESSAGE): no taskbar entry, never shown.
        _window = new HwndSource(new HwndSourceParameters("sforge-hotkey") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
        _window.AddHook(OnMessage);
    }

    public event EventHandler? Pressed;

    /// <summary>Registers the chord; false when another program already holds it.</summary>
    public bool Register(uint modifiers, uint key)
    {
        _registered = QuickNoteNative.RegisterHotKey(_window.Handle, Id, modifiers | QuickNoteNative.MOD_NOREPEAT, key);
        return _registered;
    }

    public void Dispose()
    {
        if (_registered)
        {
            QuickNoteNative.UnregisterHotKey(_window.Handle, Id);
            _registered = false;
        }

        _window.RemoveHook(OnMessage);
        _window.Dispose();
    }

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == QuickNoteNative.WM_HOTKEY && wParam.ToInt32() == Id)
        {
            handled = true;
            Pressed?.Invoke(this, EventArgs.Empty);
        }

        return IntPtr.Zero;
    }
}
