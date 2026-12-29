<#
.SYNOPSIS
    Counts the `sforge list` runs that one sforge-app process starts, per minute.

.DESCRIPTION
    Looks every 150 ms for child processes `sforge.exe ... list ...` of the app; one run takes about 0.7 s, so none is missed.
    -Minimize puts the app in the background first (SW_MINIMIZE). It prints whether the app was in front at any look, the
    start of each run in seconds, and the runs of each minute.

.EXAMPLE
    powershell -NoProfile -File .claude\skills\verify-sforge-app\scripts\count-lists.ps1 -ProcessId 1234 -Minutes 3 -Minimize
#>
param(
    [Parameter(Mandatory = $true)][int]$ProcessId,
    [int]$Minutes = 3,
    [switch]$Minimize
)

$ErrorActionPreference = 'Stop'
Add-Type -Namespace CountLists -Name Native -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool ShowWindow(System.IntPtr window, int command);
[DllImport("user32.dll")] public static extern System.IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(System.IntPtr window, out uint processId);
'@

if ($Minimize) {
    [void][CountLists.Native]::ShowWindow((Get-Process -Id $ProcessId).MainWindowHandle, 6)
    # The window's own refresh on activation, and what it queued, is over after this.
    Start-Sleep -Seconds 5
}

$seen = @{}
$starts = New-Object System.Collections.Generic.List[double]
$wasInFront = $false
$first = $true
$clock = [Diagnostics.Stopwatch]::StartNew()
while ($clock.Elapsed.TotalMinutes -lt $Minutes) {
    if (-not (Get-Process -Id $ProcessId -ErrorAction SilentlyContinue)) { throw "The app ended after $([int]$clock.Elapsed.TotalSeconds) s: no result." }
    $owner = [uint32]0
    [void][CountLists.Native]::GetWindowThreadProcessId([CountLists.Native]::GetForegroundWindow(), [ref]$owner)
    $wasInFront = $wasInFront -or ($owner -eq $ProcessId)
    foreach ($child in Get-CimInstance Win32_Process -Filter "ParentProcessId=$ProcessId AND Name='sforge.exe'") {
        $key = "$($child.ProcessId)/$($child.CreationDate.Ticks)"
        if ($child.CommandLine -match 'sforge\.exe"?\s+list(\s|$)' -and -not $seen.ContainsKey($key)) {
            $seen[$key] = $true
            # A run that was already on at the first look belongs to the time before.
            if (-not $first) { $starts.Add($clock.Elapsed.TotalSeconds) }
        }
    }
    $first = $false
    Start-Sleep -Milliseconds 150
}

"in front at any look: $wasInFront"
"starts (s): $(($starts | ForEach-Object { $_.ToString('0.0', [Globalization.CultureInfo]::InvariantCulture) }) -join ', ')"
$perMinute = 0..($Minutes - 1) | ForEach-Object { $m = $_; @($starts | Where-Object { [Math]::Floor($_ / 60) -eq $m }).Count }
"lists per minute: $($perMinute -join ', ') (total $($starts.Count) in $Minutes min)"
