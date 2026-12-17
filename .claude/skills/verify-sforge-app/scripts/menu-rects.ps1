# Dumps UIA rects (physical px) of every element in the popup windows of one process (the open context menu).
param([int]$ProcessId)
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Dpi { [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c); }
'@
[void][Dpi]::SetThreadDpiAwarenessContext([IntPtr]-4)
$A = [System.Windows.Automation.AutomationElement]
$cond = New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $ProcessId)
$tops = $A::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $cond)
$walker = [System.Windows.Automation.TreeWalker]::RawViewWalker
function Dump($e, $depth) {
    $c = $e.Current; $b = $c.BoundingRectangle
    '{0}{1} class={2} id={3} name="{4}" rect=({5:0.##},{6:0.##})-({7:0.##},{8:0.##})' -f ('  ' * $depth), $c.ControlType.ProgrammaticName, $c.ClassName, $c.AutomationId, $c.Name, $b.Left, $b.Top, $b.Right, $b.Bottom
    $ch = $walker.GetFirstChild($e)
    while ($ch) { Dump $ch ($depth + 1); $ch = $walker.GetNextSibling($ch) }
}
$menuCond = New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, [System.Windows.Automation.ControlType]::Menu)
foreach ($t in $tops) {
    $menus = $t.FindAll([System.Windows.Automation.TreeScope]::Descendants, $menuCond)
    "top-level: class=$($t.Current.ClassName) name=$($t.Current.Name) menus=$($menus.Count)"
    foreach ($m in $menus) { Dump $m 0 }
}
