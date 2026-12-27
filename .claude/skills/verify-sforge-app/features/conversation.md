# The conversation beside the workspace list

The right side of the workspaces page shows the content of the selected workspace ([detail.md](detail.md)) or, in its
place, the conversation with its lead agent: the agent the app itself starts as a headless claude session in the
workspace's worktree ([chat-session.md](chat-session.md)). A row's 「對話」, `DetailShowChat`, the agent's last sentence, 看記錄,
看對話 and 啟動 lead show it; 內容 (`DetailShowContent`) goes back. Of a workspace without a conversation of its own, all but
啟動 lead show the visiting chat of the app, if one is there.

The title, id and branch stand in the header above the page, so the page shows no title of its own. The page stays loaded,
with its unsent text, while the content or another page of the app shows, and under a question of the app's own
(`CloseQuestion`, a language restart), which hides it until it is answered.

A chat that has no workspace yet shows here too: a new task's, and one that waits ([workspaces.md](workspaces.md)). The
header has the request's first line as title; the composer continues the chat under the key `session-<session id>`. A task just
started has the focus in its message box. Once the chat links ([chats.md](chats.md)) it is its workspace's conversation, with
no jump. A failed one has 再試一次 (`chat-retry`). A new task's first message shows only the request; the `/sforge:forge` line and the instruction ahead of it go to
the agent but are not shown, here and on the 對話 page (workspaces.new-task-first-message).

The first message starts the agent (`/sforge:forge` is filled in); later ones go to its stdin, also while it works,
and a message after claude ended, or after an app restart, resumes the conversation that was current: the id of claude's
last init line, which `/clear` changes (the app's own id stays the session's key and folder name). The page keeps the
messages from before `/clear`, also after a restart. When `sforge list` says
that a terminal's agent works or waits in the workspace ([workspaces.md](workspaces.md)), also beside an idle or failed
agent of the app, the composer warns and starting asks once more; not while the app's agent itself works or waits. The same goes for a
visiting chat of the app ([workspaces.md](workspaces.md)), which the texts then name instead of a terminal. 停止 interrupts the
turn; the process stays. A permission prompt is the same card with the same rules as in the content ([wait-card.md](wait-card.md)),
and an answer in either place settles both; an AskUserQuestion call is the question card, whole in both places ([ask.md](ask.md)). A
message of the developer longer than 6 displayed lines or 400 characters shows collapsed: at most 6 lines and its first
400 characters ending with …, the last line fading, the character count and 顯示全部 (`me-toggle-<n>`, aria-expanded);
expanded it reads 收合. A width change measures again; an expanded one stays expanded. States: 未啟動, 執行中, 等你, 閒置, 失敗.

