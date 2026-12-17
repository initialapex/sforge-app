# Workspace detail (screen D)

The 開啟 button of a workspace row (`WorkspaceOpen-<id>`) shows that workspace's detail page in the main area; the
工作區 rail item stays selected. 「‹ 工作區」 (`DetailBack`) goes back to the list, and so does a mouse click on the
already selected 工作區 rail item. Every opening picks the first tab by phase: spec opens 規格, verify opens 驗收,
every other phase opens 概要; a hub change keeps the tab the developer chose. Opening asks the hub's details source
for a fresh read (`IWorkspaceDetailSource.RefreshDetailAsync`); everything on the page comes from the hub: the
workspace's row of `sforge list` and its details (`sforge req show --json`, `sforge verify list --json`).

Header: the title, the state dot and label (the same as the row in the list, [workspaces.md](workspaces.md)), 「開啟資料夾」 (File Explorer on the
worktree), 「開終端機」 (Windows Terminal, or PowerShell when wt is missing, in the worktree, no command) and the red-outlined
「放棄」 (below), the id,
the branch, a type chip, and the six labelled segments spec..pr (a phase outside the six fills none). Tab badges:
規格 "N 待決定" (Open entries), 驗收 "N 等你檢查" (manual cases without a result at HEAD, phase verify only) and
"N 未通過" (cases whose latest result at HEAD is FAIL).

- 概要: the 現在 card shows the first that applies: a permission prompt of the app's agent; the app's agent failed ->
  "agent 意外結束了，等你處理" with its time and 「看記錄」 (the conversation at its end); a terminal's agent waits -> "agent 在終端機等你回覆，請回到終端機"
  with "最後更新 …", no button; Open entries not locked by `after:` -> "等你決定 N 項" with 「到規格」; phase verify
  with manual cases without a result at HEAD -> "等你手動檢查 N 個 case" with 「開始驗收」; the app's agent works -> "agent 正在工作"; a terminal's works -> "agent 正在工作
  （終端機）"; else "agent 閒置中，沒有等你的事". Then 目標 (Goal), three numbers (Decisions, 待決定, 驗收 case 通過
  "passed at HEAD / all"; Decisions and 待決定 open 規格, the last opens 驗收), and Progress: the top-level steps, the
  current step's top-level step expanded; current = the first step marked doing, else the req's next step; ☑ done,
  — n/a, ☐ todo, ▶ current with the step's note in orange.
- 規格 (native WPF; F replaces it in v0.2): Goal, Open as the inbox's decision group (the shared card of
  `Views/DecisionCards.xaml`, the same `DecisionGroupViewModel`, hub draft and send message as the inbox,
  [inbox.md](inbox.md)): answerable with an app session in the workspace, read-only with the hint otherwise; a pick on
  either page shows on the other. Unlike the inbox it also shows an entry whose `after:` names an entry still in Open,
  locked (muted, 等「<after>」回答後才能決定, options as text, no answer). Then Decisions (name, decision, why, by),
  Acceptance (id, level, given, numbered steps, evidence). Req section names stay English in both languages (APP-14).
- 驗收 (read-only in v0.1): 手動 above 自動 (auto and agent cases), in req order. Results: 通過 (PASS or PASS+NOTES
  at HEAD), 未通過 with its note, 無法判定, "舊結果 · <short commit>" for a result of another commit, 還沒執行; a
  manual case reads 驗證階段才檢查 outside phase verify and 等你檢查 (with its given and steps) in phase verify when it
  has no result at HEAD. A shown result carries "<by> · <relative time>". Outside phase verify a hint line says
  manual cases are checked in phase verify. A
  case's note is muted, red only when the result is 未通過.

Markdown (bold, italic, inline code, lists, http/https links that open in the browser; other links, tables, code
blocks and headings as plain text) renders in Goal, Progress step text and note, Decisions (decision, why), the
decision cards (question, options, why) and Acceptance (given, steps), through `md:MarkdownText.Text` on a TextBlock
(`Views/Markdown`, Markdig); UI Automation reads the words without the markdown symbols.

Page states: "正在讀取工作區內容…" before the first read; "無法讀取工作區內容：<message>" above the last content after
a failed read; when the workspace leaves the list (close, abandon) "這個工作區已經結束（不在 sforge list 裡）" above
the last content, the two header buttons disabled, and no error line.

## 放棄 (abandon)

