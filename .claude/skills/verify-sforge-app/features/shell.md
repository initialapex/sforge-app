# Shell

The main window (title "<repository> - sforge"; its title bar is in [titlebar.md](titlebar.md)): a navigation rail on the
left with Workspaces, Issues, Chat and Notes (quick-notes.md), and 總覽 (`NavOverview`) first when a repository group is open
([groups.md](groups.md)); the selected page in the middle (the workspace list, see workspaces.md; Issues, see issues.md; Chat,
the chats and the app's workspace conversations, see chats.md); and the chat panel on the right, hidden on the Chat page and
on 總覽. Ctrl+N anywhere opens a new chat on the Chat page; F8 goes to the next matter that waits ([in-place.md](in-place.md)). Opening a group starts on 總覽, a single repository on Workspaces
(shell.landing), and what waits never changes the page. The rail counts what waits ([waiting.md](waiting.md)). The chat panel collapses
to a thin edge with a toggle button and the shown agent's state dot. DialogHost and Snackbar live in the main area only and never cover the chat
panel (the standard WebView2 control would hide them).

## Entry points
- Navigation rail items `NavWorkspaces`, `NavIssues`, `NavChat`, `NavNotes` (mouse click).
- Chat panel toggle `ChatPanelToggle`.

## Cases

### shell.navigation  [agent]
- Preconditions: app launched.
- Steps:
  1. Look at the rail -> `sforge ui tree --id Navigation` -> TabItems `NavWorkspaces`, `NavIssues`,
     `NavChat`, `NavNotes` ("工作區", "Issues", "對話", "筆記" with `--locale zh-TW`).
  2. Select Workspaces -> `sforge ui click NavWorkspaces`, `sforge ui read WorkspacesPageTitle` -> "工作區".
  3. Select Chat -> `sforge ui click NavChat` -> `ChatListPane` and `ChatPageWebView`, no `ChatPanel` (chats.md).
  4. Select Issues -> `sforge ui click NavIssues`, `sforge ui read IssuesPageTitle` -> "Issues" (issues.md).
- Evidence: tree.txt of `Navigation`, one screenshot per page.

### shell.landing  [auto]
- Entering the app selects `NavWorkspaces` and shows the workspace list; the rail order is Workspaces,
  Issues, Chat, Notes (shell.issues-nav, issues.md). It stays there when something waits (waiting.no-inbox). Evidence: `dotnet test -c Release --filter "AC=shell.landing"` (MainViewModelTests).

### shell.chat-panel  [agent]
- Preconditions: app launched with a new data folder; a workspace with an idle app session is shown in the panel (chat-panel.md).
- Steps:
  1. The panel is collapsed; `sforge ui click ChatPanelToggle`, `sforge ui tree --id ChatPanel` -> `ChatPanelToggle` and `ChatWebView`, no `ChatPanelStatus`;
     compare the screenshot with the prototype, light and dark (the page's theme can be emulated; the Windows theme
     is the developer's).
  2. Collapse -> `sforge ui click ChatPanelToggle` -> a thin edge with the toggle and `ChatPanelState` 閒置; no
     `ChatWebView`.
  3. Expand -> `sforge ui click ChatPanelToggle` -> the same conversation is there (read the page).
- Evidence: trees before and after, screenshots open and collapsed.

## States
default: collapsed, a thin edge / expanded: as it was left, or for now by what opens a chat ([chat-panel.md](chat-panel.md)) / loading, error: see bridge.md / empty, disabled: n/a

## Gotchas
- Page titles exist only on the page that is shown; read a title after selecting its item.
- `ChatPanelStatus` is in the tree only while the page loads or failed.