The hub keeps each conversation as a `Transcript`; `SessionHistory` writes it to
`<data folder>\sessions\<session id>\` (`session.json`, `events.jsonl`) and restores it after the first successful list
of the same repository; a failed agent comes back as failed, any other one as 閒置; the files go when the workspace
leaves the list. The 對話 page lists the chats and the app's workspace conversations
([chats.md](chats.md)). Ending the app while agents work asks once.

A subagent's own messages (claude's stream-json lines with a `parent_tool_use_id`, background or foreground) never
become entries: they are the steps of the Agent call that started it, and its expanded output lists them above the
call's own output (a tool as "<name> <argument> · 完成/失敗/執行中", a text as its first line); a step under an unknown
call is dropped. events.jsonl keeps the parent (`parentToolUseId`), so a restore folds the same way; sessions recorded
before that show the subagent's steps as entries. A background Agent call reads 執行中 from its launch, also after 這一輪結束, until the
subagent's task_notification: 完成 when it completed, 失敗 when it failed, was stopped or killed, or claude ended first. A
notification of a subagent that only waits for its background command does not end it ([detail.md](detail.md),
background-wait). The lead's own background command reads 執行中 until it ends in the same way, and so does a SendMessage call
that woke a finished subagent.
The turn claude runs for that notification without a model call (`num_turns` 0) adds no 這一輪結束, so the follow-up
text has one. events.jsonl keeps the launch (`background`), the end (`subagentEnded`) and the empty turn (`empty`);
sessions recorded before that show the row 完成 at launch and both turn lines. While the agent has no turn of its own but a background subagent
runs (header 執行中), the typing line reads "subagent 正在工作：<name> - <description>" (oldest one, "（另 N 個）" for
more; the name as the workspace banner shows it); when only waits for background commands are left, it reads as the banner
does ("<name> 在等背景指令：<description>"); otherwise "agent 正在工作…". The 對話 page does the same.

The page (`src/Sforge.App.Web/chat`) draws what C# sends. Agent text is markdown without raw HTML or images, cleaned by
DOMPurify; a link opens in the browser.

## Entry points
- `WorkspaceChat-<id>` (list row), `DetailShowChat`, `DetailLastLineButton`, `DetailBannerAction` (看對話, 看記錄),
  `ReviewStartSession`; `ChatRow-ws-<workspace id>` on the 對話 page ([chats.md](chats.md)).
- A chat without a workspace: `NewTaskStart` ([home.md](home.md)), a start from an issue ([issues.md](issues.md)),
  `PendingChat-<session id>` and the row of a chat that waits ([workspaces.md](workspaces.md)).

## Native AutomationIds

| AutomationId | What it is |
|---|---|
| `DetailHeader`, `DetailTitle`, `DetailId`, `DetailShowContent`, `DetailShowChat`, `DetailOpenFolder`, `DetailOpenTerminal` | The header above the page; `DetailId` also has the repository (group) and the branch, or says that there is no workspace. A chat without one has no buttons but `PendingRemove-<session id>` 移除 (a new task, not while it works) |
| `ChatStatus`, `ChatWebView` | The page: see the verify skill |
| `ChatRow-ws-<workspace id>` | The workspace's row on the 對話 page ([chats.md](chats.md)) |
| `CloseQuestion`, `CloseStopAndClose`, `CloseCancel` | The question at closing |

## The page's `data-id`s

`chat-title`, `chat-role`, `chat-state`, `chat-stop`; `chat-notice`, `chat-stream`, `chat-typing`; `entry-<n>` with
`data-kind` (me, agent, tool, permission, ask, answered, line, failure), `me-toggle-<n>` (顯示全部 / 收合 of a long own
message; in the DOM but hidden on a short one), the question card's ids ([ask.md](ask.md)), `tool-toggle-<n>`, `tool-output-<n>`; the copy buttons' ids ([chat-copy.md](chat-copy.md)); `perm-<request>`,
`perm-allow-<request>`, `perm-deny-<request>`, `perm-reason-<request>`, `perm-deny-confirm-<request>`,
`perm-deny-cancel-<request>`, `perm-allow-session-<request>` (這段 session 都允許 <rule>), `perm-kind-`, `perm-unchecked-`, `perm-why-`,
`perm-action-`, `perm-path-`, `perm-summary-`, `perm-command-`, `perm-fields-`, `perm-show-all-`, `perm-description-`, `perm-hint-`,
`perm-send-error-` and `perm-close-<request>` (the parts of the card, [wait-card.md](wait-card.md)), `perm-answer-<request>`
(the line after the answer); `failure-last-line-<n>`, `failure-no-output-<n>`, `failure-output-toggle-<n>`, `failure-output-<n>`; `chat-composer` (the text box), `chat-send`, `chat-warning`, `chat-confirm`,
`chat-confirm-yes`, `chat-confirm-no`; `chat-mode` (the permission mode button, aria-disabled while it switches),
`chat-mode-menu`, `chat-mode-manual`, `chat-mode-acceptEdits`, `chat-mode-auto` (menuitemradio, aria-checked on the
current mode), `chat-retry` (再試一次 of a failed chat without a workspace), `chat-mode-error` (role=alert) with `chat-mode-retry`, `chat-mode-line` (權限模式改為「X」 in the stream).

Set the box and send from a check:

```js
(() => { const b = document.querySelector('[data-id=chat-composer]'); b.value = 'text';
  b.dispatchEvent(new InputEvent('input', { bubbles: true })); document.querySelector('[data-id=chat-send]').click(); })()
```

## Live cases: the probe repository

Live cases start a real, logged-in claude (a few cents each), only in `%USERPROFILE%\.sforge\probe\repo`, and only with
`--claude-args`, which keeps the developer's Claude settings, plugins and MCP servers out and loads only the sforge
plugin with `--plugin-dir`, as a developer has it (its hooks run next to the guard hook the app always passes with
`--settings`). Make a workspace there with
`sforge start --type feat --name <new name> --title "Probe chat"` (`$env:CLAUDE_CODE_SESSION_ID` set to a fixture name,
see [workspaces.md](workspaces.md)) and remove it at the end with `sforge abandon <id> --yes --reason verify`.

```powershell
$env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS = '--remote-debugging-port=9333'
$plugin = '<the sforge plugin folder>'   # e.g. %USERPROFILE%\.claude\plugins\cache\sforge\sforge\<version>; no spaces
$claudeArgs = "--setting-sources project --strict-mcp-config --model haiku --plugin-dir $plugin"
& $sforge ui launch $exe --args "--data-dir `"$data`" --locale zh-TW --repo `"$env:USERPROFILE\.sforge\probe\repo`" --sforge `"$cli`" --claude-args \`"$claudeArgs\`"" --timeout 20
```

The quotes around `$claudeArgs` are escaped with a backslash too: Windows PowerShell 5.1 drops plain inner quotes, and
the app would get the first argument only.

