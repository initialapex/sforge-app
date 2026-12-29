---
name: verify-sforge-app
description: Drive the real sforge-app WPF desktop app (sforge-app.exe) to prove a feature works - build, launch it with an isolated data folder, operate it by AutomationId with sforge ui, read values back, capture evidence, and close it. Use when an sforge task has agent-level acceptance cases for sforge-app, when asked to run, check, or screenshot the app, or before a release.
---

# Verify sforge-app

sforge-app is a WPF window: a navigation rail (New task, Workspaces, Issues, Chat, Notes) and the page of the selected
item. The conversations, beside the workspace list and on the Chat page, are WebView2 pages that talk to C# through
`bridge.js`. Drive it only with `sforge ui` and AutomationIds, never with coordinates.

`$sforge` below is the executable that git config records for this repository. Set it once per shell, from the
worktree root, where every command runs:

```powershell
$sforge = git config sforge.exe
```

## Build

```powershell
dotnet build -c Release
```

The exe is `src\Sforge.App\bin\Release\net10.0-windows10.0.19041.0\sforge-app.exe`. Auto tests:
`dotnet test -c Release --no-build`.

## Launch

Always pass `--data-dir` to a new folder of this run, so the developer's own `%USERPROFILE%\.sforge\app` and
earlier runs are never touched. `--locale zh-TW` or `--locale en` fixes the UI language (otherwise it follows
Windows).

The app opens on the start screen, with `--group <id>` in a repository group (features/groups.md), or with
`--repo <folder>` on that folder: it runs `sforge doctor` there and
enters the app when every item is ok, otherwise it stays on the environment check
([features/envcheck.md](features/envcheck.md)). `--sforge <exe>` picks the sforge CLI. The CLI needs `doctor`
(0.3.0 or later); the plugin's pinned 0.2.0 does not have it. To reach the app, open this worktree:

```powershell
$exe  = "$PWD\src\Sforge.App\bin\Release\net10.0-windows10.0.19041.0\sforge-app.exe"
$data = "$PWD\.sforge\scratch\verify-$(Get-Date -Format yyyyMMdd-HHmmss)"
$cli  = "<a sforge.exe 0.3.0 or later>"   # for example tools\sforge.exe of the sforge repository
& $sforge ui launch $exe --args "--data-dir `"$data`" --locale zh-TW --repo `"$PWD`" --sforge `"$cli`"" --timeout 20
& $sforge ui wait TopBarRepoName --match "." --timeout 30
```

A repository whose doctor has orange items (a fresh fixture repository, see features/workspaces.md) stays on the
environment check, where `TopBarRepoName` is empty and this wait times out: there, wait for `CheckEnter` instead,
click it, then wait for the page the case needs.

The app opens on the start page ([features/home.md](features/home.md)), with a group or without. It is ready when the first
list of the workspaces is read (the count is absent until then):

```powershell
& $sforge ui wait HomePageTitle --match "." --timeout 30
& $sforge ui click NavWorkspaces
& $sforge ui wait WorkspacesCount --match "." --timeout 30
```

The web page of the conversations beside the list loads with the first visit of the workspaces page. For a case that needs
it, show a conversation (`WorkspaceChat-<id>` or `DetailShowChat`), then wait until `sforge ui tree` shows `ChatWebView` and
no `ChatStatus`: the page has answered the bridge handshake.

To read or drive the page itself, launch with a DevTools port of this run (a free one: `Get-NetTCPConnection -LocalPort <port> -State Listen` finds nothing, since another sforge-app may already use it), and ask the page:

```powershell
$env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = '--remote-debugging-port=9333'   # before the launch; remove it after
$page = '.claude\skills\verify-sforge-app\scripts\chat-page.ps1'       # needs NavWorkspaces clicked once in this run
powershell -NoProfile -File $page -Port 9333 -Expr "document.documentElement.dataset.stringCount"
```

The page's elements carry `data-id`s; [features/conversation.md](features/conversation.md) lists them.

