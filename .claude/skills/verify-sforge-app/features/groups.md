# Repository groups: several repositories together

A group is a named list of repositories in `<data-dir>\groups.json` (only this computer; no repository changes). With a
group open, one repository is the current one (the title bar, the inbox, the workspaces, the issues and the chats
are of it) and the others are followed in the background by the same sources (`RepositoryFeed`). Without a group
the app is as before: no 總覽, no group part in the menu.

- Start screen: 專案組 above 最近開過的; a row opens the group at its last repository (the first whose folder exists when
  that one is gone), the pencil edits it. The editor needs a name and two git repositories; a missing folder stays in the
  group until it is located again or removed. Delete asks once and deletes the list only.
- 總覽 (`NavOverview`, Ctrl+0, first in the rail, no chat panel): a card per repository, what agents can read, 等你處理
  (the inbox items of all repositories in the inbox's order, its count is the sum of the inbox counts), 工作區 (running,
  waiting with the reason behind it (等你 · 審查規格), stopped, idle; the first 8) and Issues (newest first; the first 6). A row of another repository switches there
  and shows the item. The row of a waiting PR / MR card has 「開啟 PR #n ↗」 / 「開啟 MR !n ↗」 at its right, which only opens the
  web page. Keys: a list is one Tab stop; the arrows move between the rows, and on a row with that button Right goes to it
  and Left back. F5 or 重新整理 reads everything again.
- A card that cannot be read says why: no `.sforge.json` -> its environment check (Back returns to 總覽); folder gone ->
  the editor.
- Switch: the title bar's menu, a card, or Ctrl+1 to 9 in the group's order, also from the chat web page. The page stays;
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
| `NavOverview`, `NavOverviewCount`, `OverviewPage`, `OverviewRefresh`, `OverviewRefreshText`, `OverviewAgentReads`, `OverviewEditGroup`, `OverviewLead`, `OverviewRepos` | 總覽 |
| `OverviewRepo-<r>`, `OverviewRepoState-<r>`, `OverviewCurrent` | Cards |
| `OverviewWaiting-<r>-<stops\|decide\|verify\|close>-<workspace or session>`, `OverviewWorkspace-<r>-<id>`, `OverviewIssue-<r>-<number>` | Rows |
| `OverviewWaitingOpenPr-<r>-stops-<workspace or session>` | 開啟 PR / MR beside the row with the same ending |
| `Overview{Waiting,Workspaces,Issues}{Title,Count,Note,List,Loading,Empty}`, `OverviewWorkspacesMore`, `OverviewIssuesMore`, `OverviewIssuesError` | The three lists |
| `RepoMenuGroupName`, `RepoMenuRepo-<r>`, `RepoMenuAgentReads`, `RepoMenuEditGroup` | Title bar menu, with a group only |

## Driving notes

- Use throwaway repositories with a local bare remote and `sforge setup` run in them. A group can be written to
  `groups.json` before the start and opened with `--group`.
- A live agent needs the Live preconditions of [chat-panel.md](chat-panel.md).

## Cases

### groups.store, groups.edit, groups.start-list, groups.open, groups.switch, groups.restart, group-hub.slices, group-hub.same-id, group-hub.feeds, overview.waiting, overview.lists, overview.review-stop, overview.open-item, references.copy, references.source-untouched, references.session, references.which  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (the copy cases run real git in a temporary folder).

### groups.e2e  [agent]
- Preconditions: three repositories; B has a workspace with an open question.
- Steps:
  1. `StartGroupNew`, name it, add the three, save -> the app opens at the first one on 總覽; the rail has `NavOverview`.
  2. Read the cards and lists -> B's question is in 等你處理 and counted in `NavOverviewCount`.
  3. Click B's waiting row -> the title bar reads B, the inbox shows the question.
  4. Ctrl+1, Ctrl+3, Ctrl+0 -> A, C, 總覽; the same with the focus in the chat page.
  5. Add an Open question to the `req.md` of a workspace in a repository that is not the current one -> it is in
     等你處理 within seconds.
  6. 換資料夾, then click the same group again -> 總覽 with everything loaded.
  7. Close the app and start it with `--group` -> the same group at the last repository.
  8. Change the language and restart from the Snackbar -> the same group and repository, and the Issues list loads.
  9. Open the title bar's menu and make a count of another repository change -> the menu stays open, the count is new.
- Evidence: UI trees, screenshots, `groups.json`.

### overview.pr-link, overview.pr-link-only-pr, overview.pr-link-keyboard  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (OverviewPrLinkTests, PrLinkViewTests).

### overview.live-pr-link  [agent]
- Preconditions: a group; the Live preconditions of [chat-panel.md](chat-panel.md); a haiku agent asked for one
  AskUserQuestion question with header `PR` and a public pull request URL. The buttons open the default browser.
- Steps:
  1. 總覽 in both themes at 1280x800 and 800x500 -> the button right of the row, nothing cut or covered.
  2. Click it -> one new browser tab with the page; the app stays on 總覽.
  3. Click the row -> the inbox card with the link, the button and the note; each opens the page.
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
