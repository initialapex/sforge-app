<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/brand/svg/sforge-logo-on-dark.svg">
  <img alt="sforge" src="assets/brand/svg/sforge-logo-on-light.svg" height="56">
</picture>

# sforge-app

The Windows desktop app of the [sforge](https://github.com/initialapex/sforge) Claude Code plugin: one list
of every workshop (task), what waits for the developer first, and a view of each one, its spec, its screens, and its acceptance,
with the agents of each workshop running in the background.

It reads everything through the sforge CLI (`sforge ... --json`, from
[sforge-cli](https://github.com/initialapex/sforge-cli)) and runs Claude Code headless for the roles.

Status: in development; pre-releases are on the [releases page](https://github.com/initialapex/sforge-app/releases).

## Stack

WPF on .NET 10 (self-contained), MVVM with CommunityToolkit.Mvvm, MaterialDesignThemes, and WebView2 for
the views drawn in HTML.

## Build and run

Needs the .NET 10 SDK (pinned in `global.json`) and the WebView2 runtime (part of Windows 11).

```powershell
dotnet build -c Release
dotnet test -c Release
.\src\Sforge.App\bin\Release\net10.0-windows10.0.19041.0\sforge-app.exe
```

The app opens on a start screen to pick a repository folder or clone one from a remote (SSH or HTTPS), runs
`sforge doctor` on it, and enters the repository when no check is red, on the list of its unfinished workspaces,
which follows `sforge list` as workspaces start, change state or phase, and end. 開啟 on a row shows the workspace's
detail: what its agents do now, with a way to the conversation of each, what waits for the developer, its goal, numbers and progress, and its spec and checks read-only. It needs a sforge CLI with
`doctor` (0.3.0 or later).

Start-up options: `--data-dir <folder>` moves every file the app writes (default `%USERPROFILE%\.sforge\app`);
`--locale zh-TW|en` fixes the UI language for that run (default: the choice saved with the title bar's language
button, else the Windows display language); `--repo <folder>` opens that
folder instead of the start screen; `--group <id>` opens a repository group of `<data-dir>\groups.json`, at `--repo` when
that is one of its repositories; `--sforge <exe>` picks the sforge CLI (default: the repository's
`git config sforge.exe`, then the CLI inside the enabled sforge plugin); `--quiet-after <seconds>` marks an agent without a
sign of life sooner than after 10 minutes, for checks.

`sforge-app.exe --mcp-permission --pipe <name> --session <id>` is not for people: it is the permission tool that
the app's claude sessions start (a stdio MCP server without a window), which passes each permission prompt, and
each new task that a chat opens (`open_task`), to the running app over a named pipe open only to the current user.

## Release and install

The version comes from the git tags: `tools\Update-GitVersion.ps1` (imported through `tools\GitVersion.targets` by
each project in `src\`; a new project needs the same import) writes it before the compiler, so the exe's product
version is the tag (`v0.1.0-alpha1` gives `0.1.0-alpha1`) and no file carries it. A build needs git and Windows
PowerShell; without a version tag it is `0.1.0-unknown`.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Build-ReleasePackage.ps1
```

On a clean checkout of a tagged commit this publishes the app self-contained for win-x64 and writes
`dist\sforge-app-v<version>-win-x64.zip`, with `sforge-app.exe` at its top; `tools\package.psd1` lists what ships.
It is the `packageCommand` that `/sforge:release` runs, and a release attaches the zip and its `.sha256`.

People install the app with the sforge plugin, which pins a released zip by version and SHA256:
`Install-SforgeApp.ps1` downloads it, or takes it from the `app\` folder of the plugin's offline package.

## Layout

| Folder | What it holds |
|---|---|
| `src/Sforge.App` | WPF: views, ViewModels, the View-layer services, the composition root |
| `src/Sforge.App.Core` | Everything without WPF: the state hub (`Hub/`, one snapshot every screen subscribes to), strings, theme logic, the bridge messages, the sforge CLI client, the setup services, the claude sessions and the permission broker |
| `src/Sforge.App.Web` | The HTML pages shown in WebView2: plain ES modules, no build step |
| `tests/` | xUnit tests of Core, and the ViewModel and XAML rule tests of the app |

How an agent drives the app to verify a change: [.claude/skills/verify-sforge-app](.claude/skills/verify-sforge-app/SKILL.md).
