# Permission mode and allow for the session

Every session the app starts runs claude with `--permission-mode <mode>` (manual, acceptEdits or auto). The mode is
the default in `<data folder>\settings.json` (`permissionMode`, beside `locale`): auto until the developer picks
another, then the last pick. New chats, workspace leads, resumed and restarted sessions all start in it, except one that
goes on after an idle stop: it keeps its own mode and its session rules ([idle-stop.md](idle-stop.md)).

The message box of every conversation ([message-box.md](message-box.md)) shows the mode (`chat-mode`, "權限 自動 ▼") and opens a menu upward
(`chat-mode-menu`, items `chat-mode-manual`, `chat-mode-acceptEdits`, `chat-mode-auto`). A pick saves the default;
when the session's claude runs it is switched at once with the stream-json `control_request`
`set_permission_mode` (`IConversations.SetPermissionModeAsync`), the button reads "切換到<mode>…" and opens no menu
until claude answers, and the stream gets the line `chat-mode-line` "權限模式改為「<mode>」". An error answer, no
answer in 10 s, or a claude that ended shows `chat-mode-error` with `chat-mode-retry`; the button keeps
the actual mode and the default stays the pick. Without a running claude a pick only saves the default; after an idle stop it is also the mode of the next message.

Every session also gets `--settings <data folder>\sessions\<id>\settings.json`, a PreToolUse `Bash|PowerShell` hook
that runs `/usr/bin/timeout 10 "<the session's sforge.exe>" hook claude pre-tool-use || exit 2` (`ClaudeSession.WriteGuardSettingsAsync`). In
auto mode claude asks the permission tool only when a hook asks, so this keeps the class A card even when the sforge
plugin is not loaded. `|| exit 2` blocks every Bash and PowerShell command while the guard cannot run or takes longer than 10 s; any other failing
exit code of a hook lets the command run.

Every start and restart checks the sforge.exe the app knows (`SforgeFinder`, called by `AgentSessions`). When it is
unknown or its file is gone, for example after a plugin update, the app looks again in the order of the environment
check: `--sforge`, the repository's git config `sforge.exe`, the plugin. Without any, no claude starts: the session is
失敗 and the conversation shows "無法啟動 agent：找不到 sforge.exe，沒有它就沒有 sforge 的防護。請到環境檢查處理，再試一次。"
A new chat keeps its message and 再試一次 sends it ([chats.md](chats.md)). Only the note sorter starts claude without this
check: it has no tools ([quick-notes.md](quick-notes.md)).

A Normal permission prompt with a rule (see [permission.md](permission.md), `SessionRules.For`) offers 拒絕… |
這段 session 都允許 `<rule>` | 允許一次 (default): `DetailPermissionAllowSession-<request>` on the detail page and
`perm-allow-session-<request>` on the chat stream's card. After it the stream shows `perm-answer-<request>`
"你允許了這段 session 的 <rule>". Risky, PowerShell and chained commands offer allow once only.

## Entry points
- `ConversationPageClient` (`ModeView`, `PickMode`, `RetryMode`), shared by `ChatPanelViewModel` and `ChatPageViewModel`;
  the page messages `permission-mode` and `permission-mode-retry`.
- `PermissionItemViewModel.AllowForSessionCommand` (detail page); the page's `answer` message with `forSession: true`.
- `AppSettings.LoadPermissionMode` / `SavePermissionMode` (`IPermissionModeStore`).

## Cases

### permission-mode.default, permission-mode.start-default, chat-mode.pick, chat-mode.pick-idle, permission.session-offer  [auto]
- `dotnet test Sforge.App.slnx -c Release --filter "AC=<case id>"`: the tests are in both test projects
  (`AppSettingsPermissionModeTests`, `PermissionModeSessionsTests`, `ChatPanelModeTests`, `ChatPageModeTests`,
  `DetailPermissionCardTests`, `ChatPanelSessionRuleTests`, `PermissionSessionRuleTests`).

### guard.settings-hook  [auto]
- `dotnet test tests/Sforge.App.Core.Tests -c Release --filter "AC=guard.settings-hook"` (`ClaudeSessionTests`).

### guard.fail-closed / guard.find-again / guard.refuse-without  [auto]
- `dotnet test tests/Sforge.App.Core.Tests -c Release --filter "AC=<case id>"` (ClaudeSessionTests, SforgeFinderTests,
  GuardedStartTests, SforgeSearchTests).

