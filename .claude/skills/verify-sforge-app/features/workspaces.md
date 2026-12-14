# Workspace list (screen B) and the state hub

After a repository is entered the app opens on the workspace list (the 工作區 item of the rail; the inbox stays
first in the rail, and the first full read switches to it when something waits, see inbox.md). The page shows every unfinished workspace of the repository that `sforge list --json` reports,
grouped 等你 (waiting), 執行中 (running), 閒置 (idle) in that order, each group with its count; an empty group is
left out and rows keep the CLI's order. A row shows the title, the id, a type chip, a "終端機" chip when a
terminal's agent was the last one at work (not for the app's own), a six-segment phase bar
spec..pr with "phase · n/6" (a phase outside the six shows its name and no filled segment), the state dot and
label, "最後更新 <relative time>" when an agent ever ran there, the inbox badges of the workspace (workspaces.badges):
"N 待決定", "N 權限確認" (warning red when one is risky), "N 要驗收", "已合併" (green), and 「開啟」
(`WorkspaceOpen-<id>`), which shows the workspace detail ([detail.md](detail.md)). A workspace whose app session
failed reads 已停止（錯誤） with a red dot and a red border and sits first in 等你. 「對話」 (`WorkspaceChat-<id>`) shows its conversation in the chat panel ([chat-panel.md](chat-panel.md)); the
page stays.

Whose state: `WorkspaceStatus.Of` (Sforge.App.Core/Hub) answers it for the row, the detail page's header and its 現在 card.
The app's agent while it works, waits for the developer or has failed; when it is idle or not started, the terminal's
agent as `sforge list` says. The list has one state per workspace and does not say whose: with an app session it counts
as a terminal's only when it is newer than that session's last activity. The row follows the app's agent at once,
without a new list.

The header shows "工作區" with the count, the lead line, "<relative time>更新" ("正在更新…" while a list runs) and
「重新整理」. Before the first list the page reads "正在讀取工作區…"; with no workspace it reads "這個 repo 沒有還沒
結束的工作區。在 Claude Code 裡用 /sforge:forge 開始一個任務。"; a failed list shows "無法讀取工作區：<message>" in
warning red above the last rows, which stay.

