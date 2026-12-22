# Workspace list (screen B) and the state hub

After a repository is entered the app opens on the workspace list (the 工作區 item of the rail; the inbox stays
first in the rail, and the first full read switches to it when something waits, see inbox.md). The page shows every unfinished workspace of the repository that `sforge list --json` reports,
grouped 等你 (waiting), 執行中 (running), 閒置 (idle) in that order, each group with its count; an empty group is
left out and rows keep the CLI's order. A row shows the title, the id, a type chip, a "終端機" chip when a
terminal's agent was the last one at work (not for the app's own), a six-segment phase bar
spec..pr with "phase · n/6" (a phase outside the six shows its name and no filled segment), the state dot (orange
waiting, blue `App.Brush.Running` running, gray idle) and label, "最後更新 <relative time>" when an agent ever ran there, the inbox badges of the workspace (workspaces.badges):
"N 待決定", "N 權限確認" (warning red when one is risky), "N 要驗收", "已合併" (green), and 「開啟」
(`WorkspaceOpen-<id>`), which shows the workspace detail ([detail.md](detail.md)). A workspace whose app session
failed reads 已停止（錯誤） with a red dot and a red border and sits first in 等你. 「對話」 (`WorkspaceChat-<id>`) shows its conversation in the chat panel ([chat-panel.md](chat-panel.md)); the
page stays.

The state: `WorkspaceAttention.Of` (Sforge.App.Core/Hub) is the one rule of the row, the 總覽 row and the detail page's
banner. The first that applies: a prompt of the app's agent, its failure, a mockup stop, a spec stop, a visiting or a
terminal's agent that waits, Open questions that can be answered now (not while the agent itself asks them), manual cases
without a result at HEAD in phase verify (all 等你, also while an agent works), then 執行中, else 閒置. A merged workspace
stays 閒置 with its 已合併 badge; only the banner says 已完成. A review stop that waits has its own badge before the others:
審查規格, 審查 mockup vN, or 確認 N 項.

Whose agent: `WorkspaceStatus.Of` answers it for that rule, the chip and the time.
The app's agent while it waits for the developer or has failed, then a terminal's agent that waits, then the app's agent
while it works, then a terminal's that works. When nobody works, the 終端機 chip and the time are of whoever was active
last. The row follows the app's agent at once, without a new list. A chat linked on entering the worktree is the
workspace's app agent from that moment, before any hook wrote its session file.

Which agent is a terminal's: the list names each workspace's sessions (`sessions`, CLI after 0.3.0-alpha1). The app leaves
out its own by claude session id (the id it started, and every id its claude reported: `/clear` gives a new one) and takes
the most urgent of the rest. Its own id counts as a terminal's only when it is active later than the app's agent was
(`claude --resume` in a terminal). A list without `sessions` has one state per workspace: with an app session it counts
as a terminal's only when it is newer than that session's last activity.

A chat of the app that went into another workspace's worktree is that workspace's visitor (`WorkspaceSessions.VisitorOf`)
while its newest entry in the list is there; it still belongs to its first workspace, whose row shows its state too. In the
visited one it comes after the workspace's own agent and a terminal's: 執行中 or 等你 without the 終端機 chip and without an
item in the inbox's terminal waits. 「對話」 opens the visiting chat until the workspace has a conversation of its own.

The header shows "工作區" with the count, the lead line, "<relative time>更新" ("正在更新…" while a list runs) and
「重新整理」. Before the first list the page reads "正在讀取工作區…"; with no workspace and no new task's row it reads
"這個 repo 沒有還沒結束的工作區。在上面寫一句需求，按 Ctrl+Enter 開始一個新工作。" (the new-task box still shows); a
failed list shows "無法讀取工作區：<message>" in warning red above the last rows, which stay.