Run `sforge ui launch` in the background: it can keep its shell until the app ends. Then wait with `sforge ui wait`.
Do not pipe the output of `sforge ui launch` into another command (for example `Select-String`), store it in a
variable, or redirect it: the call can hang. The other `sforge ui` commands can be
redirected to a file.

## Doctor

```powershell
& $sforge ui doctor
```

It must report the process as running and responding with the main window: "sforge" on the start screen and the
environment check, "<repository folder name> - sforge" in the app ([features/titlebar.md](features/titlebar.md)). A window
"sforge-app" is the start-up error dialog: see "Launches that must fail". Anything else: close it and launch
again; do not drive an instance this run did not start. After the main window was hidden to the tray, doctor
sees only the quick-note windows (`FloatingNoteWindow`): the process still runs.

## Drive

| AutomationId | What it is |
|---|---|
| `TitleBarAppName`, `TopBarRepoButton`, `TopBarLanguage`, `TopBarEnvironment`, `TitleBarMinimize`, `TitleBarMaximize`, `TitleBarClose` | The title bar: see [features/titlebar.md](features/titlebar.md) (the repository menu, window state, hit areas) |
| `Navigation` | The navigation rail (tab control) |
| `NewTaskButton`, `NavWorkspaces`, `NavIssues`, `NavChat`, `NavNotes` | Navigation items; `click` selects the page. What waits is counted in `NavWorkspacesCount` and `NavChatCount`: [features/waiting.md](features/waiting.md) |
| `HomePage`, `NewTaskBox`, `NewTaskStart`, ... | The start page: see [features/home.md](features/home.md) |
| `FloatingNoteButton`, `NoteBoxText`, `Notes...`, `Note...-<id>` | Quick notes: see [features/quick-notes.md](features/quick-notes.md); keys with [scripts/send-keys.ps1](scripts/send-keys.ps1) |
| `HomePageTitle`, `WorkspacesPageTitle`, `IssuesPageTitle`, `NotesPageTitle` | Title text of each page; the Chat page has none, its list is `ChatListPane` |
| `WorkspacesCount`, `WorkspaceGroup-<key>`, `WorkspaceRow-<id>`, ... | The workspace list: see [features/workspaces.md](features/workspaces.md), which also says how to make a fixture repository |
| `WorkspaceOpen-<id>`, `DetailTitle`, `DetailTab-<tab>`, ... | The workspace's content beside the list: see [features/detail.md](features/detail.md) |
| `status-text`, `status-go`, `status-stage`, `agent-<id>`, ... | The state, the phases and the agents over the content and the conversation: see [features/stage.md](features/stage.md) |
| `DetailWaitCard`, `DetailWaitLineButton`, ... | What the agent asks, in the content: see [features/wait-card.md](features/wait-card.md) |
| `SketchStrip`, `MockupView`, `SketchCanvas`, ... | The 草圖 tab: see [features/sketch.md](features/sketch.md); drawing needs [scripts/mouse-drag.ps1](scripts/mouse-drag.ps1) |
| `WorkspaceChat-<id>`, `DetailShowChat`, `DetailShowContent` | The conversation in place of the content, and back: see [features/conversation.md](features/conversation.md) |
| `chat-composer`, `chat-send`, `Attachment...`, `Mention...` | The message box of every conversation: see [features/message-box.md](features/message-box.md) |
| `ChatStatus` | Only while the page loads (正在連線網頁…) or failed (網頁無法載入：<reason>) |
| `ChatWebView` | Only while a conversation shows beside the list: the WebView2 hosting `https://sforge-ui.invalid/chat/index.html` |
| `ChatPageWebView` | The conversation of the Chat page: see [features/chats.md](features/chats.md) |

```powershell
& $sforge ui tree --depth 4
& $sforge ui click NavWorkspaces
& $sforge ui read WorkspacesPageTitle
& $sforge ui tree --id WorkspacesListPane
& $sforge ui click WorkspaceOpen-<id>
& $sforge ui read DetailTitle
```

The content of the web page is not readable through UI Automation text: read it with
[scripts/chat-page.ps1](scripts/chat-page.ps1).

The page's `data-string-count` is the whole string table, so it grows with every new string. Never write it down; take the
expected N from the source, one entry per line of `Strings.Entries`:

