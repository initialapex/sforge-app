# Workspace list (screen B) and the state hub

The 工作區 page has two columns: the list (`WorkspacesListPane`, 300 wide, 248 in a window below 1100) and, right of it, what is
selected: a workspace's content ([detail.md](detail.md)), a conversation ([conversation.md](conversation.md)), or nothing yet with
看第一件等你的 (`WorkspacesShowWaiting`). The page keeps its selection, scroll positions and unsent text while another page shows.

The list shows every unfinished workspace that `sforge list --json` reports, grouped 等你 (waiting), 停下來了 (paused), 執行中
(running), 閒置 (idle) in that order, each group with its count; an empty group is left out. 等你 has the order and the rules of
[waiting.md](waiting.md), also for a chat without a workspace that waits. When nothing waits and no agent stopped, a line says
✓ 沒有事等你 (`WorkspacesNothingWaiting`).

A row has at most three lines:

- the title (cut with …);
- for one that waits or stopped, the reason, beside it 有草稿 when something typed for it was not sent; while an answer counts
  down 將送出：<option> · N 秒後送出, and after a send that failed 回答沒送出：… in the error color;
- the state and time: how long it waits, or 執行中 / 閒置 / 可以收尾 / 已停止（錯誤） and when the agent was last at work; and 「開啟」
  and 「對話」, or 「復原」 alone during a countdown ([ask.md](ask.md)).

Everything else is in its tooltip: the whole title, the id, the reason, 另有 …, the agent's last words, the type, "驗證 4/6", the
time, and 終端機 when a terminal's agent was the last one at work (not for the app's own). What can be done about the matter
(收尾, 重新啟動, 不用處理, 開啟 PR) is in the content ([detail.md](detail.md)).

A click on the row, Enter or 「開啟」 (`WorkspaceOpen-<id>`) shows the content, on the tab where the matter is handled; 「對話」
(`WorkspaceChat-<id>`) shows the conversation in its place. The arrows, Home and End move the focus only, Right and Left between a
row and its buttons; the list is one Tab stop. When the selected workspace ends, the right side goes back to nothing selected and
the Snackbar says <title> 已結束.

With a repository group open ([groups.md](groups.md)) 等你 holds what waits in every repository, each row with its repository's name.
Below it every repository has a section in the group's order: stopped, running, idle, without titles. Its header is a button that
folds it: name, 目前 on the current one, 等你 N 在上面, and folded what it holds ("1 執行中 · 2 閒置"); 全部收合 / 全部展開
(`WorkspaceReposToggleAll`) does all. What is folded is kept over a restart. A repository without work or that cannot be read says
so in the header, the latter with a way to fix it. Of more than three idle rows the first two show, behind 再顯示 N 個閒置. Opening a row
makes its repository the current one ([groups.md](groups.md)). 已結束 lists the finished workshops of all repositories by day, each row
with its repository; the search finds that name too, and a line names a repository whose archive could not be read.


The state: `WorkspaceAttention.Of` (Sforge.App.Core/Hub) is the one rule of the row and of the state sentence
over the content ([stage.md](stage.md)). The first that applies: a prompt of the app's agent, its failure, a mockup stop, a spec stop, a visiting or a
terminal's agent that waits, Open questions that can be answered now (not while the agent itself asks them), manual cases
not judged at HEAD from phase verify on once no lead or agent works, their results not told to the lead (all 等你, the others also while an
agent works), then 執行中, merged (可以收尾, in
等你), an open PR that the app knows ([wait-card.md](wait-card.md), 等你), then 停下來了 when the app's agent ended its turn by itself, else 閒置.

Whose agent: `WorkspaceStatus.Of` answers it for that rule and the tooltip's 終端機 and time.
The app's agent while it waits for the developer or has failed, then a terminal's agent that waits, then the app's agent
while it works, then a terminal's that works. When nobody works, 終端機 and the time are of whoever was active
last. The row follows the app's agent at once, without a new list. A chat linked on entering the worktree is the
workspace's app agent from that moment, before any hook wrote its session file.

