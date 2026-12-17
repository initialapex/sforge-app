# Helper: foreground check, bring-to-front, and PrintWindow capture of one process's main window.
param([string]$Action, [int]$ProcessId, [string]$Out)
Add-Type -ReferencedAssemblies System.Drawing @"
using System; using System.Runtime.InteropServices; using System.Drawing; using System.Drawing.Imaging;
public static class W {
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  public static bool Front(IntPtr h) {
    uint pid; uint fg = GetWindowThreadProcessId(GetForegroundWindow(), out pid);
    uint me = GetCurrentThreadId();
    AttachThreadInput(me, fg, true);
    BringWindowToTop(h); bool ok = SetForegroundWindow(h);
    AttachThreadInput(me, fg, false);
    return ok;
  }
  // Windows PowerShell 5.1 is not DPI-aware, so GetWindowRect would return logical coordinates and the
  // bitmap would hold only part of the window at scaling above 100%. Read physical pixels instead.
  static void UsePhysicalPixels() {
    try { if (SetThreadDpiAwarenessContext(new IntPtr(-4)) != IntPtr.Zero) return; } // per-monitor v2
    catch (EntryPointNotFoundException) { } // before Windows 10 1607
    SetProcessDPIAware();
  }
  public static string Capture(IntPtr h, string path) {
    UsePhysicalPixels();
    RECT r; GetWindowRect(h, out r);
    using (var bmp = new Bitmap(r.R - r.L, r.B - r.T)) {
      using (var g = Graphics.FromImage(bmp)) { IntPtr dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); }
      bmp.Save(path, ImageFormat.Png);
      return bmp.Width + "x" + bmp.Height;
    }
  }
}
"@
$h = (Get-Process -Id $ProcessId).MainWindowHandle
switch ($Action) {
  'check' { $fgw = [W]::GetForegroundWindow(); $p = 0; [void][W]::GetWindowThreadProcessId($fgw, [ref]$p); "foreground is mine: $($fgw -eq $h) (foreground process $p)" }
  'front' { "SetForegroundWindow: $([W]::Front($h))"; Start-Sleep -Milliseconds 300; "foreground is mine: $([W]::GetForegroundWindow() -eq $h)" }
  'capture' { $size = [W]::Capture($h, $Out); "PrintWindow capture of process $ProcessId ($size px) saved to $Out" }
}
