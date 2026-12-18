<#
.SYNOPSIS
    Sends real keyboard input (SendInput) to whatever window has the focus: a chord, and/or text.

.DESCRIPTION
    For the cases that need the keyboard itself rather than UI Automation, such as the global hotkey Ctrl+Alt+N
    (quick-notes.app-flow), Enter in the note box, or Esc. Windows PowerShell 5.1.

.PARAMETER Keys
    One chord: modifiers and one key joined by '+', for example 'Ctrl+Alt+N', 'Enter', 'Esc', 'Shift+Enter', 'F5'.
    Modifiers: Ctrl, Alt, Shift, Win. Keys: a letter or digit, Enter, Esc, Tab, Space, Backspace, Delete, Up, Down,
    Left, Right, Home, End, PageUp, PageDown, F1-F12.

.PARAMETER Text
    Text to type, as Unicode characters (any language; it does not go through the keyboard layout or the IME).
    Typed before the chord when both are given.

.PARAMETER ProcessId
    Sends only when the foreground window belongs to this process (the app instance of this run); otherwise it
    sends nothing and fails, so keys never reach another program (or a locked screen). Give it for text, Enter,
    and Esc; leave it out for a global hotkey such as Ctrl+Alt+N, which Windows takes before any window sees it.

.PARAMETER DelayMs
    Pause before sending, in milliseconds (default 200), so a window that just opened has the focus.

.EXAMPLE
    powershell -NoProfile -File send-keys.ps1 -Keys Ctrl+Alt+N
    powershell -NoProfile -File send-keys.ps1 -ProcessId $pid -Text '問 amy release 日期' -Keys Enter
#>
param(
    [string]$Keys,
    [string]$Text,
    [int]$ProcessId,
    [int]$DelayMs = 200
)

$ErrorActionPreference = 'Stop'

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class SforgeSendKeys
{
    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT { public ushort Vk; public ushort Scan; public uint Flags; public uint Time; public IntPtr Extra; }

    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int X; public int Y; public uint Data; public uint Flags; public uint Time; public IntPtr Extra; }

    [StructLayout(LayoutKind.Explicit)]
    struct INPUTUNION { [FieldOffset(0)] public MOUSEINPUT Mouse; [FieldOffset(0)] public KEYBDINPUT Keyboard; }

    [StructLayout(LayoutKind.Sequential)]
    struct INPUT { public uint Type; public INPUTUNION U; }

    const uint INPUT_KEYBOARD = 1;
    const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
    const uint KEYEVENTF_KEYUP = 0x0002;
    const uint KEYEVENTF_UNICODE = 0x0004;

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    public static uint ForegroundProcess()
    {
        uint processId;
        GetWindowThreadProcessId(GetForegroundWindow(), out processId);
        return processId;
    }

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint count, INPUT[] inputs, int size);

    static INPUT Key(ushort vk, ushort scan, uint flags)
    {
        var input = new INPUT { Type = INPUT_KEYBOARD };
        input.U.Keyboard = new KEYBDINPUT { Vk = vk, Scan = scan, Flags = flags };
        return input;
    }

    static void Send(INPUT[] inputs)
    {
        if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT))) != inputs.Length)
        {
            throw new InvalidOperationException("SendInput was blocked (error " + Marshal.GetLastWin32Error() + ").");
        }
    }

    // Navigation keys (arrows, Home, End, Page Up/Down, Delete) are extended keys: without the flag Windows
    // reports them as the numeric keypad keys.
    static uint Extended(ushort vk)
    {
        return (vk >= 0x21 && vk <= 0x28) || vk == 0x2E ? KEYEVENTF_EXTENDEDKEY : 0u;
    }

    // Presses the modifiers in order, then the key, then releases all in reverse order.
    public static void Chord(ushort[] vks)
    {
        var inputs = new INPUT[vks.Length * 2];
        for (var i = 0; i < vks.Length; i++)
        {
            inputs[i] = Key(vks[i], 0, Extended(vks[i]));
            inputs[inputs.Length - 1 - i] = Key(vks[i], 0, Extended(vks[i]) | KEYEVENTF_KEYUP);
        }

        Send(inputs);
    }

    public static void Type(string text)
    {
        foreach (var c in text)
        {
            Send(new[] { Key(0, c, KEYEVENTF_UNICODE), Key(0, c, KEYEVENTF_UNICODE | KEYEVENTF_KEYUP) });
        }
    }
}
'@

# Virtual-key codes of the names the chord may use.
function Get-VirtualKey([string]$name) {
    $named = @{
        'ctrl' = 0x11; 'control' = 0x11; 'alt' = 0x12; 'shift' = 0x10; 'win' = 0x5B
        'enter' = 0x0D; 'return' = 0x0D; 'esc' = 0x1B; 'escape' = 0x1B; 'tab' = 0x09; 'space' = 0x20
        'backspace' = 0x08; 'delete' = 0x2E; 'up' = 0x26; 'down' = 0x28; 'left' = 0x25; 'right' = 0x27
        'home' = 0x24; 'end' = 0x23; 'pageup' = 0x21; 'pagedown' = 0x22
    }
    $key = $name.Trim().ToLowerInvariant()
    if ($named.ContainsKey($key)) { return [uint16]$named[$key] }
    if ($key -match '^f([1-9]|1[0-2])$') { return [uint16](0x6F + [int]$Matches[1]) }
    if ($key -match '^[a-z0-9]$') { return [uint16][char]$key.ToUpperInvariant() }
    throw "Unknown key '$name'."
}

if (-not $Keys -and -not $Text) { throw 'Give -Keys, -Text, or both.' }

Start-Sleep -Milliseconds $DelayMs
# A locked desktop has the lock screen in front: keys would go to its password box, so never send them.
$front = Get-Process -Id ([SforgeSendKeys]::ForegroundProcess()) -ErrorAction SilentlyContinue
if ($front -and $front.ProcessName -in @('LockApp', 'LogonUI')) {
    throw "The desktop is locked ($($front.ProcessName) is in front); nothing was sent. Ask the developer to unlock it."
}
if ($ProcessId -and [SforgeSendKeys]::ForegroundProcess() -ne $ProcessId) {
    throw "The foreground window belongs to process $([SforgeSendKeys]::ForegroundProcess()), not $ProcessId; nothing was sent."
}
if ($Text) { [SforgeSendKeys]::Type($Text) }
if ($Keys) { [SforgeSendKeys]::Chord([uint16[]]@($Keys -split '\+' | ForEach-Object { Get-VirtualKey $_ })) }