Which agent is a terminal's: the list names each workspace's sessions (`sessions`, CLI after 0.3.0-alpha1). The app leaves
out its own by claude session id (the id it started, and every id its claude reported: `/clear` gives a new one) and takes
the most urgent of the rest. Its own id counts as a terminal's only when it is active later than the app's agent was
(`claude --resume` in a terminal). A list without `sessions` has one state per workspace: with an app session it counts
as a terminal's only when it is newer than that session's last activity.

A chat of the app that went into another workspace's worktree is that workspace's visitor (`WorkspaceSessions.VisitorOf`)
while its newest entry in the list is there; it still belongs to its first workspace, whose row shows its state too. In the
visited one it comes after the workspace's own agent and a terminal's: 執行中 or 等你 without 終端機 in the tooltip and without
the reason agent 在終端機等你. 「對話」 opens the visiting chat until the workspace has a conversation of its own.

The header shows 工作區 with the count, 「重新整理」 (F5) and the filter. Before the first list the page reads "正在讀取工作區…"; with no
workspace and no new task's row "這個 repo 沒有還沒結束的工作區。"; a failed list shows "無法讀取工作區：<message>" in warning red
above the last rows, which stay.

New task: until its chat links to a workspace ([chats.md](chats.md)), each has a row `PendingRow-<sid>` before the workspaces
of its group, newest first, counted in the group and the header. It shows the request's first line (all of it in the tooltip), a
status line, its state with "剛剛送出" or "N 分鐘前送出" (then hours, days), and 「對話」, which the row itself opens too. Its state
comes from the chat: running while a turn runs and nothing waits for an answer (執行中, 正在建立工作區…); claude failed to start
(first in 等你, 已停止（錯誤）, "無法建立工作區：<claude's last stderr line>"; 「再試一次」 in the conversation restarts the same
session and, since its claude never answered, sends the first message again, which the chat still holds once);
a prompt -> 等你; its turn ended -> 停下來了 ("agent 停下來了，還沒有建立工作區"); after 停止 閒置
("還沒有建立工作區。看對話了解原因。"). 「移除」 in the header of its conversation (not while running) drops only the row, without
asking: the right side goes back to nothing selected and the chat stays on the 對話 page. Once the chat is linked and the list has
the workspace, the row becomes `WorkspaceRow-<id>`, still selected and with the keyboard focus if it had it. `IsNewTask` and 移除
(`PendingTaskRemoved`) are kept in the session history, so the rows survive a restart. A request over several repositories goes
into any one of them; its agent opens the others with `open_task` ([open-task.md](open-task.md)), and once all were opened and the
turn ended the first chat's row leaves the list.

已結束 (finished workshops): the filter under the title (進行中 at every start and for another repository). It lists every archived
task of `sforge archive list --json` (run in the main checkout with the exe of the environment check), newest closed first,
grouped 今天 / 昨天 / 本週稍早 (from Monday of this week) / by month, each with its count. A row shows the title and the
result (✓ 已合併 / ✓ 已發佈 in ok green, ✕ 已放棄 muted) with the closing time ("HH:mm" today, else "MM/dd（週）HH:mm"), in a group
after the repository's name; the tooltip adds the id, type, the reason of an abandoned one ("原因：…"), the PR and "歷時 …".
「開啟」, or the row, shows the read-only content ([detail.md](detail.md)); there is no chat. Each of the two lists keeps its scroll
position while the app runs. The archive is read the first time 已結束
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
waits it also runs 10 s after the last run ended, because an interrupted turn or a killed claude writes no file. While the
main window is not the active one (also when it is visible on another screen) and no terminal's agent waits, that is 30 s;
when the window becomes active, every repository of the group that has such an agent lists at once. That run
shows no "正在更新…", and reads no details when nothing changed.

