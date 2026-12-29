<#
.SYNOPSIS
Measures the priority of the agents' processes.

.DESCRIPTION
tree   Samples the process tree under -ProcessId for -Seconds and prints every process seen once with its base priority
       (8 is normal, 6 is below normal). Exit code 1 when a process other than the root is not at -Expected.
build  Times full Release builds at normal and below normal priority in turn (N B B N ...), after one warm-up build.
       Node reuse and the compiler server are off, so every build process inherits the priority under test.
       Exit code 1 when the below normal median is more than -MaxSlowdownPercent slower, or a build failed.

.EXAMPLE
powershell -NoProfile -File agent-priority.ps1 tree -ProcessId <pid of sforge-app> -Seconds 120
.EXAMPLE
powershell -NoProfile -File agent-priority.ps1 build -Pairs 5
#>
param(
    [Parameter(Mandatory = $true, Position = 0)][ValidateSet('tree', 'build')][string]$Action,
    [int]$ProcessId,
    [int]$Seconds = 60,
    [int]$Expected = 6,
    [int]$Pairs = 5,
    [int]$MaxSlowdownPercent = 10
)

$ErrorActionPreference = 'Stop'

function Get-Median([double[]]$Values) {
    $sorted = @($Values | Sort-Object)
    $middle = [int][math]::Floor($sorted.Count / 2)
    if ($sorted.Count % 2) { return $sorted[$middle] }
    return ($sorted[$middle - 1] + $sorted[$middle]) / 2
}

function Get-CpuPercent {
    # Total CPU of the machine before a run, so a busy machine shows in the result.
    $samples = 1..3 | ForEach-Object {
        Start-Sleep -Seconds 1
        (Get-CimInstance Win32_PerfFormattedData_PerfOS_Processor -Filter "Name='_Total'").PercentProcessorTime
    }
    return [math]::Round(($samples | Measure-Object -Average).Average)
}

if ($Action -eq 'tree') {
    if (-not $ProcessId) { throw 'tree needs -ProcessId.' }
    $seen = @{}
    $until = (Get-Date).AddSeconds($Seconds)
    do {
        $all = @(Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, Name, Priority, CreationDate)
        $byId = @{}
        foreach ($p in $all) { $byId[[int]$p.ProcessId] = $p }
        foreach ($p in $all) {
            # Walk up to the root; a parent younger than its child is a reused id.
            $child = $p
            $depth = 0
            while ($child -and [int]$child.ProcessId -ne $ProcessId -and $depth -lt 30) {
                $parent = $byId[[int]$child.ParentProcessId]
                if ($parent -and $parent.CreationDate -gt $child.CreationDate) { $parent = $null }
                $child = $parent
                $depth++
            }
            if ($child -and $depth -lt 30) {
                $key = "$($p.ProcessId)/$($p.Priority)"
                if (-not $seen.ContainsKey($key)) {
                    $seen[$key] = [pscustomobject]@{
                        Seen = Get-Date -Format HH:mm:ss; Depth = $depth; ProcessId = $p.ProcessId
                        ParentProcessId = $p.ParentProcessId; Name = $p.Name; Priority = $p.Priority
                    }
                }
            }
        }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $until)
    $rows = @($seen.Values | Sort-Object Seen, Depth, ProcessId)
    $rows | Format-Table -AutoSize | Out-String -Width 200 | Write-Output
    # The console host starts together with its program, before the priority is set; it does no work of its own.
    $wrong = @($rows | Where-Object { $_.Depth -gt 0 -and $_.Name -ne 'conhost.exe' -and $_.Priority -ne $Expected })
    "$($rows.Count) seen, $($wrong.Count) under the root not at $Expected"
    if ($wrong.Count -gt 0 -or $rows.Count -lt 2) { exit 1 }
    exit 0
}

$self = [System.Diagnostics.Process]::GetCurrentProcess()
$log = Join-Path ([System.IO.Path]::GetTempPath()) "agent-priority-build-$PID.log"

function Measure-Build([string]$Priority) {
    # Windows passes below normal (not a higher class) on to child processes, as it does from claude to its builds.
    $self.PriorityClass = $Priority
    try {
        $watch = [System.Diagnostics.Stopwatch]::StartNew()
        & dotnet build -c Release --no-incremental -nodeReuse:false -p:UseSharedCompilation=false > $log
        $watch.Stop()
        if ($LASTEXITCODE -ne 0) { throw "The build failed: $log" }
        return [math]::Round($watch.Elapsed.TotalSeconds, 1)
    }
    finally {
        $self.PriorityClass = 'Normal'
    }
}

$null = Measure-Build 'Normal'
$results = foreach ($i in 0..($Pairs - 1)) {
    $order = if ($i % 2) { 'BelowNormal', 'Normal' } else { 'Normal', 'BelowNormal' }
    foreach ($priority in $order) {
        $before = Get-CpuPercent
        [pscustomobject]@{ Pair = $i + 1; Priority = $priority; CpuBeforePercent = $before; Seconds = Measure-Build $priority }
    }
}
$results | Format-Table -AutoSize | Out-String | Write-Output
$medians = @{}
foreach ($group in $results | Group-Object Priority) {
    $values = [double[]]$group.Group.Seconds
    $range = $values | Measure-Object -Minimum -Maximum
    $medians[$group.Name] = Get-Median $values
    "$($group.Name): median $($medians[$group.Name]) s, range $($range.Minimum)-$($range.Maximum) s, $($values.Count) runs"
}
$slowdown = [math]::Round(($medians['BelowNormal'] / $medians['Normal'] - 1) * 100, 1)
"Below normal against normal: $slowdown %"
if ($slowdown -gt $MaxSlowdownPercent) { exit 1 }
exit 0
