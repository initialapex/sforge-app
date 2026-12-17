# Chats (the 對話 page)

The 對話 page is where the developer prompts the app's agent without picking a workspace first. The list on the left
(320 px) has every chat of the repository and every workspace conversation the app started, newest activity first; a
row waiting for a permission keeps its place, gets an orange left line, a bold title and 等你允許. The middle is the
same chat web page as the panel (`src/Sforge.App.Web/chat`, loaded as `chat/index.html?in=page`) showing the selected
row; the right-side chat panel is hidden while this page is shown and comes back on the other pages. Like the panel,
the page stays in the window while other pages show (hidden, not in the UI tree): its web page is never reloaded, so the
selection, a composer's unsent text, opened tool outputs and the draft's prompt are still there on return.

- New chat (`NewChatButton`, or Ctrl+N anywhere in the app): the 對話 page with a selected draft row 新對話 · 尚未送出
  on top and the prompt 要做什麼? in the middle, its box focused. Ctrl+Enter starts a headless claude in the
  repository root with no workspace (`AgentSessions.StartChatAsync`); the row is titled with the prompt's first line,
  also when claude fails to start. Several chats run at once. Selecting another row without typing drops the draft.
- When `sforge list` names a chat's session under a workspace, the row gets the workspace chip (new until the
  conversation is opened) and the conversation shows the green 已開工作區 card; 到工作區 and the chip open the
  workspace detail. The chat keeps its own working directory when it resumes.
- Delete (hover, selected row or the Delete key; chats only, not workspace conversations): the row turns into
  刪除「title」? with focus on 刪除; Enter deletes, Esc cancels. A running chat is stopped first. A deleted linked chat
  leaves the list; its workspace keeps the conversation as `ChatRow-ws-<workspace id>`.
- Search (Ctrl+F on this page) matches titles and last replies, case-insensitive; no match shows
  沒有符合「…」的對話 and 清除搜尋. With no conversation at all the page shows only the empty text, whatever the search
  box holds (no-chats-wins); the two never show together.
- A failed chat shows 失敗 and 再試一次 (resumes the same session); a chat whose Claude Code transcript is gone is
  read-only: the composer is replaced by a note and 開新對話.