The hub also holds, per listed workspace, its details (`HubState.Details`, a `WorkspaceDetail` by workspace id): the
whole `sforge req show --json` view and `sforge verify list --json` view (CLI 0.3.0 or later; an older exe gives
TooOld), the time of the last read and the error of the last read when it failed (the views stay). The workspace detail
([detail.md](detail.md)) reads them, and so do the rows. `WorkspaceDetailSource` runs both commands in the
workspace's worktree when the workspace is new or its list row changed; `verify list` only for every list of a
workspace in phase verify, integrate or pr; both 300 ms after the last event of a burst of `.sforge/req.md`, `review-replies.md`, `review-stop.json` or
`review-stop-answers.json`, only
`verify list` after a `.sforge/verify.json` event (which runs no `sforge list`); both on
`IWorkspaceDetailSource.RefreshDetailAsync(id)`. At most 4 processes run at once, reads of one workspace never
overlap and queue one more; there is no periodic re-read. Every read also reads the review stops and their answers
(`WorkspaceDetail.Stops`, `StopAnswers`), and an answer given in the app reaches the hub at once. A detail leaves with its workspace or repository.

## Entry points
- `NavWorkspaces` in the rail; F8 and a notice, which open what waits ([waiting.md](waiting.md), [notices.md](notices.md)); a start from
  the start page or an issue, which shows the new task's conversation.
- Changes made by `sforge` in a terminal (start, state, phase, abandon, close) show without a click.

## AutomationIds

`<k>` is `<id>`, the workspace id, or `<sid>`, the chat's session id; in a group `<r>-<id>` and `<r>-<sid>`. All rows and headers are
list items of `WorkspacesListBox`, one after the other.

| AutomationId | What it is |
|---|---|
| `WorkspacesListPane`, `WorkspacesPageTitle`, `WorkspacesCount` | The left column, its title and the number of rows |
| `WorkspacesRefresh` | 重新整理; its tooltip adds "剛剛更新" / "N 分鐘前更新" / "正在更新…" |
| `WorkspacesFilter-Active`, `WorkspacesFilter-Finished` | The 進行中 / 已結束 radio buttons (UIA SelectionItemPattern.IsSelected) |
| `WorkspacesLoading`, `WorkspacesEmpty`, `WorkspacesError` | The three page states (only the one shown is in the tree) |
| `WorkspacesNothingWaiting` | ✓ 沒有事等你… |
| `WorkspacesApplyOrder` | 順序有更新, only while a list in use hides a new order |
| `WorkspacesListBox` | The list |
| `WorkspaceGroup-<key>`, `WorkspaceGroupTitle-<key>`, `WorkspaceGroupCount-<key>` | A group's header, key `waiting`, `paused`, `running` or `idle`; in a group of repositories only `waiting`; in 已結束 a closing day, `today`, `yesterday`, `week` or `yyyy-MM` |
| `WorkspacesNextWaiting` | 下一件 F8, in the header of 等你 |
| `WorkspaceRow-<k>`, `WorkspaceTitle-<k>`, `WorkspaceReason-<k>`, `WorkspaceState-<k>` | A workspace's row, its title, why it waits, its state and time |
| `WorkspaceDraft-<k>` | 有草稿: something typed for it was not sent |
| `WorkspaceOpen-<k>`, `WorkspaceChat-<k>` | 「開啟」, 「對話」; the one that shows on the right is filled |
| `WorkspaceUndo-<k>` | 「復原」 in their place while an answer counts down |
| `WorkspaceChatRow-<k>`, `WorkspaceTitle-<k>`, `WorkspaceReason-<k>`, `WorkspaceChat-<k>` | A chat without a workspace that waits |
| `PendingRow-<k>`, `PendingTitle-<k>`, `PendingStatus-<k>`, `PendingState-<k>`, `PendingChat-<k>` | A new task's row; `PendingState` "執行中 · 剛剛送出" |
| `PendingRemove-<k>` | 「移除」, on the right in the header of its conversation (not while it runs) |
| `WorkspaceRepo-<r>`, `WorkspaceRepo{Title,Toggle,State,Counts,Fix,More,MoreRow}-<r>`, `WorkspacesError-<r>`, `WorkspaceReposToggleAll` | Group only: a section and its parts (the Name of the toggle ends in 已展開 / 已收合) |
| `FinishedSearch`, `FinishedNoMatch`, `FinishedSearchClear` | 已結束 only: the search box, the no-match text and its 「清除搜尋」 |
| `FinishedRow-<k>`, `FinishedTitle-<k>`, `FinishedResult-<k>`, `FinishedOpen-<k>` | A finished row, "✓ 已合併 · 05:58" and 「開啟」 |
| `WorkspacesNoneSelected`, `WorkspacesShowWaiting` | The right side while nothing is selected, and 看第一件等你的 |

