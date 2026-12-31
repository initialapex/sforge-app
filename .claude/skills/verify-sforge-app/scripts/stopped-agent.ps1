# Writes a conversation of the app whose agent ended its turn with the given text, so a workspace shows it as
# stopped without a claude run (features/detail.md, the stopped strip). Run it before the launch.
param(
    [Parameter(Mandatory)] [string]$Data,         # the --data-dir of the launch
    [Parameter(Mandatory)] [string]$Repo,         # the main checkout of the fixture repository
    [Parameter(Mandatory)] [string]$WorkspaceId,
    [Parameter(Mandatory)] [string]$WorkspacePath,
    [Parameter(Mandatory)] [string]$TextFile      # UTF-8, the agent's last message as markdown
)
$ErrorActionPreference = 'Stop'
$utf8 = [Text.UTF8Encoding]::new($false)
$text = [IO.File]::ReadAllText((Resolve-Path $TextFile).Path, $utf8).Replace("`r`n", "`n").TrimEnd()
$id = [guid]::NewGuid().ToString()
$folder = Join-Path $Data "sessions\$id"
New-Item -ItemType Directory -Force $folder | Out-Null
$at = [DateTimeOffset]::Now.AddMinutes(-3).ToString('o')

function ConvertTo-Line($value) { ConvertTo-Json $value -Compress -Depth 5 }

$record = [ordered]@{ repository = $Repo; workspaceId = $WorkspaceId; role = 'lead'; name = $WorkspaceId; workingDirectory = $WorkspacePath; lastTotalCostUsd = 0.1 }
$events = @(
    [ordered]@{ type = 'opened'; sessionId = $id; workspaceId = $WorkspaceId; name = $WorkspaceId; at = $at; repository = $Repo }
    [ordered]@{ type = 'message'; sessionId = $id; text = 'go'; at = $at }
    [ordered]@{ type = 'chat'; event = [ordered]@{ type = 'text'; sessionId = $id; text = $text }; at = $at }
    [ordered]@{ type = 'chat'; event = [ordered]@{ type = 'turn'; sessionId = $id; subtype = 'success'; isError = $false; result = $text; totalCostUsd = 0.1; turnCostUsd = 0.1 }; at = $at }
)
[IO.File]::WriteAllText((Join-Path $folder 'session.json'), (ConvertTo-Line $record), $utf8)
[IO.File]::WriteAllText((Join-Path $folder 'events.jsonl'), (($events | ForEach-Object { ConvertTo-Line $_ }) -join "`n") + "`n", $utf8)
$id
