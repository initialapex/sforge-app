# Shell

The main window (title "<repository> - sforge"; its title bar is in [titlebar.md](titlebar.md)): a navigation rail on the
left with 新工作, 工作區, Issues, 對話 and 筆記, and the selected page beside it. Opening a repository or a group shows the start
page ([home.md](home.md)); what waits is counted on the rail ([waiting.md](waiting.md)) and never changes the page. The pages:
[workspaces.md](workspaces.md) with the content ([detail.md](detail.md)) or the conversation
([conversation.md](conversation.md)) of the selected row, [issues.md](issues.md), [chats.md](chats.md),
[quick-notes.md](quick-notes.md).

Keys on every page, also from a web page: Ctrl+0 the start page, Ctrl+N a new chat on the Chat page, F8 the next matter
that waits ([waiting.md](waiting.md)), Ctrl+1 to 9 the repositories of a group ([groups.md](groups.md)).

A dialog (`CloseQuestion`, the language restart) hides the conversation's web page while it asks, for WPF cannot draw over the
standard WebView2 control. The Snackbar keeps off it.

## Entry points
- Rail items `NewTaskButton`, `NavWorkspaces`, `NavIssues`, `NavChat`, `NavNotes`.

## Cases

### shell.navigation  [agent]
- Preconditions: app launched.
- Steps:
  1. Look at the rail -> `sforge ui tree --id Navigation` -> TabItems `NewTaskButton`, `NavWorkspaces`, `NavIssues`,
     `NavChat`, `NavNotes` ("新工作", "工作區", "Issues", "對話", "筆記" with `--locale zh-TW`), the first one selected.
  2. `sforge ui click NavWorkspaces`, `sforge ui read WorkspacesPageTitle` -> "工作區".
  3. `sforge ui click NavIssues`, `sforge ui read IssuesPageTitle` -> "Issues".
  4. `sforge ui click NavChat` -> `ChatListPane` and `ChatPageWebView`.
  5. `sforge ui click NewTaskButton`, `sforge ui read HomePageTitle` -> "要做什麼？".
- Evidence: tree.txt of `Navigation`, one screenshot per page.

### shell.landing, shell.issues-nav  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (MainViewModelTests).

## Gotchas
- A page other than 工作區 and 對話 exists only while it shows: read a title after selecting its item. Those two stay in the
  window with their web pages, which the UI Automation tree leaves out while they are hidden.