「放棄」 (`DetailAbandon`) opens a dialog over the main area (a DialogHost, not over the chat panel) and reads what
would be lost: `sforge abandon <id> --json` without --yes in the main checkout (exit 3 with `lostCommits`) and
`git status --porcelain` in the worktree, both through `WorkspaceAbandoner` (Sforge.App.Core/Hub). The dialog shows
放棄「<title>」？, what is deleted, 正在檢查會遺失哪些 commit… while reading, then "會遺失 N 個 commit" with one line
per commit (short sha + subject; scrolls after 6) or "沒有會遺失的 commit：分支上的 commit 都已經在 <base> 裡。",
"另有 N 個檔案的修改還沒 commit，也會遺失。" when git status lists files (the CLI removes the worktree with --force), a
note when the app has a running agent session there (stopped before the delete), an amber warning when a terminal's
agent works or waits there (abandon stays allowed), and 原因（選填）. A failed read shows the message with 重試 and keeps
放棄工作區 disabled. Focus starts on 取消; Esc cancels; there is no default button.

放棄工作區 ends the app's claude of the workspace (`IAgentSessions.EndWorkspaceSessionAsync`: Windows refuses to delete
a folder a process runs in), then runs `sforge abandon <id> --yes [--reason <trimmed>] --json` in the main checkout;
a reason makes the CLI archive the task first, an empty one keeps nothing. Meanwhile everything is disabled and Esc
does nothing. A failure keeps the dialog and the reason and shows 無法放棄：<message>。…; success refreshes the list,
shows the workspace list and the Snackbar 已放棄 <title>. The app must be on the main checkout: from inside a workshop
folder the CLI refuses abandon, which shows as a read failure.

## Entry points
- `WorkspaceOpen-<id>` on a row of the workspace list.

## AutomationIds