Behind the page is the state hub (`ForgeHub`, Sforge.App.Core/Hub): one immutable `HubState` snapshot plus a
`Changed` event with the list of changes; the page only subscribes. `WorkspaceSource` runs `sforge list` with the
exe of the environment check when the repository is entered, 300 ms after the last file event of a burst
(`<repo>/<worktreeRoot>` folders, each workspace's `.sforge/req.md` and `.sforge/sessions/*.json`; events name the workspace and the file), when the window
is activated, every 60 s, and on 「重新整理」; runs never overlap.

The hub also holds, per listed workspace, its details (`HubState.Details`, a `WorkspaceDetail` by workspace id): the
whole `sforge req show --json` view and `sforge verify list --json` view (CLI 0.3.0 or later; an older exe gives
TooOld), the time of the last read and the error of the last read when it failed (the views stay). The workspace detail
([detail.md](detail.md)) reads them; the inbox (C) will. `WorkspaceDetailSource` runs both commands in the
workspace's worktree when the workspace is new or its list row changed; `verify list` only for every list of a
workspace in phase verify, integrate or pr; both 300 ms after the last `.sforge/req.md` event of a burst, only
`verify list` after a `.sforge/verify.json` event (which runs no `sforge list`); both on
`IWorkspaceDetailSource.RefreshDetailAsync(id)`. At most 4 processes run at once, reads of one workspace never
overlap and queue one more; there is no periodic re-read. A detail leaves with its workspace or repository.

## Entry points
- Entering a repository (`--repo`, the start screen) lands here; `NavWorkspaces` in the rail.
- Changes made by `sforge` in a terminal (start, state, phase, abandon, close) show without a click.

## AutomationIds

| AutomationId | What it is |
|---|---|
| `WorkspacesPageTitle`, `WorkspacesCount`, `WorkspacesLead` | Header: "工作區", the number of workspaces, the lead line |
| `WorkspacesRefreshText`, `WorkspacesRefresh` | "剛剛更新" / "N 分鐘前更新" / "正在更新…", and the 「重新整理」 button |
| `WorkspacesLoading`, `WorkspacesEmpty`, `WorkspacesError` | The three page states (only the one shown is in the tree) |
| `WorkspaceGroup-<key>` | A group, key `waiting`, `running` or `idle`; `WorkspaceGroupTitle-<key>`, `WorkspaceGroupCount-<key>` its label and count |
| `WorkspaceRow-<id>` | A row, `<id>` the workspace id |
| `WorkspaceBadge-<decide\|permission\|verify\|merged>-<id>` | An inbox badge of a row (named by its text) |
| `WorkspaceTitle-<id>`, `WorkspaceId-<id>`, `WorkspaceType-<id>` | Title, id, type chip |
| `WorkspaceTerminal-<id>` | "終端機" chip (only when a terminal's agent was last at work) |
| `WorkspacePhase-<id>`, `WorkspacePhaseBar-<id>` | "target · 2/6", and the bar |
| `WorkspaceState-<id>`, `WorkspaceTime-<id>` | 等你 / 執行中 / 閒置 / 已停止（錯誤）, and "最後更新 …" (only when an agent ever ran) |

## Fixture repository

Drive the live cases on a throwaway repository, never on this one (`sforge start` and `abandon` change branches
and worktrees). From the worktree root, with `$cli` a sforge.exe 0.3.0 or later:

```powershell
$fx = "$PWD\.sforge\scratch\fixture-$(Get-Date -Format HHmmss)"
New-Item -ItemType Directory $fx | Out-Null
git -C $fx init -q -b develop
Copy-Item .sforge.json $fx
git -C $fx add .sforge.json; git -C $fx commit -q -m init
$env:CLAUDE_CODE_SESSION_ID = 'fixture-verify'   # sforge state set writes this session's file, not yours
Push-Location $fx
& $cli start --type feat --name list-a --title "Fixture A"
& $cli start --type feat --name list-b --title "Fixture B"
Pop-Location
$b = (Get-ChildItem "$fx\.claude\worktrees" -Filter '*-list-b').FullName
Push-Location $b; & $cli state set waiting; & $cli phase set target; Pop-Location
```

Keep `$env:CLAUDE_CODE_SESSION_ID` set to a fixture name in every shell that runs `sforge state set`, so it never
writes your own session's state file. Run `sforge state set <idle|running|waiting>` and `sforge phase set <phase>` inside a workspace folder
(`$fx\.claude\worktrees\<id>`), and `sforge abandon <id> --yes --reason verify` in `$fx`. The doctor of such a
repository has no red item (git-hooks and repo-cli are orange), so the app shows the environment check:
`sforge ui click CheckEnter`, then `sforge ui wait WorkspacesCount --match "." --timeout 30`.

## Cases

### hub.snapshot-changes / hub.list-failure / hub.dispatch / cli.list-fields  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (ForgeHubTests, SforgeCliTests).

### workspaces.refresh-triggers / workspaces.file-watch  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (WorkspaceSourceTests, RepositoryWatcherTests; the
  file-watch tests use a real temporary folder).

### cli.req-show / cli.verify-list / hub.details / details.read-triggers / details.concurrency / workspaces.file-watch-verify  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (SforgeCliDetailsTests with the real 0.3.0-alpha1
  output in Cli/Data, HubDetailsTests, WorkspaceDetailSourceTests, RepositoryWatcherDetailTests on a real temporary
  folder). Run the trigger and concurrency cases more than once: they wait on background reads.

