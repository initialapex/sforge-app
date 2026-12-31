# Shell

The main window (title "<repository> - sforge"; its title bar is in [titlebar.md](titlebar.md)): a navigation rail on the
left with 新工作, 工作區 and 對話, and the selected page beside it. Opening a repository or a group shows the start
page ([home.md](home.md)); what waits is counted on the rail ([waiting.md](waiting.md)) and never changes the page. The pages:
[workspaces.md](workspaces.md) with the content ([detail.md](detail.md)) or the conversation
([conversation.md](conversation.md)) of the selected row, and [chats.md](chats.md).

Keys on every page, also from a web page: Ctrl+0 the start page, Ctrl+N a new chat on the Chat page, F8 the next matter
that waits ([waiting.md](waiting.md)), Ctrl+1 to 9 the repositories of a group ([groups.md](groups.md)).

A dialog (`CloseQuestion`, the language restart) hides the conversation's web page while it asks, for WPF cannot draw over the
standard WebView2 control. The Snackbar keeps off it.

## Entry points
- Rail items `NewTaskButton`, `NavWorkspaces`, `NavChat`.

## Cases

### shell.navigation  [agent]
- Preconditions: app launched.
- Steps:
  1. Look at the rail -> `sforge ui tree --id Navigation` -> TabItems `NewTaskButton`, `NavWorkspaces`, `NavChat`
     ("新工作", "工作區", "對話" with `--locale zh-TW`), the first one selected.
  2. `sforge ui click NavWorkspaces`, `sforge ui read WorkspacesPageTitle` -> "工作區".
  3. `sforge ui click NavChat` -> `ChatListPane` and `ChatPageWebView`.
  4. `sforge ui click NewTaskButton`, `sforge ui read HomePageTitle` -> "要做什麼？".
- Evidence: tree.txt of `Navigation`, one screenshot per page.

### shell.landing, shell.issues-nav, shell.rail-without-notes-issues, start.no-notes  [auto]
- The start page is the landing page; the rail is 新工作, 工作區, 對話 in both languages (shell.issues-nav holds the Chinese
  titles); the start screen has no notes button.
- `dotnet test -c Release --filter "AC=<case id>"` (MainViewModelTests, RemovedNotesAndIssuesTests).

### shell.notes-issues-gone-live  [agent]
- Preconditions: a `--data-dir` of this run whose `notes\Unsorted.md` holds a pending note of an older version; the desktop
  unlocked; no other sforge-app that has Ctrl+Alt+N.
- Steps:
  1. The start screen has no `StartNotes`, and the process has no window but the main one.
  2. In a repository the rail has the three items, and each opens its page.
  3. send-keys `-Keys Ctrl+Alt+N` -> the process shows no new window.
  4. The tray menu has no quick note and no floating icon ([tray.md](tray.md)).
  5. After 60 s the notes file has the hash it had before the start.
- Evidence: UI trees, screenshots, window list, hashes.

## Gotchas
- A page other than 工作區 and 對話 exists only while it shows: read a title after selecting its item. Those two stay in the
  window with their web pages, which the UI Automation tree leaves out while they are hidden.