- The inbox's permission or failure of a chat without a workspace carries the chat's title; that title opens the chat
  here (`InboxItemChat-<session id>`). Chats are kept across restarts (`<data folder>\sessions\<session id>\`).
- While this page shows, an inbox link to a workspace's conversation (the 已送出給 agent Snackbar's 看對話 included)
  selects that workspace's row here instead of opening the hidden panel.
- The shell's Snackbar (`MainSnackbar`) keeps to the bottom of the list pane on this page, as wide as the pane, its
  action on its own line below the text: the middle is a WebView2, which covers native overlays. Elsewhere it spans
  the main area. Closing or restarting the app counts a working chat as an agent at work.

## Entry points
- `NavChat` (rail), Ctrl+N anywhere, `InboxItemChat-<session id>` (inbox item of a chat without a workspace).

## Native AutomationIds

| AutomationId | What it is |
|---|---|
| `ChatListPane`, `NewChatButton`, `ChatSearchTextBox`, `ChatListBox` | The list pane |
| `ChatRow-draft`, `ChatRow-<session id>`, `ChatRow-ws-<workspace id>` | Rows: the draft, a chat, a workspace conversation |
| `ChatWorkspaceChip-<row id>`, `ChatDeleteButton-<row id>` | A row's chip and delete (`<row id>` is the key without `ChatRow-`) |
| `ChatDeleteQuestion-<row id>`, `ChatDeleteConfirmButton-<row id>`, `ChatDeleteCancelButton-<row id>` | The in-row question |
| `ChatListEmptyText`, `ChatNoMatchText`, `ChatClearSearchButton` | Empty list, no match |
| `ChatPageWebView` | The conversation in the middle |

## The page's `data-id`s

Those of [chat-panel.md](chat-panel.md), plus: `chat-new-title`, `chat-new-intro` (the draft's prompt, with
`chat-composer` and `chat-send`); `chat-workspace` (header chip); `chat-workspace-opened`, `chat-workspace-go` (the
已開工作區 card); `chat-failed`, `chat-retry`; `chat-readonly`, `chat-readonly-new`. Read the page with
`scripts/chat-page.ps1 -Page page` (the default `-Page panel` is the right-side panel).

Ctrl+N and Ctrl+F are keys, not clicks: bring the window to the front (`scripts/window.ps1 -Action front`) and send
them with `[System.Windows.Forms.SendKeys]::SendWait('^n')` after `Add-Type -AssemblyName System.Windows.Forms`.

## Cases

### chats.new-in-main, chats.link-workspace, chats.list, chats.draft, chats.kept, chats.delete, chats.search, chats.search-without-chats, chats.failed-readonly  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (ChatsTests, ChatsViewModelTests, ChatHistoryTests,
  ClaudeTranscriptsTests). The page client, the bridge's conversation key and the inbox link have their own tests
  (ChatPageViewModelTests, ConversationKeyTests, InboxChatLinkTests, ChatStartFailureTests).

### chats.page  [agent]
- Preconditions: a throwaway repository with sforge set up (`git init`, one commit, `sforge setup`), not the probe
  repository of chat-panel.md if it has workspaces you need; the app launched on it with `--claude-args` as in
  chat-panel.md (a real, logged-in claude; a few cents) and `--remote-debugging-port` for the page.
- Steps:
  1. `sforge ui click NavChat` -> `ChatListPane`, `NewChatButton`, `ChatPageWebView`; no `ChatPanel` in the tree.
  2. Ctrl+N -> `ChatRow-draft`; the page has `chat-new-title` 要做什麼? and `document.activeElement` is
     `chat-composer`.
  3. Type a question (set the box as chat-panel.md shows), Ctrl+Enter -> a `ChatRow-<session id>` titled with the
     first line; the reply streams in `chat-stream`; the row shows the reply's first line.
  4. `sforge ui close`, launch again with the same data folder, `NavChat` -> the row is there and selecting it shows
     the conversation.
- Evidence: trees, DOM dumps, screenshots in `.sforge/evidence/chats.page/`.

### chats.opens-workspace  [agent]
- Preconditions: as chats.page.
- Steps:
  1. A new chat asking for a small code change (the agent runs `/sforge:forge` and starts a workspace) ->
     `NavWorkspaces` lists it; back on 對話 the row has `ChatWorkspaceChip-<session id>`; the page has
     `chat-workspace-opened`.
  2. Click `chat-workspace-go` -> the workspace detail page of that workspace.
  3. Clean up: `sforge abandon <id> --yes --reason verify` in the throwaway repository.
- Evidence: trees, DOM dumps, screenshots in `.sforge/evidence/chats.opens-workspace/`.

### chats.empty-states  [agent]
- Preconditions: the app launched with a new data folder and `--claude-args "--no-such-option-xyz"`: claude exits at
  once with `unknown option`, so a chat's row stays (失敗, titled with the prompt) without spending tokens.
- Steps:
  1. No chat, `NavChat`, type `abc` into `ChatSearchTextBox` -> `ChatListEmptyText` only; no `ChatNoMatchText` or
     `ChatClearSearchButton`.
  2. Clear the search (`sforge ui type ChatSearchTextBox '""'`: PowerShell 5.1 drops a bare empty argument), start one
     chat, search `zzz` -> `ChatNoMatchText` and `ChatClearSearchButton`; no `ChatListEmptyText`.
  3. `ChatClearSearchButton` -> the chat's row is back; neither text shows.
- Evidence: trees and screenshots in `.sforge/evidence/chats.empty-states/`.

### chats.look  [manual]
- The developer compares the page in light and dark with `.sforge/scratch/chat-page-v1.html` of the task that
  added it.