### workspaces.rows / workspaces.page-states / shell.landing / app.workspace-source  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (WorkspacesViewModelTests, MainViewModelTests,
  AppWindowViewModelTests).

### workspaces.badges  [auto]
- Evidence: `dotnet test -c Release --filter "AC=workspaces.badges"` (WorkspaceBadgesTests, InboxBuilderTests). The
  live check of the badges is step 3 of inbox.live (inbox.md).

### workspaces.app-agent / workspaces.terminal-mark / agent-state.both-agents / agent-state.leftover / agent-state.failure-restored  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (AppAgentStateTests, WorkspaceStatusTests,
  RestoredFailureTests).

### agent-state.live-working  [agent]
- Preconditions: a workspace A in the probe repository, the app launched as [chat-panel.md](chat-panel.md) says with
  `--plugin-dir <the sforge plugin folder>` added to `$claudeArgs`: the hooks then write A's state file, as they do for
  a developer who has the plugin.
- Steps:
  1. `WorkspaceChat-<A>`, ask for the numbers 1 to 1500 -> the page's `chat-state`, `WorkspaceState-<A>` and
     `DetailState` read 執行中 (A is in `WorkspaceGroup-running`), `NowText` agent 正在工作, no `WorkspaceTerminal-<A>`.
  2. 停止 -> 閒置 in all of them, while `sforge list` in the repository still says running for A.
  3. Ask for `git commit --allow-empty -m probe` -> 等你 in all of them, `NowText` agent 等你允許：Bash.
- Evidence: the readings, `sforge list --json`, screenshots.

### agent-state.live-failure  [agent]
- Preconditions: `--claude-args "--no-such-option"` and a new data folder; a message was sent to A.
- Steps:
  1. `chat-state` and `SessionRow-<A>` 失敗, `WorkspaceState-<A>` and `DetailState` 已停止（錯誤）, `NowText`
     agent 意外結束了，等你處理 with `NowAction` 看記錄, `InboxFailed-<session>` in the inbox.
  2. Close the app and start it with the same data folder -> the same.
  3. `InboxFailedRestart-<session>` -> a new attempt, which fails again (a new card, the time 剛剛).
  4. `InboxFailedDismiss-<session>` -> the card goes and every place says 閒置, also after another restart.
- Evidence: UI trees, the page's text, screenshots.

### agent-state.live-terminal  [agent]
- Preconditions: a workspace of the fixture without an app session.
- Steps:
  1. `sforge state set running`, then `waiting` inside it -> `WorkspaceState-<id>` and `DetailState` follow,
     `WorkspaceTerminal-<id>` shows; waiting also puts `InboxTerminal-<id>` in the inbox.
- Evidence: the readings.

### workspaces.list  [agent]
- Preconditions: a fixture repository with workspaces A (untouched) and B (`state set waiting`, `phase set target`
  inside it); the app launched with `--repo <fixture> --sforge <0.3.0 or later> --locale zh-TW` and a new
  `--data-dir`; `CheckEnter` clicked.
- Steps:
  1. The app lands on the list -> `sforge ui read WorkspacesPageTitle` "工作區", `WorkspacesCount` "2".
  2. Groups -> `sforge ui tree --id WorkspaceGroup-waiting` holds `WorkspaceRow-<B>`, `WorkspaceGroup-idle` holds
     `WorkspaceRow-<A>`; `sforge ui read WorkspaceGroup-running` fails with "No control".
  3. Row B -> title, id, "feat", `WorkspaceTerminal-<B>` "終端機", `WorkspacePhase-<B>` "target · 2/6",
     `WorkspaceState-<B>` "等你", `WorkspaceTime-<B>` "最後更新 剛剛" (or "N 分鐘前"). Row A -> "spec · 1/6",
     "閒置", no `WorkspaceTerminal-<A>` and no `WorkspaceTime-<A>`.
  4. Compare with `sforge list --json` run in the fixture in the same run.
- Evidence: tree.txt of the page, `list.json`, a screenshot.

