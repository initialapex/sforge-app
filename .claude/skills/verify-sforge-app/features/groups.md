# Repository groups: several repositories together

A group is a named list of repositories in `<data-dir>\groups.json` (only this computer; no repository changes). With a
group open, one repository is the current one (the title bar and the 對話 page are of it; the workspace list and the issues show
all of them) and the others are followed in the background by the same sources (`RepositoryFeed`).

- Start screen: 專案組 above 最近開過的; a row opens the group at its last repository (the first whose folder exists when
  that one is gone), the pencil edits it. The editor needs a name and two git repositories; a missing folder stays in the
  group until it is located again or removed. Delete asks once and deletes the list only.
- 工作區 lists what waits in every repository on top, then a section per repository, and in 已結束 those of all of them
  ([workspaces.md](workspaces.md)); Issues is one list of all of them ([issues.md](issues.md)). A new task and a new issue pick their
  repository ([home.md](home.md)).
- A repository that cannot be read says why in its section, with a button: no `.sforge.json` -> its environment check (Back
  returns to 工作區); folder gone -> the editor.
- Switch: the title bar's menu or Ctrl+1 to 9 in the group's order, also from a web page. The page stays; the right side of 工作區
  goes back to nothing selected. A first visit shows the repository's environment check when that has something to fix; one
  whose check was ok in this run is not checked again.
- Opening a workspace, a chat or a notice of another repository makes that one current at once: its check runs meanwhile, and
  only `TopBarEnvironment` says what it found.
- What is typed or picked and not sent (chat text, new task, new issue, decisions) stays in its repository; an action that
  still runs ends in the repository it started in.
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
| `RepoMenuGroupName`, `RepoMenuRepo-<r>`, `RepoMenuAgentReads`, `RepoMenuEditGroup` | Title bar menu, with a group only |

## Driving notes

- Use throwaway repositories with a local bare remote and `sforge setup` run in them. A group can be written to
  `groups.json` before the start and opened with `--group`.
- A live agent needs the Live preconditions of [conversation.md](conversation.md).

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


## Cases

### overview.one-row, overview.order, overview.chat-row, overview.row-actions, overview.open-row, overview.states  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (OneListWorkspacesTests, OneListViewTests, WorkRowsTests, WorkRowsOfInboxTests, WorkspaceCloserTests).

### overview-top.labels  [auto]
- `dotnet test -c Release --filter "AC=overview-top.labels"` (RepositoryRepairTests).

### overview.removed  [auto]
- `dotnet test -c Release --filter "AC=overview.removed"` (OneChatPlaceTests): the group's menu and what a notice opens.

### overview-one-list.live-group  [agent]
- Preconditions: the group fixture above, entered.
- Steps:
  1. `NavWorkspacesCount` 8; `NavWorkspaces` -> `WorkspaceGroupCount-waiting` 8, C, A, B, D of the two repositories in this
     order, then a section per repository with `WorkspaceRepoState-<r>` 等你 4 在上面 and no rows.
  2. `WorkspaceOpen-beta/repo-<B>` -> `TopBarRepoName` beta/repo without an environment check page, `DetailRepo` beta/repo, 驗收
     selected; the list stays.
  3. `sforge verify record settings.theme-switch PASS --by developer --evidence fixture` in beta's B -> `NavWorkspacesCount` 7.
  4. `WorkspaceOpen-alpha/repo-<A>` -> alpha/repo, 規格 selected, `status-sentence` 有 2 項等你決定.
  5. `WorkspaceOpen-beta/repo-<D>` -> beta/repo; `DetailClose`, `DetailCloseConfirm` -> within 5 s `NavWorkspacesCount` 6 and
     `WorkspacesNoneSelected`; beta's worktree of D is gone, alpha's of the same id stays.
- Evidence: UI trees, screenshots at 1280 and 800 wide, the worktree folders.

### overview-one-list.live-dispatch  [agent]
- One new task over two repositories. Preconditions: a group of two throwaway repositories with sforge set up; a real,
  logged-in claude; a sforge plugin whose forge skill has `reference/dispatch.md`, given with `--claude-args` as
  [conversation.md](conversation.md) says.
- Steps:
  1. On the start page pick any of the two in `NewTaskRepoComboBox`, type a request that changes both into `NewTaskBox`,
     `NewTaskStart` -> `PendingRow-<r>-<sid>`, selected, its conversation on the right; the picked repository is the current one.
     The agent lists the split and asks for a confirmation; no workspace exists yet.
  2. Confirm in the conversation -> `open_task` ([open-task.md](open-task.md)) opens a task in each repository, each with its row;
     after the turn the first chat's row is gone and the chat is still on the 對話 page.
- Say only what to change. A request that itself says to open a task in each repository can count as the confirmation:
  the agent (haiku) then called `open_task` at once.
- Evidence: the conversation, UI trees, `sforge list --json` of both repositories.

### groups.store, groups.edit, groups.start-list, groups.open, groups.switch, groups.restart, group-hub.slices, group-hub.same-id, group-hub.feeds, overview.lists, overview.waiting, overview.review-stop, overview.open-item, references.copy, references.source-untouched, references.session, references.which  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (the copy cases run real git in a temporary folder).

### groups.e2e  [agent]
- Preconditions: three repositories; B has a workspace with an open question.
- Steps:
  1. `StartGroupNew`, name it, add the three, save -> the app opens at the first one on the start page.
  2. `NavWorkspaces` -> B's row is first in 等你 with 1 題等你決定 and counted in `NavWorkspacesCount`.
  3. Click B's row -> the title bar reads B, 規格 shows the question.
  4. Ctrl+1, Ctrl+3, Ctrl+0 -> A, C, the start page; the same with the focus in a web page.
  5. Add an Open question to the `req.md` of a workspace in a repository that is not the current one -> its row
     moves to those that wait within seconds.
  6. 換資料夾, then click the same group again -> the start page, and 工作區 with everything loaded.
  7. Close the app and start it with `--group` -> the same group at the last repository.
  8. Change the language and restart from the Snackbar -> the same group and repository, and the Issues list loads.
  9. Open the title bar's menu and make a count of another repository change -> the menu stays open, the count is new.
- Evidence: UI trees, screenshots, `groups.json`.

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

### groups.look  [agent]
- The editor, the start screen and the menu in both themes at 1280x800 and 800x500 -> no cut text without a
  tooltip, readable colors. Evidence: screenshots.
