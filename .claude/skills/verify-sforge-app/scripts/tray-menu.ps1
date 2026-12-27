# Opens the tray menu of one running sforge-app and presses an item of it, for example TrayMenuExit (結束).
# It right-clicks each sforge icon of the notification area with the real mouse, for only the menu says whose it is;
# another sforge's menu is closed again with Esc. Prints the item, or exits with 1 when no menu is that process's.
#
#   powershell -NoProfile -File tray-menu.ps1 -ProcessId 1234 -Item TrayMenuExit
param([Parameter(Mandatory)][int]$ProcessId, [string]$Item = 'TrayMenuExit')
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class TrayMouse {
  [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int x, int y, uint data, IntPtr extra);
}
'@
# UI Automation gives physical pixels.
[void][TrayMouse]::SetThreadDpiAwarenessContext([IntPtr](-4))
$A = [System.Windows.Automation.AutomationElement]
$invoke = [System.Windows.Automation.InvokePattern]::Pattern

function Get-ById([string]$id) { New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, $id) }

function Get-SforgeIcons {
    foreach ($window in $A::RootElement.FindAll('Children', [System.Windows.Automation.Condition]::TrueCondition)) {
        if ($window.Current.ClassName -notmatch 'Tray|Overflow') { continue }
        $window.FindAll('Descendants', (Get-ById 'NotifyItemIcon')) |
            Where-Object { $_.Current.Name -match 'sforge' -and -not $_.Current.IsOffscreen }
    }
}

function Invoke-MenuItem {
    foreach ($icon in @(Get-SforgeIcons)) {
        $at = $icon.Current.BoundingRectangle
        [void][TrayMouse]::SetCursorPos([int]($at.X + $at.Width / 2), [int]($at.Y + $at.Height / 2))
        Start-Sleep -Milliseconds 200
        [TrayMouse]::mouse_event(0x8, 0, 0, 0, [IntPtr]::Zero)
        [TrayMouse]::mouse_event(0x10, 0, 0, 0, [IntPtr]::Zero)
        Start-Sleep 1
        $mine = New-Object System.Windows.Automation.AndCondition((Get-ById $Item),
            (New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $ProcessId)))
        $found = $A::RootElement.FindFirst('Descendants', $mine)
        if ($found) {
            "$Item $($found.Current.Name)"
            $found.GetCurrentPattern($invoke).Invoke()
            exit 0
        }
        [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
        Start-Sleep -Milliseconds 500
    }
}

Invoke-MenuItem

# The icon may be behind the arrow of the notification area, its first button.
$bar = $A::RootElement.FindFirst('Children', (New-Object System.Windows.Automation.PropertyCondition($A::ClassNameProperty, 'Shell_TrayWnd')))
$bar.FindFirst('Descendants', (Get-ById 'SystemTrayIcon')).GetCurrentPattern($invoke).Invoke()
Start-Sleep 1
Invoke-MenuItem
[Console]::Error.WriteLine("No sforge icon of the notification area belongs to process $ProcessId.")
exit 1