What stands only in a row's tooltip is read with [scripts/read-tooltip.ps1](../scripts/read-tooltip.ps1).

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
`sforge ui click CheckEnter`, `sforge ui click NavWorkspaces`, then `sforge ui wait WorkspacesCount --match "." --timeout 30`.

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

### workspaces.split / workspaces.list-width / workspaces.row / workspaces.answer-right / workspaces.keys / workspaces.waiting-top / workspaces.single-repo-chat / workspaces.next-waiting / workspaces.repo-check / workspaces.finished / workspaces.pending  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (WorkspacesPageTests, with NewTaskStartTests and WorkRowsTests).

### workspaces.review-stop / workspaces.same-rule / review-stop.shared-state  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (ReviewStopPlacesTests, which compares the list and the
  content; SharedReviewStopTests on a real temporary folder).

### workspaces.review-stop-live  [agent]  (not driven yet)
- Preconditions: a group of two fixture repositories ([groups.md](groups.md)), one with a workspace without a stop and
  without an agent; the app launched with `--group`, `CheckEnter` clicked.
- Steps:
  1. Write a spec-final stop into the workspace's `.sforge/review-stop.json` (format in [detail.md](detail.md)) -> within
     a few seconds the row stands under `WorkspaceGroup-waiting` with `WorkspaceReason-<r>-<id>` 等你審查規格，準備定稿,
     `NavWorkspacesCount` one more, and with the workspace open `status-sentence` 審查規格，準備定稿.
  2. `WorkspaceOpen-<r>-<id>` -> the content on its 規格 tab.
  3. Write the answer into `review-stop-answers.json` -> 閒置 again in the list, the count one less.
- Evidence: UI trees and screenshots of the list and the content.

### cli.archive / finished.filter / finished.list / finished.search / finished.states  [auto]
`SforgeCliArchiveTests` (Data/archive-*.json) and `WorkspacesFinishedTests`: `dotnet test -c Release --filter "AC=finished.filter|AC=finished.list|AC=finished.search|AC=finished.states"`.

### finished.live  [agent]
- Preconditions: the fixture of "Finished workshops" above; the app launched on it with that CLI, `CheckEnter`
  clicked.
- Steps:
  1. `NavWorkspaces`, click `WorkspacesFilter-Finished` -> `FinishedRow-<done>` above `FinishedRow-<gone>` under
     `WorkspaceGroup-today`, `FinishedResult-*` "✓ 已合併 · HH:mm" / "✕ 已放棄 · HH:mm", 原因：verify finished in the tooltip of
     `FinishedRow-<gone>`.
  2. Type part of one title into `FinishedSearch` -> only that row; Esc in the box -> both rows.
  3. `FinishedOpen-<gone>` -> the read-only content as [detail.md](detail.md) finished.detail says; the list stays on 已結束.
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

### workspaces.rows / workspaces.page-states / app.workspace-source  [auto]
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
  real, logged-in claude and `--claude-args` of [conversation.md](conversation.md).
- Steps:
  1. On the start page type a small change (`scripts/send-keys.ps1 -ProcessId <app> -Text ...`), then `-Keys Ctrl+Enter` -> the
     workspaces page with `PendingRow-<sid>` under `WorkspaceGroup-running`, `PendingStatus-<sid>` 正在建立工作區… and
     `PendingState-<sid>` 執行中 · 剛剛送出; `ChatWebView` shows the chat with the keyboard in its message box.
  2. The agent calls EnterWorktree -> within a second `PendingRow-<sid>` is replaced by `WorkspaceRow-<id>` reading
     執行中, still selected, before the first turn ends; on `NavChat`, `ChatRow-<sid>` is titled with the request and has
     `ChatWorkspaceChip-<sid>`.
  3. Clean up: `sforge abandon <id> --yes --reason verify` -> the row is gone.
- Evidence: trees of `WorkspacesListBox`, the focus reads, screenshots.