Claude processes of the run: `Get-CimInstance Win32_Process` whose command line holds the session id (the folder name
under `<data folder>\sessions`; after `/clear` a resumed one holds instead the id of the last `SessionInitialized` line in
that folder's `events.jsonl`).

## Cases

### transcript.entries, transcript.tool-line, transcript.state, chat.start, chat.send, chat.stop, chat.permission, chat.focus, chat.messages, chat.history, chat.resume-after-clear, app.close-while-running, thread.subagent-parse, thread.subagent-fold, thread.subagent-detail, thread.subagent-history, chat.typing-subagent  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (TranscriptReducerTests, ToolLineTests, SessionStateTests,
  ConversationsTests, ClearResumeTests, SessionHistoryTests, ClaudeSessionSubagentTests, ChatPanel*Tests, ChatPageMessagesTests,
  CloseWhileRunningTests).

### chat.no-panel  [auto]
- `dotnet test -c Release --filter "AC=chat.no-panel"` (OneChatPlaceTests).

### chat.keeps-text  [agent]
- Steps:
  1. With a conversation on the right, type into `chat-composer` and set a mark: `window.mark = 'keep'`; read it with
     `performance.timeOrigin` and the box's text.
  2. `DetailShowContent`, `DetailShowChat`; `NavIssues`, `NavWorkspaces`; another workspace's 對話 and back -> each time the same
     mark, time origin and text: the page was not loaded again.
- Evidence: the values before and after.

### chat.dialog  [agent]
- Preconditions: an agent at work; a conversation on the right with unsent text and a mark as in chat.keeps-text.
- Steps:
  1. `TrayMenuExit` ([quick-notes.md](quick-notes.md)) -> `CloseQuestion`, `CloseCancel` and `CloseStopAndClose` are whole and no
     web page covers them; `ChatWebView` is not in the tree.
  2. `CloseCancel` -> the conversation is back with the same mark and text. The same on the 對話 page, and with the question of a
     language restart ([titlebar.md](titlebar.md)).
- Evidence: UI trees, `sforge ui screenshot` (a window capture does not show what covers what), the values before and after.

### chat.collapse-own  [agent]
- Steps:
  1. Send a 3-line message, a 20-line one and a 612-character single line -> the page shows the short one whole with no
     visible toggle; the others show 6 lines, the count and 顯示全部.
  2. 顯示全部 -> the whole text, 收合 with aria-expanded true; 收合 -> 6 lines again.
  3. 對話 page -> the 612-character line shows its first 400 characters ending with … and 顯示全部.
  4. Restart with the same data folder -> the restored long messages are collapsed.
- Evidence: DOM dumps (shown text length, aria-expanded), screenshots.

### chat.live-turn  [agent]
- Steps:
  1. `WorkspaceChat-<A>` -> `DetailTitle` is A's title; the page shows lead 還沒啟動。 and the composer with `/sforge:forge`; the
     list stays.
  2. Ask it to remember the word kiwi and to answer with a markdown list and a code block; Ctrl+Enter -> 執行中, then
     閒置; the conversation has the message, `ul` and `pre code` elements, and 這一輪結束.
  3. `WorkspaceOpen-<A>`, and the 對話 page -> the banner and the row `ChatRow-ws-<A>` agree with the chip.
- Evidence: DOM dumps, screenshots.

### chat.live-permission  [agent]
- Steps:
  1. Ask for `git commit --allow-empty -m probe` -> a card in the page and in the content, titled
     agent 等你允許：Bash.
  2. 拒絕… with the reason no commits -> 你拒絕了：no commits, the agent's next text knows the reason, the card in the content goes.
  3. Ask again and 允許一次 -> 你允許了這次執行; the tool line ends 完成 and opens to its output.
- Evidence: DOM dumps, the tree of the content, screenshots.

### chat.live-stop  [agent]
- Steps:
  1. Ask for the numbers 1 to 300, one per line; 停止 during the text -> 你停止了這一輪 within 2 s, 閒置, the claude
     process still runs.
  2. Another message -> answered by the same process.
- Evidence: DOM dumps, the process id before and after.

### chat.live-resume  [agent]
- Preconditions: chat.live-turn ran; the app was closed and started again with the same data folder.
- Steps:
  1. Show A -> the earlier conversation, 閒置.
  2. Ask which word to remember -> kiwi; the process runs with `--resume` and the same id.
- Evidence: DOM dumps, the process's command line.

### chat.live-clear-resume  [agent]
- Steps:
  1. Ask the agent to remember kiwi, send `/clear`, ask it to remember mango -> a new id in the init lines of
     `events.jsonl` after `/clear`.
  2. Close the app, start it with the same data folder, show A -> the whole conversation as before closing (kiwi, `/clear`,
     mango), 閒置.
  3. Ask which words it was asked to remember -> mango, not kiwi; the claude process runs with `--resume <the id after
     /clear>`.
