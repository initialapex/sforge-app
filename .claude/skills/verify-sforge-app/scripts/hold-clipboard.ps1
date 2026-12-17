# Holds the Windows clipboard open for some seconds, so a write from another program fails (CLIPBRD_E_CANT_OPEN).
# It changes nothing on the clipboard. Prints HELD once it holds it, and RELEASED at the end.
param([int]$Seconds = 20)
Add-Type -Namespace Native -Name Clip -MemberDefinition @'
[DllImport("user32.dll", SetLastError = true)] public static extern bool OpenClipboard(IntPtr owner);
[DllImport("user32.dll", SetLastError = true)] public static extern bool CloseClipboard();
'@
for ($i = 0; $i -lt 50 -and -not ($held = [Native.Clip]::OpenClipboard([IntPtr]::Zero)); $i++) { Start-Sleep -Milliseconds 50 }
if (-not $held) { 'NOT HELD'; exit 1 }
try { 'HELD ' + (Get-Date -Format HH:mm:ss.fff); Start-Sleep -Seconds $Seconds }
finally { [void][Native.Clip]::CloseClipboard(); 'RELEASED ' + (Get-Date -Format HH:mm:ss.fff) }