### workspaces.state-before-hook  [auto]
- Evidence: `dotnet test -c Release --filter "AC=workspaces.state-before-hook"` (WorktreeLinkTests). The live check is
  chats.link-live ([chats.md](chats.md)).

### workspaces.badges  [auto]
- Evidence: `dotnet test -c Release --filter "AC=workspaces.badges"` (WorkspaceBadgesTests, InboxBuilderTests): the
  reasons of the rows. Live: overview-one-list.live-single ([waiting.md](waiting.md)).

### workspaces.repo-sections / workspaces.single-repo / workspaces.finished-group / new-task.repo-choice / new-task.dispatched  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (OneListWorkspacesTests, WorkspacesGroupTests, WorkspacesViewTests,
  GroupArchiveTests, DispatchedTaskTests).

### workspaces.group-live  [agent]
- Preconditions: the group fixture of [groups.md](groups.md), entered, with one idle workspace more in beta (`sforge start` there).
- Steps:
  1. `NavWorkspaces` -> the 8 rows that wait under `WorkspaceGroup-waiting`, then `WorkspaceRepo-alpha/repo` without rows and
     `WorkspaceRepo-beta/repo` with the idle one.
  2. `WorkspaceRepoToggle-beta/repo` -> its Name ends in 已收合, the row leaves the tree, `WorkspaceRepoCounts-beta/repo` says
     1 閒置; again -> it is back.
  3. 800 px wide -> the count beside the title is whole and nothing scrolls sideways.
- Evidence: UI trees, screenshots at 1280 and 800 wide.

### workspaces.app-agent / workspaces.terminal-mark / agent-state.both-agents / agent-state.leftover / agent-state.failure-restored  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (AppAgentStateTests, WorkspaceStatusTests,
  RestoredFailureTests).

### agent-state.terminal-sessions / agent-state.own-ids / agent-state.resumed-in-terminal / agent-state.both-active / cli.list-sessions / workspaces.relist-active / workspaces.quiet-relist / workspaces.quiet-after-run  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (TerminalSessionsTests, TerminalSessionsPlacesTests,
  RelistTests, QuietListTests).

### lists.background-interval / lists.foreground-return  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (BackgroundListTests).

### lists.background-rate  [agent]
- Preconditions: the repository of `waiting-fixture.ps1`; in its workspace C, `sforge state set running` with
  `CLAUDE_CODE_SESSION_ID=waiting-fixture-verify` (no transcript has that id, so the CLI keeps the state). The app launched on it and entered.
- Steps:
  1. `scripts/count-lists.ps1 -ProcessId <pid> -Minutes 3 -Minimize` -> at most 9 runs, `in front at any look: False`.
  2. The window restored and in front (`window-frame.ps1 restore`, `window.ps1 -Action front`) -> a new `sforge list` within 3 s.
- Evidence: the script's output. Three minutes, because one holds only two or three runs.

### agent-state.visiting-chat / agent-state.real-terminal-kept  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (VisitingChatTests, VisitingChatPlacesTests).

### agent-state.visiting-live  [agent]
- Preconditions: as agent-state.live-working.
- Steps:
  1. One chat runs `sforge start` for C, enters it with EnterWorktree, then does the same for D (no subagents: claude
     refuses EnterWorktree in one) -> no 終端機 in the tooltip of C or D, idle and at work.
  2. `WorkspaceChat-<D>` -> the right side shows the chat, titled as C.