New task (進行中 only): `NewTaskPanel`, under the filter and above the groups, holds a box with the placeholder
"開一個新工作：用一句話說要做什麼，類型和名稱由 agent 判斷" (two lines, growing to six, then it scrolls; Enter is a new line),
the hint "Ctrl+Enter 開始 · 會開一個新的工作區" and 「開始」 (disabled while the box is blank). The box takes the focus
whenever it shows. Ctrl+Enter or 「開始」 starts a chat in the repository root marked `IsNewTask`
(`IConversations.StartNewTaskAsync`) whose first message is `NewTaskPrompt.Compose`: `/sforge:forge`, an English line
asking for a new task whose type and name the agent picks (an analysis is a study), then the request. The box clears,
the focus stays in it, and the chat panel opens on the chat without taking the focus ([chat-panel.md](chat-panel.md));
a start that failed keeps the text. When the environment check (also the re-check on window activation) did not find
Claude Code, the box and 「開始」 are disabled and the hint gives way to the red
"找不到 Claude Code，不能從這裡開新工作。到「檢查」頁看原因。".

Until its chat links to a workspace ([chats.md](chats.md)), each new task has a row `PendingRow-<session id>` above
the workspaces of its group, newest first, counted in the group and the header. It shows the request's first line
(all of it in the tooltip), a status line, a faded empty phase bar with 還沒有階段, the state dot, "剛剛送出" or
"N 分鐘前送出" (then hours, days), and 「對話」, which shows the chat in the panel. Its state comes from the chat:
running while a turn runs and nothing waits for an answer (執行中, a spinner and 正在建立工作區…); claude failed to start
(first in 等你, red border, 已停止（錯誤）, "無法建立工作區：<claude's last stderr line>", 「再試一次」 restarts the same
session and, since its claude never answered, sends the first message again, which the chat still holds once);
otherwise 等你 (orange, "agent 回覆了，但還沒有建立工作區。看對話了解原因。"; no inbox item). 「移除」 (failed and 等你 rows) drops only the row, without asking; the chat stays on the 對話 page. Once the chat is linked and the list has
the workspace, the row is replaced by `WorkspaceRow-<id>` in place. `IsNewTask` and 移除 (`PendingTaskRemoved`) are
kept in the session history, so the rows survive a restart.

已結束 (finished workshops): under the title a 進行中 | 已結束 filter (radio buttons; 進行中 at every start and for
another repository). 已結束 lists every archived task of `sforge archive list --json` (run in the main checkout with
the exe of the environment check), newest closed first, grouped 今天 / 昨天 / 本週稍早 (from Monday of this week) / by
month (`WorkspaceGroup-today|yesterday|week|yyyy-MM`, title "2026 年 11 月"), each with its count. A row shows the
title, id, type chip, the reason of an abandoned one ("原因：…"), the result (✓ 已合併 / ✓ 已發佈 in ok green, ✕ 已放棄
muted), "#n ↗" for a PR (the browser), the closing time ("HH:mm" today, else "MM/dd（週）HH:mm"), "歷時 …" and
「開啟」, which shows the read-only detail ([detail.md](detail.md)); no chat, state, badges or phase bar. The scroll
position of 已結束 is kept while the app runs: 「‹ 工作區」 from a finished workshop returns to it. The count and
the lead ("這個 repo 已經結束的工作區，最新結束的在最上面。") follow the filter. The archive is read the first time 已結束
shows, on 「重新整理」 while 已結束 shows, and on the next showing after a workspace left the live list; the first read
shows "正在讀取已結束的工作區…". No archived task: "這個 repo 還沒有已結束的工作區。合併、發佈，或附上原因放棄的工作區會出現在
這裡。"; a failed read: "無法讀取已結束的工作區：<message>"; a CLI without `archive` (usage exit 64): "目前的 sforge CLI 還
不能列出已結束的工作區。在 Claude Code 裡執行 /sforge:setup --cli 更新。"; with either error and no list read before,
`WorkspacesCount` is hidden instead of showing 0. A workshop abandoned without a reason is not
archived. The search box (已結束 only; Ctrl+F focuses it, Esc clears it) keeps the rows whose title or id contains
the text, any case, and drops empty groups; no match shows "沒有標題或 ID 含「…」的已結束工作區。" with 「清除搜尋」.