| AutomationId | What it is |
|---|---|
| `DetailBack` | 「‹ 工作區」 |
| `DetailTitle`, `DetailState`, `DetailId`, `DetailBranch`, `DetailType` | Header texts |
| `DetailOpenFolder`, `DetailOpenTerminal`, `DetailAbandon` | The header buttons |
| `DetailAbandonDialog`, `DetailAbandonTitle` | The abandon dialog (Name = its title) and its title |
| `DetailAbandonReading`, `DetailAbandonNoCommits`, `DetailAbandonCommitCount`, `DetailAbandonCommits`, `DetailAbandonCommit-<n>` | What would be lost (`<n>` from 1, Name = sha + subject) |
| `DetailAbandonUncommitted`, `DetailAbandonAgentNote`, `DetailAbandonTerminalWarning` | The uncommitted line, the app-agent note, the terminal-agent warning |
| `DetailAbandonReason`, `DetailAbandonReasonHelp`, `DetailAbandonReadError`, `DetailAbandonError`, `DetailAbandonBusy` | Reason box and help, read failure, abandon failure, progress line |
| `DetailAbandonCancel`, `DetailAbandonRetry`, `DetailAbandonConfirm` | 取消, 重試 (after a failed read only), 放棄工作區 |
| `DetailPhaseBar`, `DetailPhase-<name>` | The bar (Name = phase; control type Custom) and each segment's label |
| `DetailTab-Summary`, `DetailTab-Spec`, `DetailTab-Checks` | Tab RadioButtons; the selected one: UIA SelectionItemPattern.IsSelected (only the selected tab's content ids are in the tree) |
| `DetailBadge-Spec`, `DetailBadge-ChecksWaiting`, `DetailBadge-ChecksFailed` | Tab badges (only when shown) |
| `DetailLoading`, `DetailError`, `DetailGone` | Page state lines |
| `NowText`, `NowTime`, `NowAction` | The 現在 card |
| `NowChat` | 看對話: the card has no other button, so it leads to the chat panel |
| `SummaryGoal`, `Number-<key>`, `NumberValue-<key>` | Goal; the number buttons and values, key `decisions`, `open`, `passed` |
| `ProgressLine-<id>`, `ProgressMark-<id>`, `ProgressNote-<id>` | A Progress line (Name = step text), its mark and note |
| `SpecGoal`, `SpecOpenGroup` | 規格: goal, and the Open group; its cards carry the inbox ids (`InboxCard-<ws>-<slug>`, `InboxCardQuestion-…`, `InboxCardOption-…-<n>` from 0, `InboxCardHint-…`, `InboxCardLocked-…`, `InboxSendAnswers-<ws>`, …: [inbox.md](inbox.md)) |
| `Decision-<name>`, `Case-<id>`, `CaseStep-<id>-<n>` | 規格: Decisions and Acceptance |
| `ChecksManualTitle`, `ChecksAutoTitle`, `ChecksHint` | 驗收 section titles and hint |
| `Check-<id>`, `CheckResult-<id>`, `CheckBy-<id>`, `CheckNote-<id>`, `CheckEvidence-<id>` | 驗收: a case |

## Fixture repository

Build it as [workspaces.md](workspaces.md) says, with three workspaces S, I, V. `sforge start` leaves Progress empty
outside a plugin: run `& $cli progress init --plugin <the sforge plugin folder>` inside each workspace. Write the
Goal, Decisions, Open and Acceptance sections of I's and V's `.sforge/req.md` as test data (the req format of the
forge skill), then inside I: `progress set 1.1`..`1.5 done`, `progress set 2 doing --note "<reason>"`,
`phase set implement`, `state set waiting`; inside V: `phase set verify`, and
`verify record <auto case> PASS --by developer --evidence x` (the manual case stays without a result).

## Cases

### detail.entry / detail.default-tab / detail.header / detail.header-actions / detail.gone / detail.read-states / detail.tab-badges / detail.locale  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (WorkspaceDetailViewModelTests, WorkspaceGoneTests).

### summary.now-card / summary.goal-numbers / summary.progress / spec-tab.content / verify-tab.content  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (SummaryTests, SpecTabTests, VerifyTabTests).

### verify-tab.passed-note-muted / spec-tab.open-answerable / spec-tab.open-read-only / spec-tab.open-locked / spec-tab.open-unformatted / markdown.subset / markdown.link-opens  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (VerifyTabViewTests, SpecTabOpenTests, MarkdownTests).

### markdown.sections  [agent]
- Preconditions: a fixture workspace whose req Goal, Decisions, Open (question, option, why), Acceptance (given,
  steps), a Progress note (`progress set <id> doing --note`) and a step text hold **bold**, `code`, a list and a link;
  the app entered.
- Steps:
  1. 概要 and 規格 -> each text renders bold, code, list and link; `sforge ui tree` of `SpecGoal`, an
     `InboxCardQuestion-*`, `ProgressNote-<id>` and `ProgressLine-*` holds the words without ** or backticks.
  2. The inbox card of the same entry renders the same.
- Evidence: screenshots and trees per step.

### detail.app-agent / now-card.failed  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (AppAgentStateTests). Live: agent-state.live-working and
  agent-state.live-failure in [workspaces.md](workspaces.md).

### now-card.app-session  [auto]
- With a session the app started: a waiting permission comes before every other rule (agent 等你允許：<tool>, 到對話處理
  focuses its card in the chat panel); a working one reads agent 正在工作; idle and working cards have 看對話. Evidence:
  `dotnet test -c Release --filter "AC=now-card.app-session"` (NowCardAppSessionTests).

### detail.open  [agent]
- Preconditions: the fixture; the app launched with `--repo <fixture> --sforge <0.3.0 or later> --locale zh-TW`
  and a new `--data-dir`; `CheckEnter` clicked; the list shows S, I, V.
- Steps:
  1. Click `WorkspaceOpen-<I>` -> `DetailTitle`, `DetailState` 等你, `DetailId`, `DetailBranch`, `DetailType` feat;
     implement is the current segment; 概要 selected (`SummaryGoal` exists).
  2. `NowText` is the terminal waiting text with `NowTime`; `NumberValue-decisions/open/passed` and the
     `ProgressLine-*` marks and note match `sforge req show --json` and `sforge verify list --json` run in I; screenshot.
  3. Click `Number-open` -> 規格: `SpecGoal`, the `InboxCard-<I>-*` in `SpecOpenGroup`, the `Decision-*`, the `Case-*`; screenshot.
  4. `DetailBack`, open V -> 驗收 selected; the manual `CheckResult-*` 等你檢查 is above the auto one 通過; screenshot.
  5. `DetailBack`, open S -> 規格 selected.
- Evidence: tree.txt per step, the JSON of both commands, screenshots.

### detail.live  [agent]
- Preconditions: the app of detail.open on I's 概要; keep `$env:CLAUDE_CODE_SESSION_ID` set to a fixture name; do not
  click in the app during steps 1-3.
- Steps:
  1. `progress set 2 done`, `progress set 3 doing --note "測試卡住"` inside I -> within 3 s `ProgressMark-3` ▶ with
     `ProgressNote-3` "測試卡住", `ProgressMark-2` ☑ (`sforge ui wait ... --timeout 3`).
  2. `state set idle` inside I -> within 3 s `DetailState` 閒置 and `NowText` "等你決定 1 項".
  3. `abandon <I> --yes --reason verify` in the fixture -> within 3 s `DetailGone` shows, no `DetailError`, and
     `DetailOpenFolder` / `DetailOpenTerminal` are disabled.
  4. Click `DetailBack` -> the list has no `WorkspaceRow-<I>`.
- Evidence: tree.txt and a screenshot per step.

### detail.buttons  [agent]
- Preconditions: the app of detail.open on V's detail.
- Steps:
  1. Click `DetailOpenFolder` -> within 5 s a new Shell window (`(New-Object -ComObject Shell.Application).Windows()`)
     has V's worktree as its LocationURL; close only that window (its `Quit()`).
  2. Click `DetailOpenTerminal` -> within 5 s a new WindowsTerminal (or powershell) process whose folder is V's
     worktree; stop only the processes the click created, by id (compare the process list before and after).
- Evidence: the before/after lists, screenshots.

### cli.abandon / abandon.preview / abandon.run / agent-sessions.end-workspace / detail.abandon-button / detail.abandon-dialog / detail.abandon-confirm  [auto]
- Evidence: `dotnet test -c Release --filter "AC=<case id>"` (SforgeCliAbandonTests, WorkspaceAbandonerTests,
  AgentSessionsEndWorkspaceTests, WorkspaceAbandonDialogTests).

### detail.abandon-live  [agent]
- Preconditions: a fixture repository (workspaces.md) with workspace A that has one commit and one uncommitted file,
  and workspace B in which `sforge state set running` was run; the app launched with `--repo` on the fixture's main
  checkout and a new data folder.
- Steps:
  1. Open A, `DetailAbandon` -> `DetailAbandonCommitCount` "會遺失 1 個 commit", `DetailAbandonCommit-1` the commit,
     `DetailAbandonUncommitted`, no `DetailAbandonTerminalWarning`; the focused element is `DetailAbandonCancel`; Esc
     closes the dialog and A stays.
  2. `DetailAbandon` again, a reason in `DetailAbandonReason`, `DetailAbandonConfirm` -> within 10 s the list without A
     and the Snackbar 已放棄 <title>; A's worktree folder and branch are gone and `.sforge/archive/<A>` exists.
  3. Open B, `DetailAbandon` -> `DetailAbandonTerminalWarning` with the working text, `DetailAbandonConfirm` enabled;
     `DetailAbandonCancel` closes it and B stays.
- Evidence: UI trees, the focused element, screenshots, `git branch` and the folder listing before and after.

### detail.abandon-live-app-agent  [agent]
- Preconditions: the probe repository with a throwaway workspace whose app session answered a message, launched as
  agent-state.live-working says ([workspaces.md](workspaces.md)).
- Steps:
  1. `DetailAbandon` -> `DetailAbandonAgentNote` shows.
  2. `DetailAbandonConfirm` with no reason -> no `DetailAbandonError`, the Snackbar, the worktree folder and branch
     gone, no archive, and no process left whose command line holds the worktree or the session id.
- Evidence: UI trees, screenshots, the process lists before and after.

## States
default: header, tabs, content / loading: "正在讀取工作區內容…" / error: the error line above the last content /
gone: the gone line, buttons disabled / disabled: the header buttons when gone; 放棄工作區 while reading, after a
failed read and while abandoning

## Gotchas
- `sforge ui click NavWorkspaces` on the selected rail item does not navigate (UIA select, no mouse event); go back
  with `DetailBack`.
- A page shown in place of another under the same rail item needs the shell to reset the rail item's automation
  children (MainWindow does it after each page change); a stale tree there is a regression, not a tool problem.
- The lists of the page are `VisualItemsControl`s so UIA sees the current elements after each hub change; a plain
  ItemsControl here loses ids after a refresh.
- In two first launches the verifier and the implementer saw the tab or page change with no click of theirs and
  could not reproduce it; a background watcher of the selected tab (`watch-page-log.txt` in the evidence of
  9faa296) showed every later change matched an action. Note it if it shows again.
- The Snackbar's text has no AutomationId of its own (`sforge ui wait MainSnackbar` reads an empty string): find it by
  its text in the UIA tree, polling right after the click (it shows about 2 s after 放棄工作區 and leaves after about
  8 s).
- `window.ps1 -Action capture` (PrintWindow) leaves the DialogHost dialog out of the image: bring the window to the
  front and use `sforge ui screenshot`.
