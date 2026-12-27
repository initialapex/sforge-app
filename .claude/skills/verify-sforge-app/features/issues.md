# Issues (the Issues page)

The Issues page lists the open issues on the tracker (GitHub or GitLab) of the repository, or of every repository of the open group, through `sforge issue list
--json`, shows the selected one's body (`sforge issue show N --json`), creates issues (`sforge issue create`), and
starts a task from an issue as the start page does ([home.md](home.md)). It is the rail item under 工作區, without a
count. Source: `src/Sforge.App/ViewModels/IssuesViewModel.cs`, `src/Sforge.App/Views/IssuesView.xaml`,
`src/Sforge.App.Core/Issues/`, `SforgeCli.Issue*Async`.

- Reads: every time the page is shown, on 重新整理 (F5), after an issue was created, after 只看指派給我 changes, and
  when a chat started from an issue links to its workspace. Never on a timer. While a read runs the old rows stay,
  faded, and `IssuesRefreshText` says 正在更新…; after it, 剛剛更新 / N 分鐘前更新. The first read shows
  `IssuesLoading` and no count.
- Layout: the toolbar (新增 issue, the page's one filled button; the search; 只看指派給我; the label filter chip),
  the new-issue form under it when open, then the list (380 wide) beside the selected issue's body.
- A row: `#N`, the title (two lines at most, all of it in the tooltip), label chips, `@assignees`, the updated time,
  the task state, and one button. The list keeps the CLI's order (newest update first). Exactly 100 issues shows
  `IssuesLimitNote` (the CLI lists at most 100).
- In a group the list is one of all repositories, newest update first, and each row names its repository (`IssueRepo-<n>`).
  `IssuesRepoFilterComboBox` shows all or one, the form's `NewIssueRepoComboBox` (建立在) picks where a new issue goes. Every
  repository is read on its own: a slow one does not hold back the others, and one that fails says why in `IssuesError-<r>`.
  Reading an issue or creating one leaves the current repository; a start, 到工作區 and 看對話 make the issue's one current.
- Task state of a row (issue-session-link), first that applies:
  1. the list's `workshop` of the issue is set -> 工作中 · <id>, `IssueWorkspace-<n>` 到工作區 (opens its content on the workspaces page);
  2. a chat whose first message was composed for this issue is linked to a listed workspace -> the same;
  3. the newest such chat not linked and not removed from the workspace list: claude did not
     start -> red 沒有開始：<reason>, `IssueChat-<n>` 看對話 and `IssueRetry-<n>` 再試一次 (restarts the same chat);
     the agent's turn ended without a workspace -> neutral agent 停下來了，還沒有建立工作區 and 看對話, no new start;
     otherwise -> 正在建立工作區… with 建立中… (disabled);
  4. otherwise -> 開工作.
  The chat's first message carries the issue number (`NewTaskPrompt.ComposeForIssue`), so a restart of the app keeps
  these states. The chat's row in 對話 and its row in the workspace list show `#N title`.
- 開工作 starts the chat (`IAgentSessions.StartIssueTaskAsync`) and goes to the workspaces page with it selected and its
  conversation on the right, unless the developer left the page meanwhile. A start that fails stays on the page and says why.
  Without Claude Code every 開工作 and 建立並開工作 is disabled and `IssuesStartUnavailableText` says why.
- Search (Ctrl+F; Esc clears) filters the read list on the page: title or label containing the text (any case), or
  the number (`58` or `#58`). A label chip filters by that label (`IssuesLabelFilter` 標籤：<label>; the chip again
  or `IssuesLabelFilterClear` clears it). With a filter the count reads `shown / total`. 只看指派給我 reads again
  with `--assignee @me` and is kept per repository in `<data folder>\issues.json`.
- The body: `IssueDetailNumber` #N · 未關閉, the title, author and times, labels, the row's state with its button
  (filled), 在瀏覽器開啟 ↗, and the Markdown body (這個 issue 沒有內文。 when blank). A late answer for an issue
  that is no longer selected is dropped. Up and Down change the issue; Enter presses the selected row's button.
- New issue: the title is required, the body optional. 建立 (Ctrl+Enter) or 建立並開工作; the form is locked while it
  creates (`NewIssueStatus` 正在建立 issue…), a failure shows `NewIssueError` and keeps the text. Success closes and
  clears the form, reads again, selects the new issue (clearing a search or label that would hide it), and shows the
  Snackbar 已建立 #N with 在瀏覽器開啟. 取消 (Esc) closes an empty form at once; with text it asks in the form
  first (`NewIssueDiscardConfirm` 要丟掉輸入的內容嗎？, 丟掉 / 繼續編輯; Esc again keeps editing).
- CLI without the issue command (`Unknown command`, exit 64, the plugin's 0.5.0): only `IssuesTooOld` (how to update)
  and 重新整理. A failed read shows `IssuesError` 無法讀取 issue：<CLI message>, above the old list when there is one.

## Entry points
- `NavIssues` (rail).

## Native AutomationIds

`<n>` is the issue's number, in a group `<r>-<number>`.

| AutomationId | What it is |
|---|---|
| `IssuesPageTitle`, `IssuesCount`, `IssuesLead`, `IssuesRefreshText`, `IssuesRefresh` | Header |
| `IssuesNew`, `IssuesSearch`, `IssuesSearchClear`, `IssuesMineOnly`, `IssuesLabelFilter`, `IssuesLabelFilterClear`, `IssuesStartUnavailableText` | Toolbar |
| `IssuesLoading`, `IssuesEmpty`, `IssuesError`, `IssuesTooOld`, `IssuesNoMatch`, `IssuesNoMatchClear`, `IssuesLimitNote` | Page states |
| `IssuesRepoFilterComboBox`, `IssueRepo-<n>`, `NewIssueRepoComboBox`, `IssuesError-<r>` | Group only |
| `IssuesList`, `IssueRow-<n>`, `IssueNumber-<n>`, `IssueTitle-<n>`, `IssueAssignees-<n>`, `IssueTime-<n>`, `IssueLabel-<n>-<label>` | Rows (spaces in a label become `-`) |
| `IssueStatus-<n>`, `IssueStart-<n>`, `IssueRetry-<n>`, `IssueWorkspace-<n>`, `IssueChat-<n>` | A row's task state and buttons |
| `IssueDetail`, `IssueDetailNumber`, `IssueDetailTitle`, `IssueDetailMeta`, `IssueDetailLabel-<label>`, `IssueDetailOpenBrowser`, `IssueDetailBody` | The selected issue |
| `IssueDetailStatus-<n>`, `IssueDetailStart-<n>`, `IssueDetailRetry-<n>`, `IssueDetailWorkspace-<n>`, `IssueDetailChat-<n>` | Its state and buttons |
| `IssueDetailLoading`, `IssueDetailError`, `IssueDetailReload`, `IssueDetailNone` | Body states |
| `NewIssuePanel`, `NewIssueTitle`, `NewIssueBody`, `NewIssueCreate`, `NewIssueCreateAndStart`, `NewIssueCancel`, `NewIssueStatus`, `NewIssueError` | The form |
| `NewIssueDiscardConfirm`, `NewIssueDiscard`, `NewIssueKeepEditing` | The discard question |
| `MainSnackbar` | 已建立 #N (shell) |

## Cases

### cli.issue-list, cli.issue-show, cli.issue-create  [auto]
- `SforgeCli` runs `issue list [--assignee @me]`, `issue show N`, `issue create --title T [--body B]` with `--json`
  in the repository; missing lists become empty, a null body an empty string; exit 64 / Unknown command is TooOld.
  Evidence: `dotnet test -c Release --filter "AC=cli.issue-list|AC=cli.issue-show|AC=cli.issue-create"`
  (SforgeCliIssueTests).

### issues.task-prompt  [auto]
- The first message of a task from an issue: the new-task header, then the instruction to read it with
  `sforge issue show N` and start with `sforge start --issue N`, then `#N title`; the request read back is `#N title`,
  the issue number read back is N (none for other messages). Evidence: IssueTaskPromptTests.

### issues.page-states, issues.rows, issues.filters, issues.refresh-triggers, issues.detail, issues.start-task, issues.create  [auto]
- The page's ViewModel with a fake issue source, as described above. Evidence:
  `dotnet test -c Release --filter "AC=issues.page-states|AC=issues.rows|AC=issues.filters|AC=issues.refresh-triggers|AC=issues.detail|AC=issues.start-task|AC=issues.create"`
  (Issues*Tests, IssueSettingsTests).

### issues.group-list, issues.start  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (GroupIssuesPageTests, IssueListWidthTests, NewTaskStartTests).

### issues.live  [agent]
- Preconditions: Release build; `--sforge` a CLI with the issue command (for example `.sforge/scratch/cli/sforge.exe`
  built from the sforge-cli task), `--repo` a sforge-app worktree; 2-3 test issues on the repository's GitHub (the
  developer agreed to create and close them for the check).
- Steps:
  1. `sforge ui click NavIssues` -> the open issues are listed; `IssuesCount` equals the count of
     `sforge issue list --json`.
  2. `sforge ui click IssueRow-<n>` -> `IssueDetailBody` shows its body; `IssuesSearch`, an `IssueLabel-<n>-<label>`
     chip and `IssuesMineOnly` filter as described above.
  3. `IssuesNew`, type a title into `NewIssueTitle`, `NewIssueCreate` -> the issue exists on GitHub, the list is read
     again with it selected, `MainSnackbar` 已建立 #N.
  4. `IssueStart-<n>` on a test issue -> the workspaces page with `PendingRow-<sid>` selected and its conversation on the
     right; the issue's row says 建立中…; after the agent ran
     `sforge start --issue N` the row says 工作中 · <id> and the new workspace's req frontmatter has `issue: <url>`;
     `IssueWorkspace-<n>` opens its content.
  5. Afterwards abandon the test workspace and close the test issues.
- Evidence: tree.txt, screenshots, the output of `sforge issue list --json`.

### issues.live-too-old  [agent]
- Preconditions: Release build; `--sforge` the plugin's pinned 0.5.0 (no issue command).
- Steps:
  1. `sforge ui click NavIssues` -> `IssuesTooOld` shows the update text and `IssuesRefresh`; no `IssuesList`,
     `IssuesSearch` or `IssuesNew` in the tree.
- Evidence: tree.txt, screenshot.

## States
loading: `IssuesLoading` / refreshing: old rows faded, 正在更新… / empty: `IssuesEmpty` / no match: `IssuesNoMatch` /
error: `IssuesError` (old list kept) / too old: `IssuesTooOld` only / no Claude Code: `IssuesStartUnavailableText`,
start buttons disabled / body: none, loading, error with reload, loaded, no body.

## Gotchas
- 再試一次 restarts the same chat (`AgentSessions.RestartAsync`, as in its conversation); when its claude never
  answered, the restart sends the first message again (retry-resend) and the row goes back to 建立中…; the transcript
  still holds the message once. A chat whose claude answered is only restarted.
- A linked chat counts as 工作中 only while its workspace is in the hub's list.
