<#
.SYNOPSIS
  Reads and changes the main window of the sforge-app instance started from -Exe, in physical pixels.

.DESCRIPTION
  What sforge ui cannot do for the title bar: ask the window which part of it a point is (WM_NCHITTEST), read
  the window state and rect against the monitor work area, and restore a minimized window.

  state                      State (Normal, Maximized, Minimized), window rect, work area, DPI scale.
  rect -Id <AutomationId>    Bounding rect of the element.
  hit  -Id <AutomationId>    WM_NCHITTEST at the element's center.
  hit  -Id <id> -Above       WM_NCHITTEST at the element's center x, on the work area's top row.
  hit  -Edge <name>          WM_NCHITTEST 2 px inside an edge of the window: top, left, bottomright, or a point
                             of the bar's empty space: barempty (between TopBarRepoButton and TopBarEnvironment, or
                             right of TitleBarAppName when those are hidden).
  hit  -Id <id> -Below <dip> WM_NCHITTEST that many DIPs below the element's bottom edge, at its center x.
  restore | maximize         ShowWindow SW_RESTORE / SW_MAXIMIZE.
  title                      The main window's title.

  Codes: 1 client, 2 caption, 9 maximize button, 10 left, 12 top, 17 bottom-right.
  Only the process whose path is -Exe is used, so the developer's own sforge-app is never touched.
#>
param(
    [Parameter(Mandatory, Position = 0)][ValidateSet('state', 'rect', 'hit', 'restore', 'maximize', 'title')][string]$Command,
    [Parameter(Mandatory)][string]$Exe,
    [string]$Id,
    [ValidateSet('top', 'left', 'bottomright', 'barempty')][string]$Edge,
    [switch]$Above,
    [double]$Below = 0
)

$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class SforgeWin {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public int dwFlags; }
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
  [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, int f);
  [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
  [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
  public static int Hit(IntPtr h, int x, int y) {
    return (int)SendMessage(h, 0x84, IntPtr.Zero, (IntPtr)(((y & 0xFFFF) << 16) | (x & 0xFFFF)));
  }
}
'@

# Physical pixels everywhere: per-monitor aware v2 (-4) for the process if it can still change, else the thread.
if (-not [SforgeWin]::SetProcessDpiAwarenessContext([IntPtr]-4)) { [void][SforgeWin]::SetThreadDpiAwarenessContext([IntPtr]-4) }

$full = (Resolve-Path $Exe).Path
$procs = @(Get-Process sforge-app -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $full })
if ($procs.Count -ne 1) { throw "Expected one sforge-app started from $full, found $($procs.Count)." }
$h = $procs[0].MainWindowHandle
if ($h -eq [IntPtr]::Zero) { throw 'The process has no main window.' }

function Get-WindowRect { $r = New-Object SforgeWin+RECT; [void][SforgeWin]::GetWindowRect($h, [ref]$r); $r }
function Get-WorkArea {
    $mi = New-Object SforgeWin+MONITORINFO; $mi.cbSize = 40
    [void][SforgeWin]::GetMonitorInfo([SforgeWin]::MonitorFromWindow($h, 2), [ref]$mi); $mi.rcWork
}
function Format-Rect($r) { "($($r.L),$($r.T))-($($r.R),$($r.B))" }
function Get-ElementRect([string]$automationId) {
    $root = [System.Windows.Automation.AutomationElement]::FromHandle($h)
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $automationId)
    $e = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    if ($null -eq $e) { throw "No element with AutomationId $automationId." }
    $b = $e.Current.BoundingRectangle
    [pscustomobject]@{ L = [int][math]::Round($b.Left); T = [int][math]::Round($b.Top); R = [int][math]::Round($b.Right); B = [int][math]::Round($b.Bottom) }
}
function Get-Scale { [SforgeWin]::GetDpiForWindow($h) / 96.0 }
function Write-Hit([string]$what, [int]$x, [int]$y) {
    $code = [SforgeWin]::Hit($h, $x, $y)
    $name = @{ 1 = 'client'; 2 = 'caption'; 9 = 'maxbutton'; 10 = 'left'; 11 = 'right'; 12 = 'top'; 13 = 'topleft'; 14 = 'topright'; 15 = 'bottom'; 16 = 'bottomleft'; 17 = 'bottomright' }[$code]
    "$what at ($x,$y) -> $code $name"
}

switch ($Command) {
    'state' {
        $state = if ([SforgeWin]::IsIconic($h)) { 'Minimized' } elseif ([SforgeWin]::IsZoomed($h)) { 'Maximized' } else { 'Normal' }
        "state=$state window=$(Format-Rect (Get-WindowRect)) work=$(Format-Rect (Get-WorkArea)) scale=$(Get-Scale)"
    }
    'rect' {
        if (-not $Id) { throw 'rect needs -Id.' }
        "$Id rect=$(Format-Rect (Get-ElementRect $Id)) work=$(Format-Rect (Get-WorkArea))"
    }
    'hit' {
        if ($Id) {
            $r = Get-ElementRect $Id
            $x = [int](($r.L + $r.R) / 2)
            if ($Above) { $y = (Get-WorkArea).T; Write-Hit "$Id (work area top row)" $x $y }
            elseif ($Below -gt 0) { $y = $r.B + [int]($Below * (Get-Scale)); Write-Hit "$Id (+$Below DIP below)" $x $y }
            else { Write-Hit $Id $x ([int](($r.T + $r.B) / 2)) }
        }
        elseif ($Edge) {
            $w = Get-WindowRect
            switch ($Edge) {
                'top' { Write-Hit 'top edge' ([int](($w.L + $w.R) / 2)) ($w.T + 2) }
                'left' { Write-Hit 'left edge' ($w.L + 2) ([int](($w.T + $w.B) / 2)) }
                'bottomright' { Write-Hit 'bottom-right corner' ($w.R - 2) ($w.B - 2) }
                'barempty' {
                    $app = Get-ElementRect 'TitleBarAppName'
                    $y = [int](($app.T + $app.B) / 2)
                    try { $left = (Get-ElementRect 'TopBarRepoButton').R; $right = (Get-ElementRect 'TopBarEnvironment').L }
                    catch { $left = $app.R; $right = (Get-ElementRect 'TitleBarMinimize').L }
                    Write-Hit 'bar empty space' ([int](($left + $right) / 2)) $y
                }
            }
        }
        else { throw 'hit needs -Id or -Edge.' }
    }
    'restore' { [void][SforgeWin]::ShowWindow($h, 9); 'restored' }
    'title' { $procs[0].Refresh(); "title=$($procs[0].MainWindowTitle)" }
    'maximize' { [void][SforgeWin]::ShowWindow($h, 3); 'maximized' }
}
