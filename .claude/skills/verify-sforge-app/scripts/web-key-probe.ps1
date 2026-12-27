<#
.SYNOPSIS
    Presses editing keys in the chat composer of a web page of the app and reports, for each key, where the caret and
    selection went and whether the app's page changed.

.DESCRIPTION
    The web counterpart of key-probe.ps1 (textkeys.*). Before each key it focuses the composer through UI Automation
    (the real keyboard focus moves into the web view), gives it a fixed text, and puts the caret in its middle through
    DevTools; then it sends the key with send-keys.ps1 and reads the page (DOM) and the app (UI Automation) again.
    The app must run with WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=<Port>. Windows PowerShell 5.1.

    One line per key: key, the selected navigation item before -> after, the caret (selectionStart-selectionEnd)
    before -> after, the page's focused element after, and whether the page's address changed.

.PARAMETER Page
    panel (default): the conversation beside the workspace list (ChatWebView); page: the 對話 page (ChatPageWebView).

.EXAMPLE
    powershell -NoProfile -File web-key-probe.ps1 -ProcessId 1234 -Port 9333 -Page page
#>
param(
    [Parameter(Mandatory)] [int]$ProcessId,
    [Parameter(Mandatory)] [int]$Port,
    [ValidateSet('panel', 'page')] [string]$Page = 'panel',
    [string[]]$Keys = @('Home', 'End', 'PageUp', 'PageDown', 'Shift+Left', 'Shift+Right', 'Shift+Up', 'Shift+Down',
        'Ctrl+Left', 'Ctrl+Right', 'Ctrl+Up', 'Ctrl+Down', 'Alt+Left', 'Alt+Right', 'Alt+Up', 'Alt+Down',
        'Ctrl+Home', 'Ctrl+End', 'Ctrl+PageUp', 'Ctrl+PageDown', 'Shift+Home', 'Shift+End'),
    [string]$Text = "alpha beta gamma delta`nepsilon zeta eta theta`niota kappa lambda mu",
    [int]$Caret = -1
)

$ErrorActionPreference = 'Stop'
# powershell -File passes 'Home,End' as one string: split it into chords.
$Keys = @($Keys | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$A = [System.Windows.Automation.AutomationElement]
$sendKeys = Join-Path $PSScriptRoot 'send-keys.ps1'
$window = Join-Path $PSScriptRoot 'window.ps1'
$chatPage = Join-Path $PSScriptRoot 'chat-page.ps1'
$viewId = if ($Page -eq 'page') { 'ChatPageWebView' } else { 'ChatWebView' }

function Find-Id([string]$automationId) {
    $root = $A::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children,
        (New-Object System.Windows.Automation.AndCondition(
            (New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $ProcessId)),
            (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, 'MainWindow')))))
    if (-not $root) { throw "No MainWindow of process $ProcessId." }
    $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        (New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, $automationId)))
}

function Get-Nav {
    $nav = Find-Id 'Navigation'
    ($nav.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection() |
        ForEach-Object { $_.Current.AutomationId }) -join ','
}

function Invoke-Page([string]$expr) {
    $out = powershell -NoProfile -File $chatPage -Port $Port -Page $Page -Expr $expr
    if ($LASTEXITCODE -ne 0) { throw "chat-page failed: $expr" }
    $out
}

# The composer as UI Automation sees it inside the web view: the only edit control there.
function Find-Composer {
    $view = Find-Id $viewId
    if (-not $view) { throw "No $viewId." }
    $view.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
        (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)))
}

$state = "(() => { const b = document.querySelector('[data-id=chat-composer]'); const f = document.activeElement; " +
    "return (f && f.dataset ? (f.dataset.id || f.tagName) : 'none') + ' ' + b.selectionStart + '-' + b.selectionEnd + ' ' + location.href; })()"
$jsText = $Text.Replace('\', '\\').Replace("'", "\'").Replace("`n", '\n')
$start = if ($Caret -ge 0) { $Caret } else { [int]($Text.Length / 2) }
$prepare = "(() => { const b = document.querySelector('[data-id=chat-composer]'); b.focus(); b.value = '$jsText'; " +
    "b.dispatchEvent(new InputEvent('input', { bubbles: true })); b.setSelectionRange($start, $start); return 'ok'; })()"

# A key that switched the page leaves it there: select the starting page again before the next key.
function Restore-Nav([string]$id) {
    if ((Get-Nav) -eq $id) { return }
    $item = Find-Id $id
    $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Seconds 4
}

$homeNav = $null
foreach ($key in $Keys) {
    powershell -NoProfile -File $window -ProcessId $ProcessId -Action front | Out-Null
    if ($homeNav) { Restore-Nav $homeNav } else { $homeNav = Get-Nav }
    $composer = Find-Composer
    if (-not $composer) { throw "No composer in $viewId." }
    $composer.SetFocus()
    $null = Invoke-Page $prepare
    Start-Sleep -Milliseconds 150
    $navBefore = Get-Nav
    $before = (Invoke-Page $state) -split ' '
    powershell -NoProfile -File $sendKeys -ProcessId $ProcessId -Keys $key -DelayMs 50
    if ($LASTEXITCODE -ne 0) { throw "send-keys refused '$key'; stopped." }
    Start-Sleep -Milliseconds 400
    $navAfter = Get-Nav
    $after = try { (Invoke-Page $state) -split ' ' } catch { @('?', '?', '?') }
    $changed = if ($navBefore -ne $navAfter) { 'PAGE CHANGED' } else { 'page kept' }
    $moved = if ($before[2] -ne $after[2]) { "ADDRESS $($after[2])" } else { '' }
    '{0,-14} {1,-12} nav {2} -> {3}  caret {4} -> {5}  focus {6} {7}' -f $key, $changed, $navBefore, $navAfter,
        $before[1], $after[1], $after[0], $moved
}
