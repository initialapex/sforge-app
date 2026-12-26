# Repository groups: several repositories together

A group is a named list of repositories in `<data-dir>\groups.json` (only this computer; no repository changes). With a
group open, one repository is the current one (the title bar, the issues and the chats
are of it; 總覽 and the workspace list show all of them) and the others are followed in the background by the same sources (`RepositoryFeed`). Without a group
the app is as before: no 總覽, no group part in the menu.

- Start screen: 專案組 above 最近開過的; a row opens the group at its last repository (the first whose folder exists when
  that one is gone), the pencil edits it. The editor needs a name and two git repositories; a missing folder stays in the
  group until it is located again or removed. Delete asks once and deletes the list only.
- 總覽 (`NavOverview`, Ctrl+0, first in the rail, no chat panel): one line with the title (what the page is for in its tooltip), a label per repository (its
  name, 目前, 件等你; workspaces and issues in the tooltip) and 重新整理, then 工作 and Issues (newest first; the first 6), and at the foot what
  agents can read and 編輯專案組. 工作 is one list with one row per workspace: those that wait first and
  tinted, with the reason, 另有 … for the rest and 已等 … ([waiting.md](waiting.md)), merged ones last of them and green; then those whose
  agent stopped (neutral, with the end of its text and 不用處理), running and idle. The rows do not move while the list is in use. A waiting chat without a workspace (對話 · 沒有工作區) and a new task have a row too. 再顯示 N 個 folds only running and
  idle rows (the first 8 show). A row whose matter has a card expands in its place ([in-place.md](in-place.md)); any other, and 開啟工作區 of every row, switches to its
  repository and opens where the matter is handled. On the row, for its own
  repository and without switching: 收尾 with its confirmation, 重新啟動 agent, 不用處理, and 「開啟 PR #n ↗」 / 「開啟 MR !n ↗」 of a
  PR / MR card or of a PR that is not merged yet, which only opens the web page; a working agent's last sentence
  (`OverviewLastLineButton-<r>-<id>`) opens the detail page with the chat. Keys: a list is one Tab stop; the arrows move between the rows, Right goes to a
  row's buttons and Left back. F5 or 重新整理 reads everything again.
- 工作區 shows every repository of the group in its own section, and 已結束 those of all of them ([workspaces.md](workspaces.md)).
- A repository that cannot be read has a line below the labels with the reason, the path and a button: no `.sforge.json` -> its
  environment check (Back returns to 總覽); folder gone -> the editor.
- Switch: the title bar's menu, a label, or Ctrl+1 to 9 in the group's order, also from the chat web page. The page stays;
  a detail page falls back to its list. A repository whose check was ok in this run is not checked again. What is typed
  or picked and not sent (chat text, new task, new issue, decisions) stays in its repository; an action that still runs
  ends in the repository it started in.
- Reading other repositories (switch in the editor, on by default): an agent of a group's repository gets a copy of each
  other one in `<data-dir>\references\<name>-<hash>`, at the newest base branch of its remote, refreshed when a session
  starts. The session's `settings.json` allows `Read` and denies `Edit` there, and a SessionStart hook prints the
  session's `references.md`. The developer's checkout is only read. A copy that fails, or takes longer than 60 s, never
  stops the start.
- `--group <id>` opens a group at start; a restart from the app passes it with `--repo`.

## AutomationIds

`<i>` counts from 0; `<r>` is the repository's name, with its parent folder in front (`work/app`) when two have the same.