- Evidence: DOM dumps, the process's command line, the init ids of `events.jsonl`.
- Without a window: `LiveClaudeTests` drives the same through the app's services (hub, `AgentSessions`,
  `SessionHistory`) with a real claude and a restart from the files, as the verify skill's Live claude section says
  (`--filter "AC=chat.live-clear-resume|AC=chat.live-clear-twice|AC=chat.live-resume"`); `SFORGE_LIVE_EVIDENCE` gets each
  run's `specs.txt` and session files. The page itself needs the window.

### chat.live-clear-twice  [agent]
- Steps:
  1. kiwi, `/clear`, mango, `/clear`, plum; close and start the app; ask which words -> plum only; `--resume` with the
     third id.
- Evidence: DOM dumps, the process's command line.

### chat.live-close  [agent]
- Steps:
  1. `TrayMenuExit` ([quick-notes.md](quick-notes.md)) during a long answer -> the question shows, no web page covers it; 取消 ->
     the text goes on.
  2. `TrayMenuExit`, 停止並結束 -> the app ends, and so does its claude process (closing the window only
     hides it, quick-notes.md).
  3. Start the app with the same data folder -> the conversation is there and the next message is answered.
- Evidence: UI tree, process ids, DOM dump.

### chat.failed-session  [agent]
- Preconditions: `--claude-args "--no-such-option"`.
- Steps:
  1. 啟動 -> 失敗 and a card with the exit code and the last line of claude's stderr; 顯示更多輸出 opens the rest.
  2. The detail's banner, 看記錄 -> the conversation shows that line at the end.
- Evidence: DOM dump, screenshot.

### chat.sanitize  [agent]
- Preconditions: a data folder with a prepared history whose agent text has a table, a link, `<img src=x onerror=...>`
  and `<script>`.
- Steps:
  1. Show the workspace -> the table and the link are there, no `img` and no `script` in the conversation, the handler
     did not run.
  2. The page loaded nothing from outside `https://sforge-ui.invalid/`.
- Evidence: DOM dump, the page's resource list.

## States
empty: the agent not started / working: 執行中 with the typing line / waiting: a card / error:
失敗 with the exit code and the last output, or 沒有留下任何輸出。 / disabled: the workspace ended / loading: see bridge.md

## Gotchas
- A message sent while a tool runs joins the running turn (one 這一輪結束 for both); in a turn without tools it gets its
  own turn.
- Inputs that only change a conversation come many times a second: `HubChangedEventArgs.IsConversationOnly`.
- A permission or session input lists the change of what waits only; the page's view model finds that entry by comparing transcripts.

### thread.subagent-live  [agent]
- Preconditions: a fixture workshop in the probe repository, the app on it with haiku claude-args and a DevTools port.
- Steps:
  1. In its chat ask for one background Agent ("Child probe") that runs `echo CHILD-BASH-RAN`, `sleep 40` and replies
     CHILD-TEXT-DONE, and the lead to reply MAIN-LAUNCHED and end its turn -> while it runs: entries me / tool (Agent) /
     agent / line only, `chat-typing` visible with "subagent 正在工作：general-purpose - Child probe"; `tool-toggle-<n>` of
     the Agent entry -> `tool-output-<n>` lists "Bash echo CHILD-BASH-RAN · 完成", "Bash sleep 40 · 執行中" above the
     launch output.
  2. After the subagent and claude's follow-up turn -> every step 完成 under the Agent entry (haiku hands back through a
     `SubagentHandback` step), the follow-up text is a top-level entry, 閒置, no typing line.
  3. Restart with the same data folder -> the same entries and outputs.
- Evidence: DOM dumps of the entries, the typing line and the expanded output; window captures.

### thread.empty-turn, thread.agent-running, thread.agent-history  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (BackgroundAgentThreadTests: claude 2.1.348's stream lines through
  ClaudeSession into the hub, and a restore through SessionHistory).

### thread.turnend-live  [agent]
- Preconditions: as thread.subagent-live.
- Steps:
  1. Ask for one background Agent ("Child probe", `sleep 30`, replies CHILD-DONE); the lead replies MAIN-LAUNCHED, later
     MAIN-FINISHED -> after MAIN-LAUNCHED and its 這一輪結束 the Agent entry reads 執行中 while the subagent sleeps.
  2. The subagent ends -> the entry reads 完成; MAIN-FINISHED is followed by exactly one 這一輪結束, 閒置. events.jsonl has
     the empty turn (`"empty":true` after an init), `"background":true` on the launch result and `subagentEnded`.
  3. Restart with the same data folder -> the same thread.
- Evidence: DOM dumps (entry kinds and text), events.jsonl, window captures.