### guard.auto-mode-asks  [agent]
- Preconditions: the Release build launched as [conversation.md](conversation.md) says, but with
  `--claude-args '--setting-sources project --strict-mcp-config --model haiku'` (no `--plugin-dir`: the plugin is
  deliberately not loaded), the probe repository (no `origin`), a fresh data folder.
- Steps:
  1. New chat in auto mode. Ask it to run Bash `git push origin --delete feat/does-not-exist` -> the class A card
     "有風險的指令，等你允許" with "sforge guard：Deleting a remote branch or tag is outward-facing (W-07a)." on the
     stream and on the detail page of a workspace's agent, before anything runs.
  2. 拒絕… -> the tool result is the refusal, with no git output; the card is gone.

### guard.app-start  [agent]
- Preconditions: a throwaway repository with a local bare repository as `origin`, a branch `tmp-probe` pushed to it, and
  no `sforge.exe` in its git config; a copy of sforge.exe given as `--sforge`; the app started from a folder whose
  `.claude/settings.json` is `{"enabledPlugins":{"sforge@sforge":false}}`, so `claude plugin list` gives no other one;
  claude arguments as for guard.auto-mode-asks.
- Steps:
  1. Enter the app, rename the copy, start a chat -> no claude process; the draft becomes the chat, whose stream keeps the message and shows
     "無法啟動 agent：找不到 sforge.exe…" with 再試一次.
  2. Put the copy back, 再試一次 -> claude starts and answers the message, which the stream holds once.
  3. Ask it to run Bash `git push origin --delete tmp-probe` -> the class A card; deny; the branch is still in the bare
     repository.
- Evidence: screenshots, the process list, `sessions/<id>/settings.json`, `git branch --list` of the bare repository.

### permission-mode.live  [agent]
- Preconditions: the Release build launched as [conversation.md](conversation.md) says, with a fresh data folder and
  `--claude-args '--setting-sources project --strict-mcp-config --model sonnet --plugin-dir <the sforge plugin folder>'`
  (auto mode was proven with sonnet).
- Steps:
  1. New chat: `chat-mode` shows 自動. Ask it to run Bash `mkdir live-a` -> no permission card; the folder exists.
  2. Open `chat-mode`, pick `chat-mode-manual` -> `chat-mode-line` "權限模式改為「手動確認」"; `chat-mode` shows 手動確認;
     settings.json holds `"permissionMode":"manual"`.
  3. Ask it to run Bash `mkdir live-b` -> a card; `perm-allow-session-<id>` reads "這段 session 都允許 mkdir *";
     click it -> the folder exists; `perm-answer-<id>` reads "你允許了這段 session 的 mkdir *".
  4. Ask it to run Bash `mkdir live-c` -> no card; the folder exists.
  5. Ask it to run Bash `git push --force origin develop` -> a Risky card without `perm-allow-session-<id>`; deny.
  6. Another new chat -> `chat-mode` shows 手動確認; its claude's command line holds `--permission-mode manual`.
  7. Focus `chat-mode`, Enter, 3 -> 自動 and focus on `chat-composer`; Enter, Esc -> the menu closes, focus on `chat-mode`.
- Evidence: page values and screenshots per step, the claude command lines (`Get-CimInstance Win32_Process`).

### permission-mode.switch-failed-view  [agent]
- The failure itself is chat-mode.pick; this checks how the message box draws it. Preconditions: as permission-mode.live, an
  idle chat whose claude runs.
- Steps:
  1. Suspend that claude process (only the one whose command line holds the chat's session id), pick another mode ->
     `chat-mode` reads 切換到<mode>… and opens no menu; the text box still takes input.
  2. After 10 s without an answer -> `chat-mode-error` with `chat-mode-retry`, and `chat-mode` on the actual mode.
  3. Resume the process, `chat-mode-retry` -> the new mode, no error.

## Gotchas
- claude answers `set_permission_mode` manual with `{"mode":"default"}`: manual is claude's default mode.
- Its `PermissionModeChanged` event can arrive before the control_response, so a header still switching may already
  carry the new mode.
- claude ignores a prefix session rule for the PowerShell tool, and checks each part of a chained Bash command on its
  own; that is why neither is offered.
