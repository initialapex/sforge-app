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
  also when claude fails to start: the draft is gone and the chat shows the message, the reason and 再試一次. Several chats run at once. Selecting another row without typing drops the draft.
- Several unsent drafts: Ctrl+N or 新對話 while a draft holds text keeps it as its own row (titled with its first
  line, 尚未送出, with delete) and selects a new empty draft; a selected empty draft is reused. Drafts are on top,
  newest first, and live only while the app runs. Each has its own key: `ChatRow-draft`, then `ChatRow-draft-2`, ...
  (never reused in a run); the page's `draft` message names it. Selecting a draft puts the focus in its box, so the
  Delete key deletes a draft only from the list (Tab from the search box); its delete button works on hover or
  selection. A chat's own unsent composer text is kept per chat, as before.
- A chat links to a workspace the moment its lead's EnterWorktree result arrives (`tool_use_result.worktreePath` of a
  main-agent line, not an error; `ClaudeSession` raises `WorktreeEntered`): the listed workspace whose path is that
  folder (full path, either separator, no trailing one, any case) gets it, before any hook wrote a session file. A
  worktree the list does not have yet links on the next list. `sforge list` naming the chat's session under a workspace
  links it too. Only unlinked chats move: a workspace's session or a linked chat that enters another worktree stays. The
  link is saved in the session history, so a restart keeps it. A linked row gets the workspace chip (new until the
  conversation is opened) and the conversation shows the green 已開工作區 card; 到工作區 and the chip open the workspace
  detail. The chat keeps its own working directory when it resumes.
- A chat started from the workspaces page's new-task box ([workspaces.md](workspaces.md)) is titled with the request's
  first line, without the `/sforge:forge` line and instruction sent ahead of it.
- When its workspace ends the chat stays; the row's chip reads 已結束, muted and disabled, and so do the header chip and
  the card, which loses 到工作區.
- Delete (hover, selected row or the Delete key; chats only, not workspace conversations): the row turns into
  刪除「title」? with focus on 刪除; Enter deletes, Esc cancels. A running chat is stopped first. A deleted linked chat
  leaves the list; its workspace keeps the conversation as `ChatRow-ws-<workspace id>`.
- Search (Ctrl+F on this page) matches titles and last replies, case-insensitive; no match shows
  沒有符合「…」的對話 and 清除搜尋. With no conversation at all the page shows only the empty text, whatever the search
  box holds (no-chats-wins); the two never show together.
- A failed chat shows 失敗 and 再試一次 (resumes the same session; when its claude did not start or ended before it
  answered, it sends the first message again, which the chat still holds once); a chat whose Claude Code transcript is gone is
  read-only: the composer is replaced by a note and 開新對話.
