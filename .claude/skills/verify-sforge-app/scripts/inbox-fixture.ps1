# Builds a throwaway repository for the inbox's live cases (features/inbox.md).
# Default: workspaces A (Open a, b, c; c waits for b), B (phase verify, one manual case without a result),
# C (state waiting, nothing else) and D (phase pr, its branch merged into develop on the bare remote).
# -Empty: one idle workspace and nothing for the developer (inbox.live-landing-empty).
# Prints the fixture folder and each workspace's id and path as JSON.
param(
    [Parameter(Mandatory)] [string]$Cli,
    [string]$Root = (Join-Path (Get-Location) ".sforge\scratch\inbox-fixture-$(Get-Date -Format HHmmss)"),
    [switch]$Empty
)
$ErrorActionPreference = 'Continue'
# sforge state set writes this session's state file; keep it away from the caller's own session.
$env:CLAUDE_CODE_SESSION_ID = 'inbox-fixture-verify'
$env:GIT_TERMINAL_PROMPT = '0'

function Invoke-Git { & git.exe @args 2>&1 | Out-Null }

function Write-Utf8([string]$path, [string]$text) {
    [IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false))
}

# Replaces a section's placeholder comment of a workspace's req.md.
function Set-ReqSection([string]$workspace, [string]$placeholder, [string]$content) {
    $req = Join-Path $workspace '.sforge\req.md'
    $text = [IO.File]::ReadAllText($req)
    Write-Utf8 $req ($text -replace [regex]::Escape($placeholder), $content)
}

function New-Workspace([string]$name, [string]$title) {
    & $Cli start --type feat --name $name --title $title --json | Out-Null
    (Get-ChildItem (Join-Path $repo '.claude\worktrees') -Directory -Filter "*-$name" | Select-Object -First 1).FullName
}

New-Item -ItemType Directory -Force $Root | Out-Null
$remote = Join-Path $Root 'remote.git'
$repo = Join-Path $Root 'repo'
Invoke-Git init -q --bare -b develop $remote
Invoke-Git init -q -b develop $repo
Push-Location $repo
Invoke-Git config user.email fixture@example.invalid
Invoke-Git config user.name fixture
Copy-Item (Join-Path $PSScriptRoot '..\..\..\..\.sforge.json') .
Write-Utf8 (Join-Path $repo '.gitignore') ".claude/`n.sforge/`n"
Invoke-Git add -A
Invoke-Git commit -q -m init
Invoke-Git remote add origin $remote
Invoke-Git push -q origin develop

$result = [ordered]@{ repo = $repo; workspaces = [ordered]@{} }

if ($Empty) {
    $e = New-Workspace 'idle-one' 'Fixture idle'
    $result.workspaces.E = @{ id = Split-Path $e -Leaf; path = $e }
}
else {
    $a = New-Workspace 'cards' 'Fixture A'
    Set-ReqSection $a '<!-- Questions waiting for the developer. Move each answer to Decisions and delete the question. -->' @"
### a
- question: How does the program decide that a device is Offline?
- options: no heartbeat for a while | the driver's disconnect event
- recommend: no heartbeat for a while
- why: The driver raises disconnect only for USB devices.

### b
- question: How is the list updated after a reconnect?
- options: only that device's row | rebuild the whole list
- recommend: only that device's row
- why: A rebuild flickers and loses the scroll position.

### c
- question: After how long without data is a device Offline?
- options: 10 s | 30 s
- recommend: 30 s
- why: Two lost heartbeats.
- after: b
"@

    $b = New-Workspace 'manual' 'Fixture B'
    Set-ReqSection $b '<!-- Acceptance cases with stable ids <feature>.<case> and a level: auto, agent, or manual. -->' @"
### settings.theme-switch
- level: manual
- review: no
- given: The app.
- steps:
  1. Switch the theme -> the window follows.
- evidence: screenshot
"@
    Push-Location $b; & $Cli phase set verify --json | Out-Null; Pop-Location

    $c = New-Workspace 'waiting' 'Fixture C'
    Push-Location $c; & $Cli state set waiting --json | Out-Null; Pop-Location

    $d = New-Workspace 'merged' 'Fixture D'
    Push-Location $d
    Write-Utf8 (Join-Path $d 'feature.txt') "x`n"
    Invoke-Git add feature.txt
    Invoke-Git commit -q -m 'feat: x'
    Invoke-Git push -q origin feat/merged
    & $Cli phase set pr --json | Out-Null
    Pop-Location
    # The PR is merged on the remote by someone else: the fixture's own develop does not have it yet.
    $other = Join-Path $Root 'other'
    Invoke-Git clone -q $remote $other
    Push-Location $other
    Invoke-Git config user.email fixture@example.invalid
    Invoke-Git config user.name fixture
    Invoke-Git merge -q --no-ff origin/feat/merged -m 'Merge feat/merged'
    Invoke-Git push -q origin develop
    Pop-Location

    foreach ($pair in @(@('A', $a), @('B', $b), @('C', $c), @('D', $d))) {
        $result.workspaces[$pair[0]] = @{ id = Split-Path $pair[1] -Leaf; path = $pair[1] }
    }
}

Pop-Location
$result | ConvertTo-Json -Depth 4
