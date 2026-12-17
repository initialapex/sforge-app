<#
.SYNOPSIS
    Presses editing keys in a WPF text box of the app and reports, for each key, where the caret and selection went
    and whether the page (the selected navigation item, the selected detail tab) changed.

.DESCRIPTION
    For the text-box key cases (textkeys.*). Before each key it gives the text box a fixed text with several words
    and lines, puts the caret in its middle, and records the selected navigation item; then it sends the key with
    send-keys.ps1 and reads the same values again. Windows PowerShell 5.1.

    One line per key: key, the selected page before -> after, the caret (selection start, length) before -> after,
    the focused element after.

.PARAMETER ProcessId
    The app instance of this run. Keys are sent only while its window is in front.

.PARAMETER Id
    The AutomationId of the text box.

.PARAMETER Keys
    The chords to press (send-keys.ps1 names), default: the keys of the task.

.PARAMETER Text
    The text to put in the box before each key (default: three lines of four words). Use a single line for a
    single-line box.

.PARAMETER Caret
    The caret offset to start from (default: the middle of the text).

.EXAMPLE
    powershell -NoProfile -File key-probe.ps1 -ProcessId 1234 -Id NotesSearch -Text 'alpha beta gamma delta'
#>
param(
    [Parameter(Mandatory)] [int]$ProcessId,
    [Parameter(Mandatory)] [string]$Id,
    [string[]]$Keys = @('Home', 'End', 'PageUp', 'PageDown', 'Shift+Left', 'Shift+Right', 'Shift+Up', 'Shift+Down',
        'Ctrl+Left', 'Ctrl+Right', 'Ctrl+Up', 'Ctrl+Down', 'Alt+Left', 'Alt+Right', 'Alt+Up', 'Alt+Down',
        'Ctrl+Home', 'Ctrl+End', 'Ctrl+PageUp', 'Ctrl+PageDown', 'Shift+Home', 'Shift+End'),
    [string]$Text = "alpha beta gamma delta`r`nepsilon zeta eta theta`r`niota kappa lambda mu",
    [int]$Caret = -1
)

$ErrorActionPreference = 'Stop'
# powershell -File passes 'Home,End' as one string: split it into chords.
$Keys = @($Keys | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$A = [System.Windows.Automation.AutomationElement]
$sendKeys = Join-Path $PSScriptRoot 'send-keys.ps1'
$window = Join-Path $PSScriptRoot 'window.ps1'

function Find-Id([string]$automationId) {
    $root = $A::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children,
        (New-Object System.Windows.Automation.AndCondition(
            (New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $ProcessId)),
            (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, 'MainWindow')))))
    if (-not $root) { throw "No MainWindow of process $ProcessId." }
    $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, $automationId)))
}

# The selected items of every selection container in the window (the navigation rail, the detail tabs).
function Get-Pages {
    $root = Find-Id 'Navigation'
    $nav = ($root.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection() |
        ForEach-Object { $_.Current.AutomationId }) -join ','
    $tabs = Find-Id 'DetailTabs'
    $detail = ''
    if ($tabs) {
        $detail = '/' + (($tabs.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection() |
            ForEach-Object { $_.Current.AutomationId }) -join ',')
    }
    "$nav$detail"
}

# Selection start and length in the box, counted in characters from the start of its text.
function Get-Caret($box) {
    $tp = $box.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern)
    $sel = $tp.GetSelection()[0]
    $before = $tp.DocumentRange.Clone()
    $before.MoveEndpointByRange([System.Windows.Automation.Text.TextPatternRangeEndpoint]::End, $sel,
        [System.Windows.Automation.Text.TextPatternRangeEndpoint]::Start)
    "$($before.GetText(-1).Length)+$($sel.GetText(-1).Length)"
}

function Set-Caret($box, [int]$offset) {
    $tp = $box.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern)
    $r = $tp.DocumentRange.Clone()
    $r.MoveEndpointByRange([System.Windows.Automation.Text.TextPatternRangeEndpoint]::End, $r,
        [System.Windows.Automation.Text.TextPatternRangeEndpoint]::Start)
    $null = $r.MoveEndpointByUnit([System.Windows.Automation.Text.TextPatternRangeEndpoint]::End,
        [System.Windows.Automation.Text.TextUnit]::Character, $offset)
    $r.MoveEndpointByRange([System.Windows.Automation.Text.TextPatternRangeEndpoint]::Start, $r,
        [System.Windows.Automation.Text.TextPatternRangeEndpoint]::End)
    $r.Select()
}

$start = if ($Caret -ge 0) { $Caret } else { [int]($Text.Length / 2) }
# A key that switched the page leaves it there: select the starting page again before the next key.
function Restore-Nav([string]$id) {
    if ((Get-Pages).Split('/')[0] -eq $id) { return }
    $item = Find-Id $id
    $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Seconds 4
}

$homeNav = $null
foreach ($key in $Keys) {
    if ($homeNav) { Restore-Nav $homeNav } else { $homeNav = (Get-Pages).Split('/')[0] }
    $box = Find-Id $Id
    if (-not $box) { throw "No element '$Id'." }
    powershell -NoProfile -File $window -ProcessId $ProcessId -Action front | Out-Null
    $box.SetFocus()
    $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Text)
    Set-Caret $box $start
    Start-Sleep -Milliseconds 150
    $pageBefore = Get-Pages
    $caretBefore = Get-Caret $box
    powershell -NoProfile -File $sendKeys -ProcessId $ProcessId -Keys $key -DelayMs 50
    if ($LASTEXITCODE -ne 0) { throw "send-keys refused '$key'; stopped." }
    Start-Sleep -Milliseconds 300
    $pageAfter = Get-Pages
    $box = Find-Id $Id
    $caretAfter = if ($box) { try { Get-Caret $box } catch { '?' } } else { 'gone' }
    $focus = $A::FocusedElement.Current
    $changed = if ($pageBefore -ne $pageAfter) { 'PAGE CHANGED' } else { 'page kept' }
    '{0,-14} {1,-12} page {2} -> {3}  caret {4} -> {5}  focus {6}' -f $key, $changed, $pageBefore, $pageAfter,
        $caretBefore, $caretAfter, ($focus.AutomationId + ':' + $focus.ControlType.ProgrammaticName)
}