- A chat without a workspace that waits (a permission, a question, a failure) is counted in `NavChatCount`; with a group it
  also has a row on 總覽 (`OverviewChat-<r>-<session id>`) that opens it here. 不用處理 (`chat-dismiss`, beside 再試一次 of a failed
  chat) takes it out of both; the chat stays. Chats are kept across restarts (`<data folder>\sessions\<session id>\`).
- While this page shows, a link to a workspace's conversation (the 已送出給 agent Snackbar's 看對話 included)
  selects that workspace's row here instead of opening the hidden panel.
- The shell's Snackbar (`MainSnackbar`) keeps to the bottom of the list pane on this page, as wide as the pane, its
  action on its own line below the text: the middle is a WebView2, which covers native overlays. Elsewhere it spans
  the main area. Closing or restarting the app counts a working chat as an agent at work.

## Entry points
- `NavChat` (rail), Ctrl+N anywhere, `OverviewChat-<r>-<session id>` (a waiting chat without a workspace).

## Native AutomationIds

| AutomationId | What it is |
|---|---|
| `ChatListPane`, `NewChatButton`, `ChatSearchTextBox`, `ChatListBox` | The list pane |
| `ChatRow-draft`, `ChatRow-draft-<n>`, `ChatRow-<session id>`, `ChatRow-ws-<workspace id>` | Rows: the drafts, a chat, a workspace conversation |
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

### chats.new-in-main, chats.link-workspace, chats.list, chats.draft, chats.draft-new-empty, chats.draft-switch, chats.draft-order, chats.draft-delete, chats.draft-send, chats.kept, chats.delete, chats.search, chats.search-without-chats, chats.failed-readonly  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (ChatsTests, ChatsViewModelTests, ChatHistoryTests,
  ClaudeTranscriptsTests). The page client, the bridge's conversation key and the row's link have their own tests
  (ChatPageViewModelTests, ConversationKeyTests, ChatOfRowTests, ChatStartFailureTests). Several drafts:
  ChatsDraftsTests.

### chats.dismiss-failure  [auto]
- `dotnet test -c Release --filter "AC=chats.dismiss-failure"` (OneListActionsTests, ChatPageViewModelTests).

### chats.enter-parse / chats.link-on-enter / chats.link-on-enter-later / chats.link-only-chats  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (WorktreeEnteredParseTests, WorktreeLinkTests,
  WorktreeLinkScreensTests).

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

### chats.link-live  [agent]
- Preconditions: as chats.opens-workspace. With haiku, EnterWorktree to the first turn's end took 14-48 s: after the
  send, touch nothing and poll `WorkspaceGroup-running` and the new worktree's `.sforge/sessions/` in a loop. Between
  `sforge start` and EnterWorktree the new row reads 閒置 for a moment; that is right. A check that came after the turn
  ended proves nothing: send another chat.
- Steps:
  1. A new chat asking for a small code change; `NavWorkspaces` -> within a second of the agent's EnterWorktree and
     before its first turn ends, `WorkspaceRow-<id>` is in `WorkspaceGroup-running` reading 執行中;
     `WorkspaceChat-<id>` shows this chat in the panel, 執行中; the worktree's `.sforge/sessions/` has no file of this
     session yet.
  2. Clean up: `sforge abandon <id> --yes --reason verify` in the throwaway repository -> the row is gone.
- Evidence: trees, the sessions folder listing with its time, screenshots in `.sforge/evidence/chats.link-live/`.

### chats.empty-shortcut-app  [agent]
- Preconditions: a new data folder, no chats, default window (list column 320 px), zh-TW and en.
- Steps: `NavChat` -> `ChatListEmptyText` shows 「Ctrl+Enter」 on one line (window capture). Its UIA text carries an
  invisible U+2060 on both sides of the "+" (NoBreakShortcutConverter); the words are unchanged.
- Evidence: captures and reads in `.sforge/evidence/chats.empty-shortcut-app/`.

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

### chats.draft-ctrl-n  [agent]
- Preconditions: as chats.page (probe repository, `--claude-args`, a DevTools port); one chat made by sending
  "Reply with the single word OK." from the prompt. Type with real keys (`scripts/send-keys.ps1 -ProcessId`), so the
  page's input events fire; after clicking a chat row, click `ChatPageWebView` before typing into its composer.
- Steps:
  1. Type `unsent new-chat text` in 要做什麼?, Ctrl+N -> an empty, focused box (`chat-composer`) under 要做什麼?; the
     list has a new 新對話 row on top and a row titled `unsent new-chat text` (尚未送出).
  2. Select that row -> its text is back in the box; the empty draft left is removed.
  3. Select the chat, type in its composer, Ctrl+N -> the new prompt is empty; back on the chat its text is there.
  4. `ChatDeleteButton-<draft id>` on the old draft -> 刪除「unsent new-chat text」? with 未送出的文字會被丟掉，不能復原。;
     `ChatDeleteConfirmButton-<draft id>` -> the row is gone, the other rows stay. An empty draft has no delete button.
- Evidence: trees, DOM reads, window captures in `.sforge/evidence/chats.draft-ctrl-n/`.

### chats.look  [manual]
- The developer compares the page in light and dark with `.sforge/scratch/chat-page-v1.html` of the task that
  added it.