Behind the page is the state hub (`ForgeHub`, Sforge.App.Core/Hub): one immutable `HubState` snapshot plus a
`Changed` event with the list of changes; the page only subscribes. `WorkspaceSource` runs `sforge list` with the
exe of the environment check when the repository is entered, 300 ms after the last file event of a burst
(`<repo>/<worktreeRoot>` folders, each workspace's `.sforge/req.md` and `.sforge/sessions/*.json`; events name the workspace and the file), when the window
is activated, every 60 s, and on 「重新整理」; runs never overlap. While the last list names a terminal's agent that works or
waits it also runs 10 s after the last run ended, because an interrupted turn or a killed claude writes no file. That run
shows no "正在更新…", and reads no details when nothing changed.

The hub also holds, per listed workspace, its details (`HubState.Details`, a `WorkspaceDetail` by workspace id): the
whole `sforge req show --json` view and `sforge verify list --json` view (CLI 0.3.0 or later; an older exe gives
TooOld), the time of the last read and the error of the last read when it failed (the views stay). The workspace detail
([detail.md](detail.md)) reads them; the inbox (C) will. `WorkspaceDetailSource` runs both commands in the
workspace's worktree when the workspace is new or its list row changed; `verify list` only for every list of a
workspace in phase verify, integrate or pr; both 300 ms after the last event of a burst of `.sforge/req.md`, `review-replies.md`, `review-stop.json` or
`review-stop-answers.json`, only
`verify list` after a `.sforge/verify.json` event (which runs no `sforge list`); both on
`IWorkspaceDetailSource.RefreshDetailAsync(id)`. At most 4 processes run at once, reads of one workspace never
overlap and queue one more; there is no periodic re-read. Every read also reads the review stops and their answers
(`WorkspaceDetail.Stops`, `StopAnswers`), and an answer given in the app reaches the hub at once. A detail leaves with its workspace or repository.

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
| `NewTaskPanel`, `NewTaskBox`, `NewTaskStart` | 進行中 only: the new-task area, its box and 「開始」 |
| `NewTaskHint`, `NewTaskUnavailableText` | The hint, or (without Claude Code) the red reason in its place |
| `WorkspaceRow-<id>` | A row, `<id>` the workspace id |
| `PendingRow-<sid>` | A new task's row, `<sid>` its chat's session id |
| `PendingTitle-<sid>`, `PendingStatus-<sid>`, `PendingState-<sid>`, `PendingTime-<sid>` | Request's first line, status line, state, "剛剛送出" |
| `PendingChat-<sid>`, `PendingRetry-<sid>`, `PendingRemove-<sid>` | 「對話」; 「再試一次」 (failed only); 「移除」 (not while running) |
| `WorkspaceBadge-<review\|decide\|permission\|verify\|merged>-<id>` | An inbox badge of a row (named by its text); a second review stop ends in `-2` |
| `WorkspaceTitle-<id>`, `WorkspaceId-<id>`, `WorkspaceType-<id>` | Title, id, type chip |
| `WorkspaceTerminal-<id>` | "終端機" chip (only when a terminal's agent was last at work) |
| `WorkspacePhase-<id>`, `WorkspacePhaseBar-<id>` | "target · 2/6", and the bar |
| `WorkspaceState-<id>`, `WorkspaceTime-<id>` | 等你 / 執行中 / 閒置 / 已停止（錯誤）, and "最後更新 …" (only when an agent ever ran) |
| `WorkspacesFilter-Active`, `WorkspacesFilter-Finished` | The 進行中 / 已結束 radio buttons (UIA SelectionItemPattern.IsSelected) |
| `FinishedSearch`, `FinishedNoMatch`, `FinishedSearchClear` | 已結束 only: the search box, the no-match text and its 「清除搜尋」 |
| `WorkspaceGroup-<today\|yesterday\|week\|yyyy-MM>` | A closing-day group of 已結束, with `WorkspaceGroupTitle-<key>` and `WorkspaceGroupCount-<key>` |
| `FinishedRow-<id>`, `FinishedTitle-<id>`, `FinishedId-<id>`, `FinishedType-<id>`, `FinishedReason-<id>` | A finished row (Name = title) and its texts; the reason only when abandoned with one |
| `FinishedResult-<id>`, `FinishedPr-<id>` | "✓ 已合併" / "✓ 已發佈" / "✕ 已放棄", and the PR link (Name "#n", only with a PR) |
| `FinishedClosed-<id>`, `FinishedDuration-<id>`, `FinishedOpen-<id>` | Closing time, "歷時 …", and 「開啟」 |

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

### Finished workshops (finished.live)

A real archive needs a sforge CLI that has `archive` (0.5.0 or later; 0.4.2 answers "Unknown command 'archive'.").
In a fixture repository made as above (with `$cli` that CLI), make one abandoned-with-a-reason and one closed task:

```powershell
Push-Location $fx
& $cli start --type feat --name gone --title "Fixture abandoned"
& $cli start --type feat --name done --title "Fixture merged"
$gone = (Get-ChildItem "$fx\.claude\worktrees" -Filter '*-gone').Name
& $cli abandon $gone --yes --reason "verify finished"
$done = (Get-ChildItem "$fx\.claude\worktrees" -Filter '*-done').Name
git -C "$fx\.claude\worktrees\$done" commit -q --allow-empty -m "feat: fixture"
git merge -q --no-ff feat/done -m "Merge feat/done"   # the branch name sforge start printed
& $cli close $done
& $cli archive list --json                              # both tasks, newest closed first
Pop-Location
```

Abandoning without `--reason` archives nothing: such a task never shows in 已結束.

## Cases

### workspaces.review-stop / workspaces.same-rule / review-stop.shared-state  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (ReviewStopPlacesTests, which compares the list, 總覽 and the
  banner; SharedReviewStopTests on a real temporary folder).

### workspaces.review-stop-live  [agent]
- Preconditions: a group of two fixture repositories ([groups.md](groups.md)), one with a workspace without a stop and
  without an agent; the app launched with `--group`, `CheckEnter` clicked.
- Steps:
  1. Write a spec-final stop into the workspace's `.sforge/review-stop.json` (format in [detail.md](detail.md)) -> within
     a few seconds the row is in `WorkspaceGroup-waiting` with 審查規格, the 總覽 row reads 等你 · 審查規格, the repository
     card 1 件待處理, `NavInboxCount` 1, and the banner 等你審查規格，準備定稿.
  2. `InboxReviewStopOpen-<id>` -> the detail on its 規格 tab.
  3. Write the answer into `review-stop-answers.json` -> 閒置 again in the list and 總覽, no item in the inbox.
  4. A mockup stop, in zh-TW and in English -> the state of the 總覽 row is drawn whole.
- Evidence: UI trees and screenshots of the four pages.

### cli.archive / finished.filter / finished.list / finished.search / finished.states  [auto]
`SforgeCliArchiveTests` (Data/archive-*.json) and `WorkspacesFinishedTests`: `dotnet test -c Release --filter "AC=finished.filter|AC=finished.list|AC=finished.search|AC=finished.states"`.

### finished.live  [agent]
- Preconditions: the fixture of "Finished workshops" above; the app launched on it with that CLI, `CheckEnter`
  clicked.
- Steps:
  1. `NavWorkspaces`, click `WorkspacesFilter-Finished` -> `FinishedRow-<done>` above `FinishedRow-<gone>` (tree of
     `WorkspaceGroup-today`), `FinishedResult-*` "✓ 已合併" / "✕ 已放棄", `FinishedReason-<gone>` "原因：verify
     finished", `FinishedClosed-*` "HH:mm".
  2. Type part of one title into `FinishedSearch` -> only that row; Esc in the box -> both rows.
  3. `FinishedOpen-<gone>` -> the read-only detail as [detail.md](detail.md) finished.detail says; `DetailBack` ->
     `WorkspacesFilter-Finished` still selected.
  4. `FinishedOpen-<done>` -> `DetailResult` "已合併"; 驗收 shows the archived results.
- Evidence: tree.txt and a screenshot per step.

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

### workspaces.new-task-send / workspaces.new-task-first-message / workspaces.new-task-unavailable / workspaces.empty-text  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (WorkspacesNewTaskTests, NewTaskTests,
  ChatsNewTaskTitleTests, ChatPanelFirstMessageTests).