- Evidence: UI trees, screenshots, `sforge list --json` (D names the chat's session).

### agent-state.live-two-agents  [agent]
- Preconditions: a workspace A in the probe repository, a CLI whose list has `sessions`, the app launched as for
  agent-state.live-working, and a real claude in A through `terminal-claude.ps1` (the verify skill's Helpers) with
  `--setting-sources project --strict-mcp-config --model haiku --permission-mode default --plugin-dir <the sforge plugin folder>`.
  A headless claude does not do: `claude agents` never lists it as waiting.
- Steps:
  1. The terminal's claude is asked for `git commit --allow-empty -m probe` -> `WorkspaceState-<A>` 等你, `status-text` 需要你,
     the tooltip says 終端機, `status-sentence` agent 在終端機等你回覆，請回到終端機, `WorkspaceReason-<A>` agent 在終端機等你.
  2. The app's agent answers a short message -> the same as before it. While it works the row stays 等你 and the composer
     does not warn; after it the composer warns.
  3. The terminal's prompt is answered and its turn ends -> 閒置 everywhere and `WorkspaceReason-<A>` is gone.
- Evidence: the readings, `sforge list --json` of the same moment, screenshots.

### agent-state.live-interrupt  [agent]
- Preconditions: as agent-state.live-two-agents; the app's window in front and not touched (its activation is itself a
  refresh trigger).
- Steps:
  1. The terminal's claude writes a long text (執行中, 終端機 in the row's tooltip), then Esc -> `WorkspaceState-<A>` and
     `status-text` 閒置 within 15 s.
  2. The same, then stop the process of `pid.txt` by its id -> the same.
- Evidence: the readings with their times.

### agent-state.live-own-ids  [agent]
- Preconditions: as agent-state.live-working.
- Steps:
  1. A message, `/clear`, another message in the app's conversation -> no 終端機 in the row's tooltip, no `WorkspaceReason-<A>`,
     no warning in the composer, while the list names a session id that is not the folder name under `sessions`.
  2. Close the app, start it with the same data folder, and send another message -> the same.
- Evidence: the list, the readings.

### agent-state.live-older-cli  [agent]
- Preconditions: a CLI with `doctor` whose list has no `sessions` (0.3.0-alpha1). 0.2.0 has no `doctor`, so the app stops at
  the environment check with it: to try its list, give `--sforge` an adapter exe that runs 0.2.0 for `list` and a newer
  one for everything else.
- Steps:
  1. A terminal's claude works in a workspace without an app session -> 執行中, with 終端機 in the row's tooltip.
  2. In another one the app's agent works, then 停止 -> 執行中, then 閒置, while the list still says running.
- Evidence: the readings, `sforge list --json`.

### agent-state.live-working  [agent]
- Preconditions: a workspace A in the probe repository, the app launched as [conversation.md](conversation.md) says (its
  `$claudeArgs` loads the plugin with `--plugin-dir`): the hooks then write A's state file, as they do for a developer
  who has the plugin.
- Steps:
  1. `WorkspaceChat-<A>`, ask for the numbers 1 to 6000 (haiku finishes 1 to 1500 before the readings) -> `WorkspaceState-<A>`
     執行中 (A stands under `WorkspaceGroup-running`), `status-text` 進行中 with lead 接著處理中, no 終端機 in the tooltip.
  2. 停止 (`chat-stop`) -> 閒置 in both (a CLI without `sessions` still lists running for A).
  3. Ask for `git commit --allow-empty -m probe` -> 等你 and 需要你, `status-sentence` lead 要執行指令，等你允許.
- Evidence: the readings, `sforge list --json`, screenshots.

### agent-state.live-failure  [agent]  (not driven yet)
- Preconditions: `--claude-args "--no-such-option"` and a new data folder; a message was sent to A.
- Steps:
  1. `ChatRow-ws-<A>` 失敗, `WorkspaceState-<A>` 已停止（錯誤）, `status-text` lead 異常結束 with 結束代碼 1 and
     `status-go` 看原因, `WorkspaceReason-<A>` 執行失敗（exit code 1）.
  2. Close the app and start it with the same data folder -> the same.
  3. `DetailRestart` -> a new attempt, which fails again.
  4. `DetailDismiss` -> the reason goes and every place says 閒置, also after another restart.
- Evidence: UI trees, the page's text, screenshots.

### agent-state.live-terminal  [agent]
- Preconditions: a workspace of the fixture without an app session.
- Steps:
  1. `sforge state set running`, then `waiting` inside it -> `WorkspaceState-<id>` and `status-text` follow, the row's
     tooltip says 終端機; waiting also gives `WorkspaceReason-<id>` agent 在終端機等你.
- Evidence: the readings.

### workspaces.list  [agent]
- Preconditions: a fixture repository with workspaces A (untouched) and B (`state set waiting`, `phase set target`
  inside it); the app launched with `--repo <fixture> --sforge <0.3.0 or later> --locale zh-TW` and a new
  `--data-dir`; `CheckEnter` clicked.
