# Start page (新工作)

The page every repository and every group opens on: one box for a new task. It lists nothing; what waits is the count on
`NavWorkspaces` ([waiting.md](waiting.md)).

The box is the app's message box, with attachments and marked files ([message-box.md](message-box.md)); in a group every mark names
its repository. It takes one or more lines (Enter; three lines high, growing to eight), Ctrl+Enter or `NewTaskStart` starts. The task's chat starts with
`/sforge:forge` and the request as its first message. The app then goes to the workspaces page with the new row selected, its
conversation on the right and the focus in the message box ([workspaces.md](workspaces.md)), unless the developer went to
another page meanwhile. In a group the task starts in the repository picked in `NewTaskRepoComboBox`, which is the current one
until another is picked, and that repository becomes the current one.

A start that fails keeps the text and says why. The unsent text, the picked repository and the error are kept per repository
until the app ends.

## Entry points
- Opening a repository or a group, after its environment check when that has something left ([envcheck.md](envcheck.md)).
- `NewTaskButton`, the first item of the rail, or Ctrl+0 on any page: the focus is in the box.

## AutomationIds

| AutomationId | What it is |
|---|---|
| `HomePage`, `HomePageTitle` | The page and its title 要做什麼？ |
| `NewTaskPanel`, `NewTaskBox`, `NewTaskStart` | The box and 開始 (正在開始… while it starts; disabled while the box has no text, also with attachments). The box is locked while it starts |
| `NewTaskRepoLabel`, `NewTaskRepoComboBox` | 開在, group only: the repositories by name, "<r>（目前）", and disabled "<r>（讀不到）" |
| `NewTaskHint` | Ctrl+Enter 開始 and what starts |
| `NewTaskError` | In place of the hint: 沒有開始：<reason>。 |
| `NewTaskUnavailableText` | In place of the hint without Claude Code: the box and 開始 are disabled |

## Cases

### home.landing, home.start, home.start-failed, home.other-repo, home.shortcuts  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (HomePageTests, HomeViewModelTests, NewTaskStartTests, RailCountTests).

### home.input-only  [agent]
- Preconditions: the group fixture ([groups.md](groups.md)), then one of its repositories alone (`--repo`).
- Steps:
  1. Read the start page -> only the title, the box, 開始 and the hint; with the group also `NewTaskRepoComboBox`.
  2. Capture it at 1280x800 and 800x500, light and dark ([theme.md](theme.md)) -> no text is cut.
- Evidence: UI trees, captures.

### home.live  [agent]
- Preconditions: a group with the probe repository, a real, logged-in claude, started as [conversation.md](conversation.md) says.
- Steps:
  1. Type a small request, `NewTaskStart` -> the workspaces page: `PendingRow-<sid>` selected, its conversation on the right.
     The agent starts a task -> the row becomes `WorkspaceRow-<id>`, still selected, with the same conversation.
  2. 開啟, 對話 and F8 through the list -> `WorkspacesListPane` stays; at 1280x800 and 800x500, light and dark, nothing is cut
     or covered.
- Evidence: UI trees, DOM dumps, captures, `sforge list --json` of the repository.

## Gotchas
- `sforge ui type NewTaskBox` replaces the text. For typing with the real keyboard, read the box before the start:
  [scripts/send-keys.ps1](../scripts/send-keys.ps1) once typed "thedline" for "the line".