### workspaces.live-update  [agent]
- Preconditions: the app of workspaces.list still open on the list; do not click in the app during steps 1-4.
  Bring the app window to the front before step 1 and leave it there: window activation is itself a refresh
  trigger, so an activation during steps 1-4 would hide whether file events did the update.
- Steps:
  1. `sforge start` workspace C in the fixture -> within 3 s `WorkspaceRow-<C>` is in `WorkspaceGroup-idle` and
     `WorkspacesCount` reads "3" (`sforge ui wait WorkspacesCount --match "^3$" --timeout 3`).
  2. `sforge state set running` inside C -> within 3 s C is in `WorkspaceGroup-running` with `WorkspaceTerminal-<C>`
     and `WorkspaceTime-<C>`: `sforge ui wait WorkspaceGroup-running --match "." --timeout 3`, then the same for
     `WorkspaceTime-<C>` and `WorkspaceTerminal-<C>`, and `sforge ui tree --id WorkspaceGroup-running` lists C.
  3. `sforge phase set target` inside A -> within 3 s `WorkspacePhase-<A>` reads "target · 2/6"
     (`sforge ui wait WorkspacePhase-<A> --match "^target · 2/6$" --timeout 3`).
  4. `sforge abandon` A, B and C (`--yes`) -> within 3 s each row is gone: `sforge ui wait` only waits for a
     control to appear or match, so after each abandon `sforge ui wait WorkspacesCount --match "^2$" --timeout 3`
     (then `^1$`, then `sforge ui wait WorkspacesEmpty --match "." --timeout 3`), and
     `sforge ui read WorkspaceRow-<id>` fails with "No control".
  5. Click `WorkspacesRefresh` -> "正在更新…" shows (the run started), then "剛剛更新"; the page stays empty.
     The run (0.3 s) ends before `sforge ui click` returns, so a read after the click is too late: start the wait
     first in a background job that changes to the worktree root (`sforge ui` finds the app by folder), e.g.
     `$j = Start-Job { Set-Location $using:PWD; & $using:sforge ui wait WorkspacesRefreshText --match 正在更新 --timeout 10 }`,
     wait 2 s, click, `Receive-Job $j -Wait` (its Chinese output may be garbled by the console code page; the
     match itself works), then `sforge ui wait WorkspacesRefreshText --match "^剛剛更新$"`.
- Evidence: tree.txt after each step, screenshots after steps 1, 2 and 4.

## States
default: grouped rows / loading: "正在讀取工作區…" before the first list / empty: the empty text / error: the
warning-red line above the kept rows / disabled: n/a

## Gotchas
- An interrupted turn and a killed claude leave `running` in the workspace's state file for good (no Stop hook runs), so
  `sforge list` and the app can differ: the app is right about its own agent.
- `sforge ui screenshot` copies the screen: while Windows is locked the file shows the lock screen, although clicks and
  readings work. Look at every screenshot before using it.
- A workspace with no session yet has `stateUpdatedAt: null`: no 終端機 chip and no time is right, not a bug.
- `sforge state set` writes the state of the session in `CLAUDE_CODE_SESSION_ID`; inside a Claude Code session that
  is your own session's file in that workspace. Use it only in the fixture.
- `WorkspacesCount` is collapsed while the first list runs, so `ui wait WorkspacesCount --match "."` waits for the
  real count.
- The phase bar's segments show in the UIA tree as at most three DataItems (Done / Current / Todo repeat); read the
  phase from `WorkspacePhase-<id>`, not from the bar's children.
- Group and row containers are GroupBoxes (their Name is the group label or the row title). The page-level
  `sforge ui tree` does not reach the rows (even `--depth 8` stops at the groups); use
  `sforge ui tree --id WorkspaceGroup-<key>` for tree.txt.
- Relative times are recomputed on every hub change (at least every 60 s), so a time can lag up to a minute.
