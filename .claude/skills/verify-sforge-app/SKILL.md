---
name: verify-sforge-app
description: Drive the real sforge-app WPF desktop app (sforge-app.exe) to prove a feature works - build, launch it with an isolated data folder, operate it by AutomationId with sforge ui, read values back, capture evidence, and close it. Use when an sforge task has agent-level acceptance cases for sforge-app, when asked to run, check, or screenshot the app, or before a release.
---

# Verify sforge-app

sforge-app is a WPF window: a navigation rail (Inbox, Workspaces, Chat), the page of the selected item, and a
collapsible chat panel on the right that hosts a WebView2 page talking to C# through `bridge.js`. Drive it only
with `sforge ui` and AutomationIds, never with coordinates.

`sforge` below is the executable that git config records for this repository:
`git config sforge.exe` (for example `C:\Users\<you>\.claude\plugins\cache\sforge\sforge\<version>\tools\sforge.exe`).
Run every command from the worktree root.

## Build

```powershell
dotnet build -c Release
```

The exe is `src\Sforge.App\bin\Release\net10.0-windows10.0.19041.0\sforge-app.exe`. Auto tests:
`dotnet test -c Release --no-build`.

## Launch

Always pass `--data-dir` to a folder of this run, so the developer's own `%USERPROFILE%\.sforge\app` is never
touched. `--locale zh-TW` or `--locale en` fixes the UI language (otherwise it follows Windows).

```powershell
$exe  = "$PWD\src\Sforge.App\bin\Release\net10.0-windows10.0.19041.0\sforge-app.exe"
$data = "$PWD\.sforge\scratch\verify-data"
& $sforge ui launch $exe --args "--data-dir `"$data`" --locale zh-TW" --timeout 20
```

Ready when the chat page has answered the bridge handshake:

```powershell
& $sforge ui wait ChatPanelStatus --match "網頁已連線|Web page connected" --timeout 20
```

Do not pipe the output of `sforge ui launch` into another command (for example `Select-String`): the call can
hang. Read its output as it is.

## Doctor

```powershell
& $sforge ui doctor
```

It must report the process as running and responding with a window "sforge". Anything else: close it and
launch again; do not drive an instance this run did not start.

## Drive

| AutomationId | What it is |
|---|---|
| `Navigation` | The navigation rail (tab control) |
| `NavInbox`, `NavWorkspaces`, `NavChat` | Navigation items; `click` selects the page |
| `InboxPageTitle`, `WorkspacesPageTitle`, `ChatPageTitle` | Title text of each (still empty) page |
| `ChatPanel` | The chat panel |
| `ChatPanelToggle` | Collapses the panel to a thin edge, or expands it |
| `ChatPanelStatus` | Bridge status: "網頁已連線 · zh-TW · dark · 11 個字串" / "Web page connected · en · dark · 11 strings" |
| `ChatWebView` | The WebView2 hosting `https://sforge-ui.invalid/chat/index.html` |

```powershell
& $sforge ui tree --depth 4
& $sforge ui click NavWorkspaces
& $sforge ui read WorkspacesPageTitle
& $sforge ui click ChatPanelToggle
& $sforge ui tree --id ChatPanel
```

The content of the web page is not readable through UI Automation text; what the page received is proven by
`ChatPanelStatus`, which C# sets only from the page's `init-ack` message.

## Evidence

Into `.sforge/evidence/<case id>/` of the workshop:

- `sforge ui tree` output (`> tree.txt`) of the part the case is about,
- a screenshot that shows the window title "sforge": `& $sforge ui screenshot .sforge/evidence/<case id>/<name>.png`,
- a value read back another way, for example `sforge ui read ChatPanelStatus` next to the screenshot of the page.

A final screenshot alone is not proof.

## Cleanup

```powershell
& $sforge ui close
```

Never kill by process name: the developer may run their own sforge-app. Evidence and the data folder stay; the
data folder under `.sforge/scratch/` is ignored by git.

## Helpers

None yet. The feature map is in [features/README.md](features/README.md).
