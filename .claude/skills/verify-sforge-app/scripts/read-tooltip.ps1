# Puts the real mouse on an element of a running sforge-app and prints the tooltip that shows, for example of a row of
# the workspace list. Bring the window to the front first (window.ps1). Exit code 1: no element or no tooltip.
#
#   powershell -NoProfile -File read-tooltip.ps1 -ProcessId 1234 -Id WorkspaceRow-<id>
param([Parameter(Mandatory)][int]$ProcessId, [Parameter(Mandatory)][string]$Id)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class TipMouse {
  [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
}
'@
# UI Automation gives physical pixels.
[void][TipMouse]::SetThreadDpiAwarenessContext([IntPtr](-4))
$A = [System.Windows.Automation.AutomationElement]

function Find([System.Windows.Automation.AutomationProperty]$property, $value) {
    $A::RootElement.FindFirst('Descendants', (New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $ProcessId)),
        (New-Object System.Windows.Automation.PropertyCondition($property, $value)))))
}

$element = Find $A::AutomationIdProperty $Id
if (-not $element) { [Console]::Error.WriteLine("No element $Id."); exit 1 }
$at = $element.Current.BoundingRectangle
# Two moves: a tooltip opens on a move inside the element.
$x = [int]($at.X + [Math]::Min($at.Width / 2, 60)); $y = [int]($at.Y + [Math]::Min($at.Height / 2, 24))
[void][TipMouse]::SetCursorPos($x - 4, $y)
Start-Sleep -Milliseconds 200
[void][TipMouse]::SetCursorPos($x, $y)
for ($i = 0; $i -lt 20; $i++) {
    Start-Sleep -Milliseconds 200
    $tip = Find $A::ControlTypeProperty ([System.Windows.Automation.ControlType]::ToolTip)
    if ($tip) { $tip.Current.Name; exit 0 }
}
[Console]::Error.WriteLine("No tooltip on $Id.")
exit 1
