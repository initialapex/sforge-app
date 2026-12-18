<#
.SYNOPSIS
    Drags the real mouse (SendInput) inside one element of the app, found by its AutomationId.

.DESCRIPTION
    For the cases that need a mouse drag rather than UI Automation, such as drawing a box or a stroke on the
    sketch canvas (sketch.draw-box). sforge ui has no drag. The points are offsets from the element's top-left
    corner in device-independent pixels (WPF units); the script scales them by the window's DPI. Windows
    PowerShell 5.1.

.PARAMETER ProcessId
    The app instance of this run. The script drags only when the foreground window belongs to it; otherwise it
    sends nothing and fails, so the mouse never acts on another program (or a locked screen).

.PARAMETER Id
    The AutomationId of the element to drag in, for example SketchCanvas.

.PARAMETER Path
    Two or more points "x,y" in element DIPs, separated by ';': press at the first, move through the others,
    release at the last. A box is two points; a pen stroke is several. One string, so that -File passes it whole.

.PARAMETER StepMs
    Pause between the moves, in milliseconds (default 30), so the app sees every move.

.EXAMPLE
    powershell -NoProfile -File mouse-drag.ps1 -ProcessId $appPid -Id SketchCanvas -Path '100,100;300,180'
#>
param(
    [Parameter(Mandatory)][int]$ProcessId,
    [Parameter(Mandatory)][string]$Id,
    [Parameter(Mandatory)][string]$Path,
    [int]$StepMs = 30
)

$ErrorActionPreference = 'Stop'
$pathPoints = $Path.Split(';', [StringSplitOptions]::RemoveEmptyEntries)
if ($pathPoints.Count -lt 2) { throw 'Path needs at least two points.' }

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class SforgeMouseDrag
{
    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int X; public int Y; public uint Data; public uint Flags; public uint Time; public IntPtr Extra; }

    [StructLayout(LayoutKind.Sequential)]
    // MOUSEINPUT is the largest member of the INPUT union, so this layout has the native size (40 bytes on x64).
    struct INPUT { public uint Type; public MOUSEINPUT Mouse; }

    const uint INPUT_MOUSE = 0;
    const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    const uint MOUSEEVENTF_LEFTUP = 0x0004;

    [DllImport("user32.dll")] static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    public static void Button(bool down)
    {
        var input = new INPUT { Type = INPUT_MOUSE, Mouse = new MOUSEINPUT { Flags = down ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP } };
        if (SendInput(1, new[] { input }, Marshal.SizeOf(typeof(INPUT))) != 1)
            throw new InvalidOperationException("SendInput failed: " + Marshal.GetLastWin32Error());
    }
}
'@

# Physical pixels everywhere: UI Automation rectangles and SetCursorPos then agree (per-monitor aware v2 = -4).
[void][SforgeMouseDrag]::SetProcessDpiAwarenessContext([IntPtr]::new(-4))

$foreground = [SforgeMouseDrag]::GetForegroundWindow()
$owner = 0
[void][SforgeMouseDrag]::GetWindowThreadProcessId($foreground, [ref]$owner)
if ($owner -ne $ProcessId) { throw "The foreground window belongs to process $owner, not $ProcessId; nothing was sent." }

$condition = [System.Windows.Automation.PropertyCondition]::new(
    [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id)
$window = [System.Windows.Automation.AutomationElement]::FromHandle($foreground)
$element = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
if ($null -eq $element) { throw "No element '$Id' in the foreground window." }

$rect = $element.Current.BoundingRectangle
$scale = [SforgeMouseDrag]::GetDpiForWindow($foreground) / 96.0
$points = foreach ($p in $pathPoints) {
    $xy = $p.Split(',')
    [pscustomobject]@{
        X = [int][math]::Round($rect.X + [double]$xy[0] * $scale)
        Y = [int][math]::Round($rect.Y + [double]$xy[1] * $scale)
    }
}

[void][SforgeMouseDrag]::SetCursorPos($points[0].X, $points[0].Y)
Start-Sleep -Milliseconds $StepMs
[SforgeMouseDrag]::Button($true)
for ($i = 1; $i -lt $points.Count; $i++) {
    # Move in small steps so drag thresholds and pen strokes see a real path, not one jump.
    $a = $points[$i - 1]; $b = $points[$i]
    for ($s = 1; $s -le 8; $s++) {
        Start-Sleep -Milliseconds $StepMs
        [void][SforgeMouseDrag]::SetCursorPos([int]($a.X + ($b.X - $a.X) * $s / 8), [int]($a.Y + ($b.Y - $a.Y) * $s / 8))
    }
}
Start-Sleep -Milliseconds $StepMs
[SforgeMouseDrag]::Button($false)
"dragged in $Id through $($points.Count) points (scale $scale)"