```powershell
(Select-String -Path src\Sforge.App.Core\Localization\Strings.cs -Pattern '^\s*\("[^"]+",').Count
```

## Launches that must fail

A bad start-up option shows an error dialog titled "sforge-app" (Text #65535 with the reason, Button #2 "OK") and
exits with code 2 after it is closed. `sforge ui launch` finds the dialog, but it cannot report an exit code. For
the code, start the process yourself and read `Handle` right away (PowerShell returns no `ExitCode` otherwise):

```powershell
$p = Start-Process $exe -ArgumentList '--locale fr' -PassThru; $null = $p.Handle
Start-Sleep -Seconds 3
$null = $p.CloseMainWindow()          # closes the error dialog
if ($p.WaitForExit(10000)) { $p.ExitCode } else { 'still running' }
```

If it is still running, close the window you started yourself (`$p.CloseMainWindow()` again), never other
sforge-app processes.

These launches need no `--data-dir`: the app reads its options before it writes anything, and exits there.
Clicking OK (`sforge ui click 2`) and closing the dialog both return from the same `MessageBox.Show` call in
`App.OnStartup`, which is followed by `Shutdown(2)`; `sforge ui` cannot read the exit code, so take the code
from the `Start-Process` run above.

## Live claude (chat back end)

A conversation in the app itself is driven as [features/conversation.md](features/conversation.md) says. The
agent cases of the back end alone (chat-session.live, permission.mcp-mode) are driven by live xUnit tests that start a real, logged-in claude, only in the probe repo
(`%USERPROFILE%\.sforge\probe\repo`), with `--setting-sources project --strict-mcp-config --model haiku` so the
developer's own Claude settings, plugins and MCP servers stay out. They need no `--plugin-dir`: the app's session passes
the sforge guard hook itself with `--settings`, and these cases use none of the plugin's other hooks. They are skipped
unless `SFORGE_LIVE_CLAUDE=1`,
and each run costs a few cents.

```powershell
dotnet build -c Release
$env:SFORGE_LIVE_CLAUDE = '1'
$env:SFORGE_LIVE_EVIDENCE = (Resolve-Path .sforge/evidence).Path + '\<case id>'
dotnet test tests/Sforge.App.Core.Tests -c Release --no-build --filter "AC=<case id>" --logger "console;verbosity=normal"
Remove-Item Env:SFORGE_LIVE_CLAUDE, Env:SFORGE_LIVE_EVIDENCE
```

`SFORGE_LIVE_EVIDENCE` receives each session's events as JSONL (one `<EventType> <json>` per line); keep the test
output next to it. Optional: `SFORGE_APP_EXE` (default: the build of `src\Sforge.App` with the same
configuration; the permission tool is this exe in `--mcp-permission` mode) and `SFORGE_EXE` (default: the newest
sforge plugin's `tools\sforge.exe`, used for `sforge guard`). The tests remove the files they create in the probe
repo.

## Evidence

Into `.sforge/evidence/<case id>/` of the workshop, only from the run that records the case (put trial runs
under `.sforge/scratch/`):

- `sforge ui tree` output (`> tree.txt`) of the part the case is about,
- a screenshot that shows the app's dark title bar ("sforge", and in the app your repository name):
  `& $sforge ui screenshot .sforge/evidence/<case id>/<name>.png`
  (a whole-window shot can include a few pixels of the windows behind at the edges; that is the frame, not the
  app),
- `sforge ui screenshot` copies the screen area of the window: if another window covers it (for example another
  sforge-app that the developer runs), the image shows that window. Check that every shot shows your repository
  name in the top bar. Neither `sforge ui click` nor a bare `SetForegroundWindow` reliably brings the window to
  the front (Windows' foreground lock). Use [scripts/window.ps1](scripts/window.ps1) with the process id of your
  instance: `-Action front` (attaches to the foreground thread, then BringWindowToTop and SetForegroundWindow),
  `-Action check` before each shot, or `-Action capture -Out <png>` (PrintWindow of that window only, whatever
  covers it, in physical pixels at any display scaling; it prints the PNG's size, which equals the window's),
- a value read back another way, for example the page's DOM next to the screenshot of it.

A final screenshot alone is not proof.

## Cleanup

```powershell
powershell -NoProfile -File .claude\skills\verify-sforge-app\scripts\tray-menu.ps1 -ProcessId <pid> -Item TrayMenuExit
```

This is the app's own 結束: it asks first while agents work ([features/conversation.md](features/conversation.md),
app.close-while-running). The main window only hides when closed, so `sforge ui close` ends the process by force: OnExit
does not run, and a stale tray icon may stay until the mouse passes over it. Never kill by process name: the developer may run their own sforge-app. Evidence and the data folder stay; the
data folder under `.sforge/scratch/` is ignored by git.

## Helpers

- [scripts/window.ps1](scripts/window.ps1): bring your instance to the front, check it, capture it (Evidence).
- [scripts/waiting-fixture.ps1](scripts/waiting-fixture.ps1): a throwaway repository with one workspace of each kind that
  waits (features/waiting.md); run it twice for a group (features/groups.md).
- [scripts/window-frame.ps1](scripts/window-frame.ps1): what `sforge ui` cannot read about the window frame:
  `hit` (the WM_NCHITTEST answer at an element's center, an edge, or the empty bar: 1 client, 2 caption, 9
  maximize button, 10 left, 12 top, 17 bottom-right), `state` (Normal/Maximized/Minimized with the window rect,
  the work area and the DPI scale), `rect`, `title`, `restore`, `maximize`. Run it as
  `powershell -NoProfile -File .claude\skills\verify-sforge-app\scripts\window-frame.ps1 <command> -Exe $exe ...`;
  it touches only the process started from `-Exe`.
- [scripts/menu-rects.ps1](scripts/menu-rects.ps1) `-ProcessId <pid>`: the UI Automation raw view (physical
  pixels) of an open context menu of that process, for spacing checks (titlebar.md).
- [scripts/hold-clipboard.ps1](scripts/hold-clipboard.ps1): keeps the clipboard open for some seconds, so a copy in the
  app is refused (features/clipboard.md).
- [scripts/key-probe.ps1](scripts/key-probe.ps1): presses caret keys in a WPF text box and reports the page, the caret and the focus per key
  ([features/textkeys.md](features/textkeys.md)).
- [scripts/agent-priority.ps1](scripts/agent-priority.ps1): `tree` lists the base priorities under a process, `build` times
  builds at normal and below normal priority ([features/chat-session.md](features/chat-session.md)).
- [scripts/chat-page.ps1](scripts/chat-page.ps1) `-Port <DevTools port> -Expr <JavaScript>`: evaluates the expression
  in the chat page and prints its value.
- [scripts/terminal-claude.ps1](scripts/terminal-claude.ps1): a real interactive claude as in a terminal, without a window
  (its help has an example), for the cases where a terminal's agent works beside the app. It costs tokens: use haiku, and
  only the probe repository. End it with `/exit`, or stop the process of its `pid.txt`.
- [scripts/count-lists.ps1](scripts/count-lists.ps1) `-ProcessId <pid> -Minutes <n> [-Minimize]`: counts the `sforge list` runs
  that the app starts, per minute (features/workspaces.md).
- [scripts/click-notice.ps1](scripts/click-notice.ps1) `-Text <part>`: clicks a Windows notice (features/notices.md).
- [scripts/tray-menu.ps1](scripts/tray-menu.ps1) `-ProcessId <pid> -Item <id>`: presses an item of the tray menu of that
  process ([features/quick-notes.md](features/quick-notes.md)). It moves the real mouse.
- [scripts/read-tooltip.ps1](scripts/read-tooltip.ps1) `-ProcessId <pid> -Id <AutomationId>`: hovers the element with the
  real mouse and prints its tooltip.
- A folder that must not be a git repository (for example for `envcheck.not-a-repo`) has to be outside this
  worktree: a folder under `.sforge/scratch/` is inside the repository and doctor sees it as one.

The feature map is in [features/README.md](features/README.md).