### workspaces.pending-row / workspaces.pending-to-workspace / workspaces.pending-failed / workspaces.pending-waiting / workspaces.pending-remove / workspaces.pending-kept / workspaces.pending-retry-resend  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (WorkspacesPendingRowTests, NewTaskTests,
  NewTaskHistoryTests, RetryResendTests).

### workspaces.new-task-live  [agent]
- Preconditions: as chats.page ([chats.md](chats.md)): a throwaway repository with sforge set up, the app on it with a
  real, logged-in claude and `--claude-args` of [chat-panel.md](chat-panel.md).
- Steps:
  1. Come to the page from another page (`NavInbox`, then `NavWorkspaces`) -> the focused element is `NewTaskBox`
     (UIA `FocusedElement`).
  2. Type a small change (`scripts/send-keys.ps1 -ProcessId <app> -Text ...`), then `-Keys Ctrl+Enter` -> at once
     `PendingRow-<sid>` in `WorkspaceGroup-running` with `PendingStatus-<sid>` 正在建立工作區… and `PendingTime-<sid>`
     剛剛送出; `ChatWebView` shows the chat; `NewTaskBox` is empty and still focused.
  3. The agent calls EnterWorktree -> within a second `PendingRow-<sid>` is replaced by `WorkspaceRow-<id>` reading
     執行中, before the first turn ends; on `NavChat`, `ChatRow-<sid>` is titled with the request and has
     `ChatWorkspaceChip-<sid>`.
  4. Clean up: `sforge abandon <id> --yes --reason verify` -> the row is gone.
