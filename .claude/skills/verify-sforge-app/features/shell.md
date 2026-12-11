# Shell

The main window (title "<repository> - sforge"; its title bar is in [titlebar.md](titlebar.md)): a navigation rail on the left with Inbox, Workspaces and Chat, the selected page in
the middle (the workspace list, see workspaces.md; the inbox, see inbox.md; Chat shows only its title for now), and
the chat panel on the right. Entering a repository selects Workspaces (shell.landing); the first full read switches
to the inbox when something waits (inbox.landing). The Inbox item shows the inbox count (`NavInboxCount`). The chat panel collapses
to a thin edge with a toggle button. DialogHost and Snackbar live in the main area only and never cover the chat
panel (the standard WebView2 control would hide them).

## Entry points
- Navigation rail items `NavInbox`, `NavWorkspaces`, `NavChat` (mouse click).
- Chat panel toggle `ChatPanelToggle`.

## Cases

### shell.navigation  [agent]
- Preconditions: app launched, `ChatPanelStatus` connected.
- Steps:
  1. Look at the rail -> `sforge ui tree --id Navigation` -> TabItems `NavInbox`, `NavWorkspaces`, `NavChat`
     ("收件匣", "工作區", "對話" with `--locale zh-TW`).
  2. Select Workspaces -> `sforge ui click NavWorkspaces`, `sforge ui read WorkspacesPageTitle` -> "工作區".
  3. Select Chat -> `sforge ui click NavChat`, `sforge ui read ChatPageTitle` -> "對話".
  4. Select Inbox -> `sforge ui click NavInbox`, `sforge ui read InboxPageTitle` -> "收件匣".
- Evidence: tree.txt of `Navigation`, one screenshot per page.

### shell.landing  [auto]
- Entering the app selects `NavWorkspaces` and shows the workspace list; the rail order stays Inbox, Workspaces,
  Chat. The later switch to the inbox is inbox.landing (inbox.md). Evidence: `dotnet test -c Release --filter "AC=shell.landing"` (MainViewModelTests).

### shell.chat-panel  [agent]
- Preconditions: app launched, `ChatPanelStatus` connected.
- Steps:
  1. Panel open -> `sforge ui tree --id ChatPanel` -> `ChatPanelToggle`, `ChatPanelStatus`, `ChatWebView`.
  2. Collapse -> `sforge ui click ChatPanelToggle`, `sforge ui tree --id ChatPanel` -> `ChatPanelToggle` and an
     empty unnamed `Text`; no `ChatPanelStatus`, no `ChatWebView`; the screenshot shows a thin edge with the toggle.
  3. Expand -> `sforge ui click ChatPanelToggle`, `sforge ui wait ChatPanelStatus --match "網頁已連線"` -> the
     status and page are back.
- Evidence: tree.txt before and after, screenshots open and collapsed.

## States
default: panel open / collapsed: thin edge / empty: Inbox and Chat are empty for now / loading, error: see bridge.md /
disabled: n/a

## Gotchas
- Page titles exist only on the page that is shown; read a title after selecting its item.
- While the panel is collapsed, `sforge ui read ChatPanelStatus` fails with "No control": expected, the status is
  hidden.
