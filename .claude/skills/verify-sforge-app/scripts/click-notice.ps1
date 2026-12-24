# Clicks the Windows notice whose text contains -Text, without the mouse; prints INVOKE or NOT FOUND (exit 1).
# Run it about 5 s after the notice showed: an earlier click can hit the notice while it still slides in.
# The notices are not children of the UI Automation root, so it goes through every CoreWindow and Xaml host by handle.
param([string]$Text, [int]$Tries = 15, [switch]$Dump)
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @'
using System; using System.Text; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class W {
  delegate bool CB(IntPtr h, IntPtr l);
  [DllImport("user32")] static extern bool EnumWindows(CB cb, IntPtr l);
  [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32", CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
  public static List<IntPtr> Find() {
    var r = new List<IntPtr>();
    IntPtr h = IntPtr.Zero;
    while ((h = FindWindowEx(IntPtr.Zero, h, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero) r.Add(h);
    EnumWindows((w, l) => { var s = new StringBuilder(200); GetClassName(w, s, 200); if (s.ToString().Contains("Xaml") || s.ToString().Contains("ControlCenter")) r.Add(w); return true; }, IntPtr.Zero);
    return r; } }
'@
$all = [System.Windows.Automation.Condition]::TrueCondition
for ($i = 0; $i -lt $Tries; $i++) {
  foreach ($h in [W]::Find()) {
    try { $w = [System.Windows.Automation.AutomationElement]::FromHandle($h) } catch { continue }
    if ($Dump -and $i -eq 0) { "WIN $h $($w.Current.ClassName) | $($w.Current.Name)" }
    foreach ($e in $w.FindAll('Descendants', $all)) {
      if ($e.Current.Name -like "*$Text*") {
        $p = $null
        if ($e.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$p)) {
          "INVOKE $($e.Current.ClassName) | $($e.Current.Name)"; $p.Invoke(); exit 0
        }
      }
    }
  }
  Start-Sleep -Milliseconds 250
}
"NOT FOUND"; exit 1