- Evidence: trees of `WorkspaceGroup-running` and `NewTaskPanel`, the focus reads, screenshots.

### workspaces.new-task-look  [manual]
- The developer compares, in light and dark, the box, the three kinds of new task's row and the empty page with
  `.sforge/scratch/workspaces-new-task-v1.html` of the task that added them; the agent gives the `sforge ui tree` of
  `NewTaskPanel` and `WorkspaceGroup-<key>` beside it.

### workspaces.state-before-hook  [auto]
- Evidence: `dotnet test -c Release --filter "AC=workspaces.state-before-hook"` (WorktreeLinkTests). The live check is
  chats.link-live ([chats.md](chats.md)).

### workspaces.badges  [auto]
- Evidence: `dotnet test -c Release --filter "AC=workspaces.badges"` (WorkspaceBadgesTests, InboxBuilderTests). The
  live check of the badges is step 3 of inbox.live (inbox.md).

### workspaces.app-agent / workspaces.terminal-mark / agent-state.both-agents / agent-state.leftover / agent-state.failure-restored  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (AppAgentStateTests, WorkspaceStatusTests,
  RestoredFailureTests).

### agent-state.terminal-sessions / agent-state.own-ids / agent-state.resumed-in-terminal / agent-state.both-active / cli.list-sessions / workspaces.relist-active / workspaces.quiet-relist / workspaces.quiet-after-run  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (TerminalSessionsTests, TerminalSessionsPlacesTests,
  RelistTests, QuietListTests).

### agent-state.visiting-chat / agent-state.real-terminal-kept  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (VisitingChatTests, VisitingChatPlacesTests).

### agent-state.visiting-live  [agent]
- Preconditions: as agent-state.live-working.
- Steps:
  1. One chat runs `sforge start` for C, enters it with EnterWorktree, then does the same for D (no subagents: claude
     refuses EnterWorktree in one) -> no `WorkspaceTerminal-<C>` or `WorkspaceTerminal-<D>`, idle and at work.
  2. `WorkspaceChat-<D>` -> the panel shows the chat, titled as C.