- Steps:
  1. `NavWorkspaces` -> `sforge ui read WorkspacesPageTitle` "工作區", `WorkspacesCount` "2".
  2. `sforge ui tree --id WorkspacesListBox` -> `WorkspaceRow-<B>` under `WorkspaceGroup-waiting`, `WorkspaceRow-<A>` under
     `WorkspaceGroup-idle`, no `WorkspaceGroup-running`.
  3. Row B -> title, `WorkspaceReason-<B>` agent 在終端機等你, `WorkspaceState-<B>` "剛剛" (or "N 分"). Row A -> title and
     "閒置", no reason. The tooltips -> B: id, "feat · 鎖定測試 2/6 · 剛剛開始等 · 終端機"; A: id, "feat · 規格 1/6".
  4. Compare with `sforge list --json` run in the fixture in the same run.
- Evidence: tree.txt of the page, `list.json`, a screenshot.

### workspaces.live-update  [agent]
- Preconditions: the app of workspaces.list still open on the list; do not click in the app during steps 1-4, and keep the
  pointer off the list, which holds its rows while it is used.
  Bring the app window to the front before step 1 and leave it there: window activation is itself a refresh
  trigger, so an activation during steps 1-4 would hide whether file events did the update.
  1. `sforge start` workspace C in the fixture -> within 3 s `WorkspaceRow-<C>` stands under `WorkspaceGroup-idle` and
     `WorkspacesCount` reads "3" (`sforge ui wait WorkspacesCount --match "^3$" --timeout 3`).
  2. `sforge state set running` inside C -> within 3 s C stands under `WorkspaceGroup-running`
     (`sforge ui wait WorkspaceState-<C> --match "^執行中" --timeout 3`), with 終端機 in its tooltip.
  3. `sforge phase set target` inside A -> within 3 s its tooltip reads 鎖定測試 2/6.
  4. `sforge abandon` A, B and C (`--yes`) -> within 3 s each row is gone: `sforge ui wait` only waits for a
     control to appear or match, so after each abandon `sforge ui wait WorkspacesCount --match "^2$" --timeout 3`
     (then `^1$`, then `sforge ui wait WorkspacesEmpty --match "." --timeout 3`), and
     `sforge ui read WorkspaceRow-<id>` fails with "No control".
  5. Click `WorkspacesRefresh`, then read its tooltip -> 剛剛更新; the page stays empty.
- Evidence: tree.txt after each step, screenshots after steps 1, 2 and 4.

## States
default: grouped rows / loading: "正在讀取工作區…" before the first list / empty: the empty text / error: the
warning-red line above the kept rows. 已結束 has its own loading, empty and error texts (the same AutomationIds), the
too-old-CLI line, and the no-match box. The right side: nothing selected (`WorkspacesNoneSelected`, its text follows the state of
the list), the content, or a conversation.

## Gotchas
- An interrupted turn and a killed claude leave `running` in the session's state file for good (no Stop hook runs). A CLI
  that lists `sessions` asks claude and says idle. An older one keeps saying running (or waiting, when the turn waited for a permission): the app is still right about
  its own agent, but shows a terminal's leftover as 執行中 (or 等你) until its own agent has a later turn.
- `sforge ui screenshot` copies the screen: while Windows is locked the file shows the lock screen, although clicks and
  readings work. Look at every screenshot before using it.
- A workspace with no session yet has `stateUpdatedAt: null`: no 終端機 and no time in its tooltip is right, not a bug.
- `sforge state set` writes the state of the session in `CLAUDE_CODE_SESSION_ID`; inside a Claude Code session that
  is your own session's file in that workspace. Use it only in the fixture.
- `WorkspacesCount` is collapsed while the first list runs, so `ui wait WorkspacesCount --match "."` waits for the
  real count.
- `sforge ui tree --id WorkspaceGroup-<key>` shows only the header: the rows are its siblings in `WorkspacesListBox`. Read
  the whole list and take the rows between two headers.
- Relative times are recomputed on every hub change (at least every 60 s), so a time can lag up to a minute.
