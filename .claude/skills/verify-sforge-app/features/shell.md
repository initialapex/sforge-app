# Shell

The main window (title "<repository> - sforge"; its title bar is in [titlebar.md](titlebar.md)): a navigation rail on the left with Inbox, Workspaces, Issues, Chat and Notes (quick-notes.md), the selected page in
the middle (the workspace list, see workspaces.md; the inbox, see inbox.md; Issues, see issues.md; Chat, the chats and the app's workspace conversations,
see chats.md), and the chat panel on the right, hidden on the Chat page and on 總覽. Ctrl+N anywhere opens a new chat on the Chat page. Opening a group lands on 總覽. Entering a single repository selects Workspaces (shell.landing); the first full read switches
to the inbox when something waits (inbox.landing). With a repository group open, 總覽 (`NavOverview`) is the first item ([groups.md](groups.md)). The Inbox item shows the inbox count (`NavInboxCount`). The chat panel collapses
to a thin edge with a toggle button and the shown agent's state dot. DialogHost and Snackbar live in the main area only and never cover the chat
panel (the standard WebView2 control would hide them).

## Entry points
- Navigation rail items `NavInbox`, `NavWorkspaces`, `NavIssues`, `NavChat`, `NavNotes` (mouse click).
- Chat panel toggle `ChatPanelToggle`.

## Cases

### shell.navigation  [agent]
- Preconditions: app launched.
- Steps:
  1. Look at the rail -> `sforge ui tree --id Navigation` -> TabItems `NavInbox`, `NavWorkspaces`, `NavIssues`,
     `NavChat`, `NavNotes` ("收件匣", "工作區", "Issues", "對話", "筆記" with `--locale zh-TW`).
  2. Select Workspaces -> `sforge ui click NavWorkspaces`, `sforge ui read WorkspacesPageTitle` -> "工作區".
  3. Select Chat -> `sforge ui click NavChat` -> `ChatListPane` and `ChatPageWebView`, no `ChatPanel` (chats.md).
  4. Select Inbox -> `sforge ui click NavInbox`, `sforge ui read InboxPageTitle` -> "收件匣".
  5. Select Issues -> `sforge ui click NavIssues`, `sforge ui read IssuesPageTitle` -> "Issues" (issues.md).
- Evidence: tree.txt of `Navigation`, one screenshot per page.

### shell.landing  [auto]
- Entering the app selects `NavWorkspaces` and shows the workspace list; the rail order stays Inbox, Workspaces,
  Issues, Chat, Notes (shell.issues-nav, issues.md). The later switch to the inbox is inbox.landing (inbox.md). Evidence: `dotnet test -c Release --filter "AC=shell.landing"` (MainViewModelTests).

### shell.chat-panel  [agent]
- Preconditions: app launched; a workspace with an idle app session is shown in the panel (chat-panel.md).
- Steps:
  1. Panel open -> `sforge ui tree --id ChatPanel` -> `ChatPanelToggle` and `ChatWebView`, no `ChatPanelStatus`;
     compare the screenshot with the prototype, light and dark (the page's theme can be emulated; the Windows theme
     is the developer's).
  2. Collapse -> `sforge ui click ChatPanelToggle` -> a thin edge with the toggle and `ChatPanelState` 閒置; no
     `ChatWebView`.
  3. Expand -> `sforge ui click ChatPanelToggle` -> the same conversation is there (read the page).
- Evidence: trees before and after, screenshots open and collapsed.

## States
default: panel open / collapsed: thin edge / loading, error: see bridge.md / empty, disabled: n/a

## Gotchas
- Page titles exist only on the page that is shown; read a title after selecting its item.
- `ChatPanelStatus` is in the tree only while the page loads or failed.