- Evidence: UI trees, screenshots, `sforge list --json` (D names the chat's session).

### agent-state.live-two-agents  [agent]
- Preconditions: a workspace A in the probe repository, a CLI whose list has `sessions`, the app launched as for
  agent-state.live-working, and a real claude in A through `terminal-claude.ps1` (the verify skill's Helpers) with
  `--setting-sources project --strict-mcp-config --model haiku --permission-mode default --plugin-dir <the sforge plugin folder>`.
  A headless claude does not do: `claude agents` never lists it as waiting.
- Steps:
  1. The terminal's claude is asked for `git commit --allow-empty -m probe` -> `WorkspaceState-<A>` and `DetailState` 等你,
     `WorkspaceTerminal-<A>` shows, `NowText` agent 在終端機等你回覆，請回到終端機, `InboxTerminal-<A>` in the inbox.
  2. The app's agent answers a short message -> the same as before it. While it works the row stays 等你 and the composer
     does not warn; after it the composer warns.
  3. The terminal's prompt is answered and its turn ends -> 閒置 everywhere and `InboxTerminal-<A>` is gone.
- Evidence: the readings, `sforge list --json` of the same moment, screenshots.

### agent-state.live-interrupt  [agent]
- Preconditions: as agent-state.live-two-agents; the app's window in front and not touched (its activation is itself a
  refresh trigger).
- Steps:
  1. The terminal's claude writes a long text (執行中 with `WorkspaceTerminal-<A>`), then Esc -> `WorkspaceState-<A>` and
     `DetailState` 閒置 within 15 s.
  2. The same, then stop the process of `pid.txt` by its id -> the same.
- Evidence: the readings with their times.

### agent-state.live-own-ids  [agent]
- Preconditions: as agent-state.live-working.
- Steps:
  1. A message, `/clear`, another message in the app's conversation -> no `WorkspaceTerminal-<A>`, no `InboxTerminal-<A>`,
     no warning in the composer, while the list names a session id that is not the folder name under `sessions`.
  2. Close the app, start it with the same data folder, and send another message -> the same.
- Evidence: the list, the readings.

### agent-state.live-older-cli  [agent]
- Preconditions: a CLI with `doctor` whose list has no `sessions` (0.3.0-alpha1). 0.2.0 has no `doctor`, so the app stops at
  the environment check with it: to try its list, give `--sforge` an adapter exe that runs 0.2.0 for `list` and a newer
  one for everything else.
- Steps:
  1. A terminal's claude works in a workspace without an app session -> 執行中 with `WorkspaceTerminal-<id>`.
  2. In another one the app's agent works, then 停止 -> 執行中, then 閒置, while the list still says running.
- Evidence: the readings, `sforge list --json`.

### agent-state.live-working  [agent]
- Preconditions: a workspace A in the probe repository, the app launched as [chat-panel.md](chat-panel.md) says (its
  `$claudeArgs` loads the plugin with `--plugin-dir`): the hooks then write A's state file, as they do for a developer
  who has the plugin.
- Steps:
  1. `WorkspaceChat-<A>`, ask for the numbers 1 to 6000 (haiku finishes 1 to 1500 before the readings) -> the page's `chat-state`, `WorkspaceState-<A>` and
     `DetailState` read 執行中 (A is in `WorkspaceGroup-running`), `NowText` agent 正在工作, no `WorkspaceTerminal-<A>`.
  2. 停止 -> 閒置 in all of them (a CLI without `sessions` still lists running for A).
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
warning-red line above the kept rows / disabled: the new-task box and 「開始」 without Claude Code, with
`NewTaskUnavailableText`. A new task's row is running, failed or waiting. 已結束 has its own loading, empty and error
texts (the same AutomationIds), the too-old-CLI line, and the no-match box.

## Gotchas
- An interrupted turn and a killed claude leave `running` in the session's state file for good (no Stop hook runs). A CLI
  that lists `sessions` asks claude and says idle. An older one keeps saying running (or waiting, when the turn waited for a permission): the app is still right about
  its own agent, but shows a terminal's leftover as 執行中 (or 等你) until its own agent has a later turn.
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
- `NewTaskBox` takes the focus when it becomes visible: clicking `NavWorkspaces` while the page already shows leaves the
  focus on the rail item.
- `send-keys.ps1 -Text` once typed a stray character into `NewTaskBox` ("thedline" for "the line"); read the box before
  Ctrl+Enter when the exact text matters. The row and the chat keep what was typed.
- New task's rows are in `sforge ui tree --id WorkspaceGroup-<key>`, in a list before the workspaces' rows.