| AutomationId | What |
|---|---|
| `StartGroupNew`, `StartGroupList`, `StartGroupsEmpty`, `StartGroup<i>`, `StartGroupRepos<i>`, `StartGroupMissing<i>`, `StartGroupEdit<i>` | Start screen |
| `GroupEditorName`, `GroupEditorNameError`, `GroupEditorRepos`, `GroupEditorUp<i>`, `GroupEditorDown<i>`, `GroupEditorRemove<i>`, `GroupEditorLocate<i>`, `GroupEditorRepoMissing<i>`, `GroupEditorReposError` | Editor: name and list |
| `GroupEditorAdd-<r>`, `GroupEditorPick`, `GroupEditorPickError`, `GroupEditorAgentRead` | Editor: add, and the switch for the agents |
| `GroupEditorSave`, `GroupEditorSaveError`, `GroupEditorCancel`, `GroupEditorBack`, `GroupEditorDelete`, `GroupEditorDeleteConfirm`, `GroupEditorDeleteCancel` | Editor: end |
| `NavOverview`, `NavOverviewCount`, `OverviewPage`, `OverviewRefresh`, `OverviewRefreshText`, `OverviewAgentReads`, `OverviewEditGroup`, `OverviewRepos` | 總覽 |
| `OverviewRepo-<r>`, `OverviewRepoState-<r>`, `OverviewCurrent` | Labels |
| `OverviewRepoError-<r>`, `OverviewRepoFix-<r>` | Why one cannot be read, and the button that repairs it |
| `OverviewWorkspace-<r>-<id>`, `OverviewChat-<r>-<session>`, `OverviewPending-<r>-<session>`, `OverviewIssue-<r>-<number>` | Rows |
| `Overview{Workspace,Chat,Pending}{Reason,Other}-<r>-<id or session>` | A row's reason and 另有 … |
| `OverviewLastText-<r>-<id or session>`, `OverviewTime-<r>-<id or session>` | The end of what a stopped agent said, or its usage limit; 已等 … or 最後更新 … |
| `OverviewApplyOrder` | 順序有更新 beside 工作, only while a list in use hides a new order |
| `Overview{OpenPr,Dismiss,Restart,RestartError,Close,CloseError}-<r>-<id or session>` | The buttons of a row and its errors; the question of 收尾: [close.md](close.md) |
| `Overview{Workspaces,Issues}{Title,Count,Note,List,Loading,Empty,More}`, `OverviewWaitingCount`, `OverviewNothingWaiting`, `OverviewIssuesError` | The two lists; N 件等你 beside 工作, and ✓ 沒有事等你 (neither while an agent only stopped; the label of its repository then says N 件停下來了). `OverviewIssuesEmpty` only when every repository was read, `OverviewIssuesCount` when at least one was |
| `RepoMenuGroupName`, `RepoMenuRepo-<r>`, `RepoMenuAgentReads`, `RepoMenuEditGroup` | Title bar menu, with a group only |

## Driving notes

- Use throwaway repositories with a local bare remote and `sforge setup` run in them. A group can be written to
  `groups.json` before the start and opened with `--group`.
- A live agent needs the Live preconditions of [chat-panel.md](chat-panel.md).

## Fixture

Two repositories with the same workspace ids, one of each kind that waits ([waiting.md](waiting.md), Fixture). Both
folders are named `repo`, so `<r>` is `alpha/repo` and `beta/repo`.

