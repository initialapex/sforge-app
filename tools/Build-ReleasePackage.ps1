<#
.SYNOPSIS
    Builds the release zip of sforge-app: dist\sforge-app-v<version>-win-x64.zip.

.DESCRIPTION
    Publishes src\Sforge.App self-contained for win-x64 (a folder, not a single
    file) into artifacts\publish\win-x64, then zips that folder with
    New-ReleasePackage.ps1 and package.psd1. New-ReleasePackage.ps1 takes the
    version from the git tags and refuses uncommitted changes; it names a zip of
    one platform <Name>-v<version>.zip, so this script adds the runtime
    (-win-x64) to the name.

    The zip written is printed as "Package: <full path>", the line that
    "sforge release package" reads (packageCommand in .sforge.json).

    Requires the .NET SDK of global.json, git, and Windows PowerShell 3.0 or later.

.PARAMETER Version
    Passed to New-ReleasePackage.ps1: the version to name the zip after instead
    of the one from the git tags.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\Build-ReleasePackage.ps1
#>
#Requires -Version 3.0
[CmdletBinding()]
param(
    [string] $Version = ''
)

# Native commands write to stderr on failure; failures are read from $LASTEXITCODE.
$ErrorActionPreference = 'Continue'

$Runtime = 'win-x64'
$ScriptFolder = Split-Path -Parent $MyInvocation.MyCommand.Path
$RepoRoot = Split-Path -Parent $ScriptFolder
# package.psd1 zips this folder; artifacts\ is ignored by git.
$PublishFolder = Join-Path $RepoRoot "artifacts\publish\$Runtime"
$StagingFolder = Join-Path $RepoRoot 'artifacts\package'
$DistFolder = Join-Path $RepoRoot 'dist'

function Stop-Run {
    param([string] $Message)
    [Console]::Error.WriteLine("Build-ReleasePackage: $Message")
    exit 1
}

# A stale file from an earlier publish must not reach the zip.
foreach ($folder in @($PublishFolder, $StagingFolder)) {
    if (Test-Path -LiteralPath $folder) { Remove-Item -LiteralPath $folder -Recurse -Force }
}

& dotnet publish (Join-Path $RepoRoot 'src\Sforge.App\Sforge.App.csproj') -c Release -r $Runtime --self-contained `
    -o $PublishFolder -nologo
if ($LASTEXITCODE -ne 0) { Stop-Run "dotnet publish failed (exit code $LASTEXITCODE)" }

# A child process: New-ReleasePackage.ps1 ends with exit, which would end this script too.
$arguments = @('-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass',
    '-File', (Join-Path $ScriptFolder 'New-ReleasePackage.ps1'), '-OutputDirectory', $StagingFolder)
if ($Version) { $arguments += @('-Version', $Version) }
$output = @(& powershell.exe @arguments)
$exitCode = $LASTEXITCODE
$output | Where-Object { $_ -notmatch '^Package: ' } | ForEach-Object { Write-Output $_ }
if ($exitCode -ne 0) { Stop-Run "New-ReleasePackage.ps1 failed (exit code $exitCode)" }

$packages = @($output | Where-Object { $_ -match '^Package: ' } | ForEach-Object { $_.Substring(9).Trim() })
if ($packages.Count -ne 1) { Stop-Run "New-ReleasePackage.ps1 wrote $($packages.Count) zips; package.psd1 must make one" }

$name = [System.IO.Path]::GetFileNameWithoutExtension($packages[0]) + "-$Runtime.zip"
$zip = Join-Path $DistFolder $name
if (-not (Test-Path -LiteralPath $DistFolder)) { New-Item -ItemType Directory -Path $DistFolder -Force | Out-Null }
Move-Item -LiteralPath $packages[0] -Destination $zip -Force
Remove-Item -LiteralPath $StagingFolder -Recurse -Force
Write-Output "Package: $zip"
exit 0