```powershell
$g = "$PWD\.sforge\scratch\group-$(Get-Date -Format HHmmss)"
foreach ($n in 'alpha','beta') {
    powershell -NoProfile -File .claude\skills\verify-sforge-app\scripts\waiting-fixture.ps1 -Cli $cli -Root "$g\$n"
}
New-Item -ItemType Directory "$g\data" | Out-Null
$groups = @{ version = 1; groups = @(@{ id = 'g1'; name = 'verify'; agentsRead = $false
    folders = @("$g\alpha\repo", "$g\beta\repo"); last = "$g\alpha\repo" }) }
[IO.File]::WriteAllText("$g\data\groups.json", ($groups | ConvertTo-Json -Depth 5))
& $sforge ui launch $exe --args "--data-dir `"$g\data`" --locale zh-TW --group g1 --sforge `"$cli`"" --timeout 20
& $sforge ui wait CheckSummary --match "\d" --timeout 60   # 檢查中… before it
& $sforge ui click CheckEnter
```

The first visit of the other repository shows its environment check too: `CheckEnter` there continues to the row that was
clicked.

## Cases

"Not driven yet" marks steps rewritten for the one list that no run has proven since.

### overview.one-row, overview.order, overview.chat-row, overview.row-actions, overview.open-row, overview.states  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (OneListOverviewTests, OneListViewTests, WorkRowsTests, WorkRowsOfInboxTests).

### overview-top.labels  [auto]
- `dotnet test -c Release --filter "AC=overview-top.labels"` (OverviewTopTests).

### overview-one-list.live-group  [agent]
- Preconditions: the group fixture above, entered.
- Steps:
  1. The page is 總覽; `OverviewWaitingCount` 8 件等你, `NavOverviewCount` 8, both `OverviewRepoState-<r>` 4 件等你; 8 rows
     in `OverviewWorkspacesList`: C, A, B, D of the two repositories in this order; no `NavInbox`, no `NavWorkspacesCount`.
  2. `OverviewOpen-beta/repo-<B>`, then `CheckEnter` -> `TopBarRepoName` beta/repo, `DetailRepo` beta/repo, 驗收 selected.
  3. `sforge verify record settings.theme-switch PASS --by developer --evidence fixture` in beta's B -> `NavOverviewCount` 7.
  4. `NavOverview`, `OverviewWorkspace-alpha/repo-<A>` -> alpha/repo, 規格 selected, `NowText` 等你決定 2 項.
  5. `NavOverview`, `OverviewWorkspace-beta/repo-<D>` -> beta/repo; `DetailClose`, `DetailCloseConfirm` -> within 5 s
     `NavOverviewCount` 6; beta's worktree of D is gone, alpha's of the same id stays.
  6. `NavWorkspaces` -> `WorkspacesCount` equals the rows of 總覽; a section per repository.
  7. On a fresh fixture, on 總覽 with alpha current: `OverviewClose-beta/repo-<D>`, `OverviewCloseCancel-…` -> still 8; again with
     `OverviewCloseConfirm-…` -> 7 within 5 s, `TopBarRepoName` stays alpha/repo, only beta's worktree of D is gone.
- Evidence: UI trees, screenshots at 1280 and 800 wide, the worktree folders.

### overview-one-list.live-dispatch  [agent]
- One new task over two repositories. Preconditions: a group of two throwaway repositories with sforge set up; a real,
  logged-in claude; a sforge plugin whose forge skill has `reference/dispatch.md`, given with `--claude-args` as
  [chat-panel.md](chat-panel.md) says.
- Steps:
  1. `NavWorkspaces`, pick any of the two in `NewTaskRepoComboBox`, type a request that changes both into `NewTaskBox`,
     `NewTaskStart` -> `PendingRow-<sid>` in the picked repository's section; the current repository stays. The agent lists the
     split and asks for a confirmation; no workspace exists yet.
  2. Confirm in the conversation -> `open_task` ([open-task.md](open-task.md)) opens a task in each repository, each with its row;
     after the turn the first chat's row is gone and the chat is still on the 對話 page.
- Say only what to change. A request that itself says to open a task in each repository can count as the confirmation:
  the agent (haiku) then called `open_task` at once.
- Evidence: the conversation, UI trees, `sforge list --json` of both repositories.

### groups.store, groups.edit, groups.start-list, groups.open, groups.switch, groups.restart, group-hub.slices, group-hub.same-id, group-hub.feeds, overview.lists, overview.waiting, overview.review-stop, overview.open-item, references.copy, references.source-untouched, references.session, references.which  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (the copy cases run real git in a temporary folder).

### groups.e2e  [agent]  (steps 2, 3 and 5 not driven yet)
- Preconditions: three repositories; B has a workspace with an open question.
- Steps:
  1. `StartGroupNew`, name it, add the three, save -> the app opens at the first one on 總覽; the rail has `NavOverview`.
  2. Read the cards and lists -> B's row is first in 工作 with 1 題等你決定 and counted in `NavOverviewCount`.
  3. Click B's row -> the title bar reads B, 規格 shows the question.
  4. Ctrl+1, Ctrl+3, Ctrl+0 -> A, C, 總覽; the same with the focus in the chat page.
  5. Add an Open question to the `req.md` of a workspace in a repository that is not the current one -> its row
     moves to those that wait within seconds.
  6. 換資料夾, then click the same group again -> 總覽 with everything loaded.
  7. Close the app and start it with `--group` -> the same group at the last repository.
  8. Change the language and restart from the Snackbar -> the same group and repository, and the Issues list loads.
  9. Open the title bar's menu and make a count of another repository change -> the menu stays open, the count is new.
- Evidence: UI trees, screenshots, `groups.json`.

### overview.pr-link, overview.pr-link-only-pr, overview.pr-link-keyboard  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (OverviewPrLinkTests, PrLinkViewTests).

### overview.live-pr-link  [agent]  (not driven since the one list)
- Preconditions: a group; the Live preconditions of [chat-panel.md](chat-panel.md); a haiku agent asked for one
  AskUserQuestion question with header `PR` and a public pull request URL. The buttons open the default browser.
- Steps:
  1. 總覽 in both themes at 1280x800 and 800x500 -> the button on the row, nothing cut or covered.
  2. Click it -> one new browser tab with the page; the app stays on 總覽.
  3. Click the row -> `DetailWaitCard` on 概要 with the link, the button and the note; the link and the button open the page.
  4. The card still waits: no answer in the session's `events.jsonl`.
- Evidence: UI trees, screenshots, browser tab titles, `events.jsonl`.

### references.e2e  [agent]
- Preconditions: a live claude; repository B's remote has a commit that B's checkout does not have.
- Steps:
  1. In A, ask an agent which other repositories it can read and what a file of B holds -> it names B and gives the
     newest text, with no permission prompt.
  2. Ask it to change that file -> refused; the copy is clean at the next start.
  3. Compare B's `git status`, HEAD and local branches with those before -> the same (`origin/<base>` may move: the merge
     check fetches).
  4. Restart the app, continue the chat -> the agent still knows the copies.
- Evidence: the conversation, the session's `settings.json` and `references.md`, git output.

### overview.look  [agent]
- 總覽, the editor, the start screen and the menu in both themes at 1280x800 and 800x500 -> no cut text without a
  tooltip, one column below 1000 of content width, readable colors. Evidence: screenshots.
